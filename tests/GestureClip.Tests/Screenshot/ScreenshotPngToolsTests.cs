using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GestureClip.Core.Screenshot;
using GestureClip.Infrastructure.Screenshots;
using Xunit;

namespace GestureClip.Tests.Screenshot;

public sealed class ScreenshotPngToolsTests
{
    [Fact]
    public void CropToPng_returns_requested_pixel_size_and_content()
    {
        var png = CreatePng(4, 4, (x, y) => y < 1 ? (byte)255 : (byte)0);

        var cropped = ScreenshotPngTools.CropToPng(png, new ScreenshotRect(1, 1, 2, 2));

        Assert.NotNull(cropped);
        Assert.Equal((2, 2), ScreenshotPngTools.TryGetPixelSize(cropped!));
        var pixel = ReadFirstPixelBlue(cropped!);
        Assert.Equal(0, pixel);
    }

    [Fact]
    public void CropToPng_clamps_rectangle_to_bitmap_bounds()
    {
        var png = CreatePng(3, 2, (_, _) => 10);

        var cropped = ScreenshotPngTools.CropToPng(png, new ScreenshotRect(1, 1, 99, 99));

        Assert.NotNull(cropped);
        Assert.Equal((2, 1), ScreenshotPngTools.TryGetPixelSize(cropped!));
    }

    [Fact]
    public void CropToPng_rejects_invalid_input_and_empty_rectangle()
    {
        var png = CreatePng(2, 2, (_, _) => 1);

        Assert.Null(ScreenshotPngTools.CropToPng([], new ScreenshotRect(0, 0, 1, 1)));
        Assert.Null(ScreenshotPngTools.CropToPng([1, 2, 3], new ScreenshotRect(0, 0, 1, 1)));
        Assert.Null(ScreenshotPngTools.CropToPng(png, ScreenshotRect.Empty));
        Assert.Null(ScreenshotPngTools.TryGetPixelSize([1, 2, 3]));
    }

    private static byte[] CreatePng(int width, int height, Func<int, int, byte> blue)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = (y * width + x) * 4;
                pixels[index] = blue(x, y);
                pixels[index + 1] = 0;
                pixels[index + 2] = 0;
                pixels[index + 3] = 255;
            }
        }

        var bitmap = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Bgra32,
            palette: null,
            pixels,
            width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static byte ReadFirstPixelBlue(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var pixel = new byte[4];
        frame.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        return pixel[0];
    }
}
