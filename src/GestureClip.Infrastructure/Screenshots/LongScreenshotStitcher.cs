using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GestureClip.Infrastructure.Screenshots;

public enum LongScreenshotAppendOutcome
{
    Appended,
    Duplicate,
    NoOverlap,
    MaxHeightReached,
    InvalidFrame
}

/// <summary>
/// Incrementally stitches vertically scrolling captures into a single PNG.
/// Frames are matched by finding the smallest vertical shift whose overlapping
/// region matches the previous frame within a small pixel tolerance.
/// </summary>
public sealed class LongScreenshotStitcher
{
    public const int DefaultMaxHeight = 16000;
    private const int BytesPerPixel = 4;
    private const double MaxMismatchRatio = 0.01;
    private const int SampleColumns = 64;

    private readonly int _width;
    private readonly int _frameHeight;
    private readonly int _maxHeight;
    private byte[] _pixels;
    private int _height;
    private int _frameCount;

    private LongScreenshotStitcher(byte[] pixels, int width, int height, int maxHeight)
    {
        _pixels = pixels;
        _width = width;
        _frameHeight = height;
        _height = height;
        _maxHeight = Math.Max(height, maxHeight);
        _frameCount = 1;
    }

    public int Width => _width;

    public int Height => _height;

    public int FrameCount => _frameCount;

    public bool ReachedMaxHeight => _height >= _maxHeight;

    public static LongScreenshotStitcher? TryCreate(byte[] firstPng, int maxHeight = DefaultMaxHeight)
    {
        if (!TryDecode(firstPng, out var pixels, out var width, out var height))
        {
            return null;
        }

        return new LongScreenshotStitcher(pixels, width, height, maxHeight);
    }

    public LongScreenshotAppendOutcome Append(byte[] nextPng)
    {
        if (!TryDecode(nextPng, out var next, out var width, out var height) ||
            width != _width ||
            height != _frameHeight)
        {
            return LongScreenshotAppendOutcome.InvalidFrame;
        }

        if (_height >= _maxHeight)
        {
            return LongScreenshotAppendOutcome.MaxHeightReached;
        }

        if (IsMatch(next, width, shift: 0))
        {
            return LongScreenshotAppendOutcome.Duplicate;
        }

        var shift = FindShift(next, width);
        if (shift is null)
        {
            return LongScreenshotAppendOutcome.NoOverlap;
        }

        var newRows = shift.Value;
        var remaining = _maxHeight - _height;
        var rowsToAppend = Math.Min(newRows, remaining);
        if (rowsToAppend <= 0)
        {
            return LongScreenshotAppendOutcome.MaxHeightReached;
        }

        var stride = width * BytesPerPixel;
        var startRow = _frameHeight - newRows;
        var oldLength = _pixels.Length;
        Array.Resize(ref _pixels, oldLength + rowsToAppend * stride);
        Buffer.BlockCopy(next, startRow * stride, _pixels, oldLength, rowsToAppend * stride);
        _height += rowsToAppend;
        _frameCount++;

        return rowsToAppend < newRows || _height >= _maxHeight
            ? LongScreenshotAppendOutcome.MaxHeightReached
            : LongScreenshotAppendOutcome.Appended;
    }

    public byte[]? ToPng()
    {
        try
        {
            var bitmap = BitmapSource.Create(
                _width,
                _height,
                96,
                96,
                PixelFormats.Bgra32,
                palette: null,
                _pixels,
                _width * BytesPerPixel);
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

    private int? FindShift(byte[] next, int width)
    {
        if (_frameHeight < 2)
        {
            return null;
        }

        var minOverlap = Math.Min(_frameHeight - 1, Math.Max(4, _frameHeight / 8));
        var maxShift = _frameHeight - minOverlap;
        for (var shift = 1; shift <= maxShift; shift++)
        {
            if (IsMatch(next, width, shift))
            {
                return shift;
            }
        }

        return null;
    }

    private bool IsMatch(byte[] next, int width, int shift)
    {
        var overlap = _frameHeight - shift;
        if (overlap <= 0)
        {
            return false;
        }

        var stride = width * BytesPerPixel;
        var columnStep = Math.Max(1, width / SampleColumns);
        var columns = (width + columnStep - 1) / columnStep;
        var totalSamples = overlap * columns;
        var allowed = (int)(totalSamples * MaxMismatchRatio);
        var mismatches = 0;
        var previousBaseRow = _height - _frameHeight;

        for (var row = 0; row < overlap; row++)
        {
            var previousRowStart = (previousBaseRow + row + shift) * stride;
            var nextRowStart = row * stride;
            for (var x = 0; x < width; x += columnStep)
            {
                var p = previousRowStart + x * BytesPerPixel;
                var n = nextRowStart + x * BytesPerPixel;
                if (_pixels[p] != next[n] ||
                    _pixels[p + 1] != next[n + 1] ||
                    _pixels[p + 2] != next[n + 2])
                {
                    mismatches++;
                    if (mismatches > allowed)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static bool TryDecode(byte[] pngBytes, out byte[] pixels, out int width, out int height)
    {
        pixels = [];
        width = 0;
        height = 0;
        if (pngBytes is null || pngBytes.Length == 0)
        {
            return false;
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
                return false;
            }

            var frame = decoder.Frames[0];
            BitmapSource source = frame.Format == PixelFormats.Bgra32
                ? frame
                : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, destinationPalette: null, alphaThreshold: 0);
            width = source.PixelWidth;
            height = source.PixelHeight;
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            pixels = new byte[width * height * BytesPerPixel];
            source.CopyPixels(pixels, width * BytesPerPixel, 0);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
