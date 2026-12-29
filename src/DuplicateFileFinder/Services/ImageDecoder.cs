using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DuplicateFileFinder.Services;

public sealed record ImageFingerprint(ImageSignature Signature, int Width, int Height, int ColorDepth);

/// <summary>Decodes photos with WIC (through WPF imaging) to build fingerprints and thumbnails.</summary>
public static class ImageDecoder
{
    private const int HashDecodeSize = 64;

    /// <summary>Decodes the image and returns its dimensions, bit depth and perceptual signature.</summary>
    public static ImageFingerprint ComputeFingerprint(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.IgnoreImageCache,
            BitmapCacheOption.OnLoad);

        if (decoder.Frames.Count == 0) throw new InvalidDataException("The image has no frames.");
        cancellationToken.ThrowIfCancellationRequested();

        BitmapSource frame = decoder.Frames[0];
        int width = frame.PixelWidth;
        int height = frame.PixelHeight;
        int colorDepth = frame.Format.BitsPerPixel;
        if (width <= 0 || height <= 0) throw new InvalidDataException("The image has an invalid size.");

        BitmapSource small = Downscale(frame, HashDecodeSize);
        BitmapSource bgra = small.Format == PixelFormats.Bgra32
            ? small
            : new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);

        int sw = bgra.PixelWidth;
        int sh = bgra.PixelHeight;
        byte[] buffer = new byte[sw * sh * 4];
        bgra.CopyPixels(buffer, sw * 4, 0);

        var signature = ImageMath.ComputeSignature(buffer, sw, sh, 4, bgra: true);
        return new ImageFingerprint(signature, width, height, colorDepth);
    }

    private static BitmapSource Downscale(BitmapSource frame, int maxSize)
    {
        int maxDimension = Math.Max(frame.PixelWidth, frame.PixelHeight);
        if (maxDimension <= maxSize) return frame;

        double scale = (double)maxSize / maxDimension;
        try
        {
            return new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        }
        catch
        {
            // Some indexed formats cannot be scaled directly; convert to 32-bit BGRA first.
            var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            return new TransformedBitmap(converted, new ScaleTransform(scale, scale));
        }
    }

    /// <summary>
    /// Loads a downscaled image for the UI. The returned bitmap is frozen and can be used from
    /// any thread. <paramref name="maxDimension"/> is the longest side of the result.
    /// </summary>
    public static BitmapSource LoadThumbnail(string path, int maxDimension)
    {
        // First pass: read the pixel dimensions cheaply so we can constrain the correct side.
        int width = 0, height = 0;
        try
        {
            using var infoStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 16 * 1024, FileOptions.SequentialScan);
            var decoder = BitmapDecoder.Create(infoStream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            if (decoder.Frames.Count > 0)
            {
                width = decoder.Frames[0].PixelWidth;
                height = decoder.Frames[0].PixelHeight;
            }
        }
        catch
        {
            // Fall back to a plain decode below.
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width > 0 && height > 0)
        {
            if (width >= height) image.DecodePixelWidth = Math.Min(maxDimension, width);
            else image.DecodePixelHeight = Math.Min(maxDimension, height);
        }
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>Decodes an image from memory (used for video frame thumbnails).</summary>
    public static BitmapSource? DecodeFromBytes(byte[] data, int decodePixelWidth = 0)
    {
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (decodePixelWidth > 0) image.DecodePixelWidth = decodePixelWidth;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}
