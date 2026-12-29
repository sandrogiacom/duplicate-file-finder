using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

public sealed record FileRemovalError(string Path, string Message);

public sealed class RemovalOutcome
{
    public List<string> RemovedPaths { get; } = [];
    public List<FileRemovalError> Errors { get; } = [];
    public long FreedBytes { get; set; }
}

internal enum RecycleFailureStage
{
    Source,
    RecycleBin,
    Operation,
    Confirmation
}

internal readonly record struct RecycleAttempt(int HResult, RecycleFailureStage Stage, bool RecycledItemConfirmed)
{
    public bool Succeeded => HResult >= 0 && RecycledItemConfirmed;
}

/// <summary>
/// Removes files either by sending them to the Recycle Bin (recoverable) or by overwriting their
/// contents and deleting them permanently.
/// </summary>
public sealed class FileRemovalService
{
    // Shell transfer operations and their COM references stay on the same STA thread.
    private static readonly StaWorkPool ShellPool = new(1, "ShellRecycle");
    private readonly Func<string, RecycleAttempt> _recycleOne;
    private readonly LocalizationService _localization;

    public FileRemovalService() : this(RecycleOne, new LocalizationService())
    {
    }

    public FileRemovalService(LocalizationService localization) : this(RecycleOne, localization)
    {
    }

    internal FileRemovalService(Func<string, RecycleAttempt> recycleOne) : this(recycleOne, new LocalizationService())
    {
    }

    internal FileRemovalService(Func<string, RecycleAttempt> recycleOne, LocalizationService localization)
    {
        _recycleOne = recycleOne ?? throw new ArgumentNullException(nameof(recycleOne));
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
    }

    public async Task<RemovalOutcome> RemoveAsync(
        IReadOnlyList<FileItem> files,
        RemovalMethod method,
        int overwritePasses,
        Action<int, int, string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var outcome = new RemovalOutcome();
        int total = files.Count;
        for (int i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileItem file = files[i];
            onProgress?.Invoke(i + 1, total, file.Path);

            string? error;
            if (method == RemovalMethod.RecycleBin)
            {
                RecycleAttempt attempt = await RecycleOneAsync(file.Path).ConfigureAwait(false);
                error = attempt.Succeeded ? null : FormatRecycleError(attempt, _localization);
            }
            else
            {
                error = await Task.Run(() => ShredAndDelete(file.Path, Math.Clamp(overwritePasses, 1, 3), _localization), cancellationToken).ConfigureAwait(false);
            }

            if (error is null)
            {
                outcome.RemovedPaths.Add(file.Path);
                outcome.FreedBytes += file.Size;
            }
            else
            {
                outcome.Errors.Add(new FileRemovalError(file.Path, error));
            }
        }
        return outcome;
    }

    private async Task<RecycleAttempt> RecycleOneAsync(string path)
    {
        return await ShellPool.RunAsync(() => _recycleOne(path)).ConfigureAwait(false);
    }

    private static RecycleAttempt RecycleOne(string path)
    {
        RecycleFailureStage stage = RecycleFailureStage.Source;
        IShellItem? sourceItem = null;
        IShellItem? sourceFolderItem = null;
        IShellItem? recycleBinItem = null;
        IShellItem? recycledItem = null;
        ITransferSource? transferSource = null;
        IntPtr transferSourcePointer = IntPtr.Zero;
        try
        {
            string fullPath = Path.GetFullPath(path);
            Guid shellItemIid = typeof(IShellItem).GUID;
            int result = SHCreateItemFromParsingName(fullPath, IntPtr.Zero, ref shellItemIid, out sourceItem);
            if (result < 0) return FailedRecycleAttempt(result, stage);
            if (sourceItem is null) return FailedRecycleAttempt(unchecked((int)0x80004003), stage);

            string? parentPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(parentPath)) return FailedRecycleAttempt(unchecked((int)0x80070057), stage);
            result = SHCreateItemFromParsingName(parentPath, IntPtr.Zero, ref shellItemIid, out sourceFolderItem);
            if (result < 0) return FailedRecycleAttempt(result, stage);
            if (sourceFolderItem is null) return FailedRecycleAttempt(unchecked((int)0x80004003), stage);

            Guid transferHandlerId = new("D5E346A1-F753-4932-B403-4574800E2498");
            Guid transferSourceIid = typeof(ITransferSource).GUID;
            result = sourceFolderItem.BindToHandler(IntPtr.Zero, ref transferHandlerId, ref transferSourceIid, out transferSourcePointer);
            if (result < 0) return FailedRecycleAttempt(result, stage);
            if (transferSourcePointer == IntPtr.Zero) return FailedRecycleAttempt(unchecked((int)0x80004003), stage);
            transferSource = (ITransferSource)Marshal.GetTypedObjectForIUnknown(transferSourcePointer, typeof(ITransferSource));

            stage = RecycleFailureStage.RecycleBin;
            Guid recycleBinFolderId = new("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
            result = SHGetKnownFolderItem(ref recycleBinFolderId, 0, IntPtr.Zero, ref shellItemIid, out recycleBinItem);
            if (result < 0) return FailedRecycleAttempt(result, stage);
            if (recycleBinItem is null) return FailedRecycleAttempt(unchecked((int)0x80004003), stage);

            stage = RecycleFailureStage.Operation;
            result = transferSource.RecycleItem(sourceItem, recycleBinItem, 0, out recycledItem);
            if (result < 0) return FailedRecycleAttempt(result, stage);
            if (recycledItem is null) return FailedRecycleAttempt(unchecked((int)0x8000FFFF), RecycleFailureStage.Confirmation);

            return new RecycleAttempt(result, RecycleFailureStage.Confirmation, RecycledItemConfirmed: true);
        }
        catch (Exception ex)
        {
            return FailedRecycleAttempt(ex.HResult, stage);
        }
        finally
        {
            ReleaseComObject(recycledItem);
            ReleaseComObject(transferSource);
            ReleaseComObject(recycleBinItem);
            ReleaseComObject(sourceFolderItem);
            ReleaseComObject(sourceItem);
            if (transferSourcePointer != IntPtr.Zero) Marshal.Release(transferSourcePointer);
        }
    }

    internal static string FormatRecycleError(RecycleAttempt attempt)
    {
        uint hresult = unchecked((uint)attempt.HResult);
        if (attempt.Stage == RecycleFailureStage.RecycleBin || hresult is 0x80270036 or 0x8027003A)
            return $"The Recycle Bin is unavailable (error 0x{hresult:X8}).";

        return hresult switch
        {
            0x80070005 or 0x80270021 => $"Windows denied access to the source file (error 0x{hresult:X8}).",
            0x80270022 => $"Windows denied access to the Recycle Bin destination (error 0x{hresult:X8}).",
            0x80070020 or 0x80070021 or 0x80270027 => $"The file is in use by another process (error 0x{hresult:X8}).",
            0x80070002 or 0x80070003 or 0x80270023 => $"The file no longer exists (error 0x{hresult:X8}).",
            0x800704C7 or 0x80004004 or 0x80270000 or 0x80270001 => $"The operation was cancelled (error 0x{hresult:X8}).",
            0x80270002 => $"Windows requires elevated permissions for this operation (error 0x{hresult:X8}); the app will not elevate automatically.",
            0x80270037 => $"The file is too large for the Recycle Bin (error 0x{hresult:X8}).",
            0x80270038 => $"The item is too deep in the folder hierarchy for the Recycle Bin (error 0x{hresult:X8}).",
            _ when attempt.Stage == RecycleFailureStage.Confirmation => $"Windows did not confirm moving the file to the Recycle Bin (error 0x{hresult:X8}).",
            _ => $"Windows could not move the file to the Recycle Bin (error 0x{hresult:X8})."
        };
    }

    internal static string FormatRecycleError(RecycleAttempt attempt, LocalizationService localization)
    {
        uint hresult = unchecked((uint)attempt.HResult);
        string code = hresult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
        if (attempt.Stage == RecycleFailureStage.RecycleBin || hresult is 0x80270036 or 0x8027003A)
            return localization.Format("RemovalRecycleBinUnavailable", code);

        string? key = hresult switch
        {
            0x80070005 or 0x80270021 => "RemovalWindowsDeniedSource",
            0x80270022 => "RemovalWindowsDeniedDestination",
            0x80070020 or 0x80070021 or 0x80270027 => "RemovalFileInUse",
            0x80070002 or 0x80070003 or 0x80270023 => "RemovalFileMissing",
            0x800704C7 or 0x80004004 or 0x80270000 or 0x80270001 => "RemovalOperationCancelled",
            0x80270002 => "RemovalRequiresElevation",
            0x80270037 => "RemovalFileTooLarge",
            0x80270038 => "RemovalFileTooDeep",
            _ when attempt.Stage == RecycleFailureStage.Confirmation => "RemovalRecycleConfirmationFailed",
            _ => "RemovalRecycleFailed"
        };

        return key == "RemovalFileMissing" ? localization[key] : localization.Format(key, code);
    }

    private static RecycleAttempt FailedRecycleAttempt(int hresult, RecycleFailureStage stage)
    {
        return new RecycleAttempt(hresult, stage, RecycledItemConfirmed: false);
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
    }

    /// <summary>Overwrites the file content with zeros (and random data on extra passes), flushes and deletes it.</summary>
    private static string? ShredAndDelete(string path, int passes, LocalizationService localization)
    {
        try
        {
            if (!File.Exists(path)) return localization["RemovalFileMissing"];

            var info = new FileInfo(path);
            if (info.IsReadOnly) info.IsReadOnly = false;
            long length = info.Length;

            if (length > 0)
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.WriteThrough);
                byte[] buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
                try
                {
                    for (int pass = 0; pass < passes; pass++)
                    {
                        stream.Position = 0;
                        long remaining = length;
                        bool random = pass > 0;
                        while (remaining > 0)
                        {
                            int chunk = (int)Math.Min(buffer.Length, remaining);
                            if (random) Random.Shared.NextBytes(buffer.AsSpan(0, chunk));
                            else Array.Clear(buffer, 0, chunk);
                            stream.Write(buffer, 0, chunk);
                            remaining -= chunk;
                        }
                        stream.Flush(flushToDisk: true);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            File.Delete(path);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    // ---- Recycle Bin interop -------------------------------------------------------------

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr bindContext, [In] ref Guid handlerId, [In] ref Guid riid, out IntPtr ppv);
    }

    [ComImport]
    [Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITransferSource
    {
        [PreserveSig] int Advise(IntPtr sink, out uint cookie);
        [PreserveSig] int Unadvise(uint cookie);
        [PreserveSig] int SetProperties(IntPtr propertyChangeArray);
        [PreserveSig] int OpenItem([In, MarshalAs(UnmanagedType.Interface)] IShellItem item, uint flags, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int MoveItem([In, MarshalAs(UnmanagedType.Interface)] IShellItem item, [In, MarshalAs(UnmanagedType.Interface)] IShellItem parentDest, [MarshalAs(UnmanagedType.LPWStr)] string nameDest, uint flags, [MarshalAs(UnmanagedType.Interface)] out IShellItem? newItem);
        [PreserveSig] int RecycleItem([In, MarshalAs(UnmanagedType.Interface)] IShellItem source, [In, MarshalAs(UnmanagedType.Interface)] IShellItem parentDest, uint flags, [MarshalAs(UnmanagedType.Interface)] out IShellItem? newDest);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem? item);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderItem([In] ref Guid folderId, uint flags, IntPtr token, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem? item);
}
