using System.IO;
using System.Windows;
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
