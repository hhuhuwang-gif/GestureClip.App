using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GestureClip.Core.Screenshot;

namespace GestureClip.Infrastructure.Screenshots;

public static class ScreenshotPngTools
{
    public static byte[]? CropToPng(byte[] pngBytes, ScreenshotRect rect)
    {
        if (pngBytes is null || pngBytes.Length == 0 || rect.IsEmpty)
        {
            return null;
        }

        try
        {
            using var input = new MemoryStream(pngBytes);
            var decoder = BitmapDecoder.Create(
                input,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return null;
            }

            var frame = decoder.Frames[0];
            var clamped = ScreenshotGeometry.Clamp(
                rect,
                new ScreenshotRect(0, 0, frame.PixelWidth, frame.PixelHeight));
            if (clamped.IsEmpty)
            {
                return null;
            }

            var cropped = new CroppedBitmap(
                frame,
                new Int32Rect(clamped.X, clamped.Y, clamped.Width, clamped.Height));
            cropped.Freeze();

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(cropped));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Convert a physical-pixel capture to logical (96-DPI) pixels so it displays at the
    /// same on-screen size in browsers, chats and DPI-aware viewers on scaled displays.
    /// </summary>
    public static byte[]? RescaleToDisplaySize(byte[] pngBytes, double captureScaleFactor)
    {
        if (pngBytes is null || pngBytes.Length == 0)
        {
            return null;
        }

        if (double.IsNaN(captureScaleFactor) ||
            double.IsInfinity(captureScaleFactor) ||
            captureScaleFactor <= 1.001)
        {
            return pngBytes;
        }

        var scale = Math.Clamp(captureScaleFactor, 1.0, 4.0);
        try
        {
            using var input = new MemoryStream(pngBytes);
            var decoder = BitmapDecoder.Create(
                input,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return null;
            }

            var frame = decoder.Frames[0];
            var targetWidth = Math.Max(1, (int)Math.Round(frame.PixelWidth / scale, MidpointRounding.AwayFromZero));
            var targetHeight = Math.Max(1, (int)Math.Round(frame.PixelHeight / scale, MidpointRounding.AwayFromZero));
            if (targetWidth == frame.PixelWidth && targetHeight == frame.PixelHeight)
            {
                return pngBytes;
            }

            var transformed = new TransformedBitmap(
                frame,
                new ScaleTransform((double)targetWidth / frame.PixelWidth, (double)targetHeight / frame.PixelHeight));
            BitmapSource source = transformed.Format == PixelFormats.Bgra32
                ? transformed
                : new FormatConvertedBitmap(transformed, PixelFormats.Bgra32, destinationPalette: null, alphaThreshold: 0);
            var stride = targetWidth * 4;
            var pixels = new byte[stride * targetHeight];
            source.CopyPixels(pixels, stride, 0);

            // Logical pixels always carry 96 DPI so every viewer maps one image pixel to one DIP.
            var bitmap = BitmapSource.Create(
                targetWidth,
                targetHeight,
                96,
                96,
                PixelFormats.Bgra32,
                palette: null,
                pixels,
                stride);
            bitmap.Freeze();

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch
        {
            return null;
        }
    }

    public static (int Width, int Height)? TryGetPixelSize(byte[] pngBytes)
    {
        if (pngBytes is null || pngBytes.Length == 0)
        {
            return null;
        }

        try
        {
            using var input = new MemoryStream(pngBytes);
            var decoder = BitmapDecoder.Create(
                input,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return null;
            }

            var frame = decoder.Frames[0];
            return (frame.PixelWidth, frame.PixelHeight);
        }
        catch
        {
            return null;
        }
    }
}
