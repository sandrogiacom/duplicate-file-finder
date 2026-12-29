using System.Numerics;

namespace DuplicateFileFinder.Services;

/// <summary>A 64-bit difference hash plus a 4x4 grid of average RGB colors.</summary>
public sealed class ImageSignature
{
    public ulong DHash { get; init; }
    public byte[] Color { get; init; } = [];
}

public static class ImageMath
{
    /// <summary>Computes a difference hash (9x8 luminance grid) and a 4x4 RGB color signature.</summary>
    /// <param name="pixels">Packed RGB24 or BGRA32 pixels, row by row.</param>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="bytesPerPixel">3 for RGB24, 4 for BGRA32.</param>
    /// <param name="bgra">True when the channels are ordered B,G,R(,A).</param>
    public static ImageSignature ComputeSignature(ReadOnlySpan<byte> pixels, int width, int height, int bytesPerPixel, bool bgra)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("Image must have a positive size.");
        if (pixels.Length < width * height * bytesPerPixel) throw new ArgumentException("Pixel buffer is too small.");

        Span<double> gray = stackalloc double[72];      // 8 rows x 9 columns
        Span<double> grayCount = stackalloc double[72];
        Span<double> color = stackalloc double[48];     // 16 cells x 3 channels
        Span<double> colorCount = stackalloc double[16];

        int rOffset = bgra ? 2 : 0;
        int bOffset = bgra ? 0 : 2;

        for (int y = 0; y < height; y++)
        {
            int gy = Math.Min(7, y * 8 / height);
            int cy = Math.Min(3, y * 4 / height);
            int row = y * width * bytesPerPixel;
            for (int x = 0; x < width; x++)
            {
                int offset = row + x * bytesPerPixel;
                int r = pixels[offset + rOffset];
                int g = pixels[offset + 1];
                int b = pixels[offset + bOffset];

                int gx = Math.Min(8, x * 9 / width);
                int gi = gy * 9 + gx;
                gray[gi] += 0.299 * r + 0.587 * g + 0.114 * b;
                grayCount[gi] += 1;

                int ci = cy * 4 + Math.Min(3, x * 4 / width);
                color[ci * 3] += r;
                color[ci * 3 + 1] += g;
                color[ci * 3 + 2] += b;
                colorCount[ci] += 1;
            }
        }

        ulong hash = 0;
        int bit = 0;
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                double left = gray[y * 9 + x] / Math.Max(1, grayCount[y * 9 + x]);
                double right = gray[y * 9 + x + 1] / Math.Max(1, grayCount[y * 9 + x + 1]);
                if (left > right) hash |= 1UL << bit;
                bit++;
            }
        }

        byte[] colorBytes = new byte[48];
        for (int cell = 0; cell < 16; cell++)
        {
            double count = Math.Max(1, colorCount[cell]);
            for (int channel = 0; channel < 3; channel++)
            {
                colorBytes[cell * 3 + channel] = (byte)Math.Clamp(color[cell * 3 + channel] / count + 0.5, 0, 255);
            }
        }

        return new ImageSignature { DHash = hash, Color = colorBytes };
    }

    public static int Hamming(ulong a, ulong b) => BitOperations.PopCount(a ^ b);

    /// <summary>Mean absolute difference per color channel (0..255).</summary>
    public static int ColorDistance(byte[] a, byte[] b)
    {
        int length = Math.Min(a.Length, b.Length);
        if (length == 0) return 0;
        int sum = 0;
        for (int i = 0; i < length; i++) sum += Math.Abs(a[i] - b[i]);
        return sum / length;
    }
}
