using System.IO;
using System.Windows;
using System.Windows.Media;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

/// <summary>Loads photo and video thumbnails in the background and pushes them to the UI thread.</summary>
public static class ThumbnailService
{
    private static readonly SemaphoreSlim Gate = new(3, 3);
    private static readonly StaWorkPool ImagePool = new(2, "ThumbnailDecoder");

    /// <summary>Optional FFmpeg folder override (set from the user settings).</summary>
    public static string FfmpegFolder { get; set; } = string.Empty;

    /// <summary>Requests a thumbnail (or a larger preview) for the given file. Safe to call from any thread.</summary>
    public static void Request(FileItem item, bool preview)
    {
        _ = LoadAsync(item, preview);
    }

    private static async Task LoadAsync(FileItem item, bool preview)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!File.Exists(item.Path)) return;
            ImageSource? image = null;

            if (item.Category == FileCategory.Images)
            {
                int size = preview ? 640 : 160;
                image = await ImagePool.RunAsync<ImageSource?>(() =>
                {
                    try
                    {
                        return ImageDecoder.LoadThumbnail(item.Path, size);
                    }
                    catch
                    {
                        return null;
                    }
                }).ConfigureAwait(false);
            }
            else if (item.Category == FileCategory.Videos)
            {
                FfmpegPaths? tools = FfmpegLocator.Locate(FfmpegFolder);
                if (tools is not null)
                {
                    int width = preview ? 640 : 320;
                    double seconds = item.Duration > TimeSpan.Zero ? item.Duration.TotalSeconds * 0.25 : 1.0;
                    byte[]? png = await VideoTools.GetThumbnailPngAsync(tools.Ffmpeg, item.Path, seconds, width, CancellationToken.None).ConfigureAwait(false);
                    if (png is null && seconds > 0.05)
                        png = await VideoTools.GetThumbnailPngAsync(tools.Ffmpeg, item.Path, 0, width, CancellationToken.None).ConfigureAwait(false);

                    if (png is { Length: > 0 })
                    {
                        byte[] data = png;
                        image = await ImagePool.RunAsync<ImageSource?>(() => ImageDecoder.DecodeFromBytes(data, width)).ConfigureAwait(false);
                    }
                }
            }

            if (image is null) return;

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.CheckAccess())
            {
                Apply(item, preview, image);
            }
            else
            {
                await dispatcher.InvokeAsync(() => Apply(item, preview, image));
            }
        }
        catch
        {
            // Thumbnails are a nice-to-have; failures simply leave the file type icon in place.
        }
        finally
        {
            Gate.Release();
        }
    }

    private static void Apply(FileItem item, bool preview, ImageSource image)
    {
        if (preview) item.ApplyPreview(image);
        else item.ApplyThumbnail(image);
    }
}
