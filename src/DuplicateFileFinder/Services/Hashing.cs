using System.Buffers;
using System.IO;
using System.Security.Cryptography;

namespace DuplicateFileFinder.Services;

/// <summary>Streaming hash helpers used by the duplicate file scanner.</summary>
public static class Hashing
{
    /// <summary>Number of leading bytes used for the cheap pre-hash.</summary>
    public const int QuickHashBytes = 16 * 1024;

    /// <summary>Hash of the first <see cref="QuickHashBytes"/> bytes of the file.</summary>
    public static string QuickHash(string path, CancellationToken cancellationToken)
    {
        using var stream = OpenRead(path);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(QuickHashBytes);
        try
        {
            int total = 0;
            while (total < QuickHashBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = stream.Read(buffer, total, QuickHashBytes - total);
                if (read <= 0) break;
                total += read;
            }
            return Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0, total)));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Full SHA-256 of the file contents.</summary>
    public static string FullHash(string path, CancellationToken cancellationToken)
    {
        using var stream = OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                hash.AppendData(buffer, 0, read);
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);
}
