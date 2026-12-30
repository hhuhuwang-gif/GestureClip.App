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
/// Frames are matched over a content band (ignoring fixed headers, fixed
/// footers and scrollbars) with a small per-channel tolerance so smooth
/// scrolling, subpixel text rendering and minor animations do not break the
/// overlap search.
/// </summary>
public sealed class LongScreenshotStitcher
{
    public const int DefaultMaxHeight = 16000;
    private const int BytesPerPixel = 4;
    private const double MaxAverageDiff = 10.0;
    private const int ChannelTolerance = 28;
    private const int ChannelCap = 48;
    private const int ChangedPixelThreshold = 24;
    private const int SampleColumns = 64;
    private const int MaxSampledRows = 200;
    // A page full of sparse text on a plain background can scroll almost completely
    // (10%+ of pixels change strongly) while the average clipped channel difference
    // stays under MaxAverageDiff. Only call a frame a duplicate when both the average
    // difference is small and almost no pixel changed strongly.
    private const double MaxDuplicateChangedFraction = 0.002;

    private readonly int _width;
    private readonly int _frameHeight;
    private readonly int _maxHeight;
    private byte[] _pixels;
    private byte[] _lastFrame;
    private int _height;
    private int _frameCount;
    private int _headerRows;
    private int _footerRows;

    private LongScreenshotStitcher(byte[] pixels, int width, int height, int maxHeight)
    {
        _pixels = pixels;
        _lastFrame = pixels;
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

    public static LongScreenshotStitcher? TryCreateFromBgra(
        byte[] firstBgra,
        int width,
        int height,
        int maxHeight = DefaultMaxHeight)
    {
        if (width <= 0 ||
            height <= 0 ||
            firstBgra is null ||
            firstBgra.Length != width * height * BytesPerPixel)
        {
            return null;
        }

        var pixels = new byte[firstBgra.Length];
        Buffer.BlockCopy(firstBgra, 0, pixels, 0, pixels.Length);
        return new LongScreenshotStitcher(pixels, width, height, maxHeight);
    }

    public LongScreenshotAppendOutcome Append(byte[] nextPng)
    {
        if (!TryDecode(nextPng, out var next, out var width, out var height))
        {
            return LongScreenshotAppendOutcome.InvalidFrame;
        }

        return AppendPixels(next, width, height);
    }

    public LongScreenshotAppendOutcome AppendBgra(byte[] nextBgra, int width, int height)
    {
        if (width <= 0 ||
            height <= 0 ||
            nextBgra is null ||
            nextBgra.Length != width * height * BytesPerPixel)
        {
            return LongScreenshotAppendOutcome.InvalidFrame;
        }

        return AppendPixels(nextBgra, width, height);
    }

    private LongScreenshotAppendOutcome AppendPixels(byte[] next, int width, int height)
    {
        if (width != _width || height != _frameHeight)
        {
            return LongScreenshotAppendOutcome.InvalidFrame;
        }

        if (_height >= _maxHeight)
        {
            return LongScreenshotAppendOutcome.MaxHeightReached;
        }

        if (IsDuplicate(next, width))
        {
            return LongScreenshotAppendOutcome.Duplicate;
        }

        DetectFixedBands(next, width);
        var shift = FindShift(next, width);
        if (shift is null)
        {
            return LongScreenshotAppendOutcome.NoOverlap;
        }

        var newRows = shift.Value;
        var stride = width * BytesPerPixel;
        if (_frameCount == 1 && _footerRows > 0)
        {
            // The first frame still ends with its fixed footer; drop it so the
            // stitched canvas continues with scrolled content.
            var trimRows = Math.Min(_footerRows, _height);
            Array.Resize(ref _pixels, _pixels.Length - trimRows * stride);
            _height -= trimRows;
        }

        var remaining = _maxHeight - _height;
        var rowsToAppend = Math.Min(newRows, remaining);
        if (rowsToAppend <= 0)
        {
            return LongScreenshotAppendOutcome.MaxHeightReached;
        }

        var startRow = _frameHeight - _footerRows - newRows;
        if (startRow < 0)
        {
            startRow = Math.Max(0, _frameHeight - newRows);
        }

        var oldLength = _pixels.Length;
        Array.Resize(ref _pixels, oldLength + rowsToAppend * stride);
        Buffer.BlockCopy(next, startRow * stride, _pixels, oldLength, rowsToAppend * stride);
        _height += rowsToAppend;
        _frameCount++;
        _lastFrame = next;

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

    private (int Header, int Footer) DetectFixedBands(byte[] next, int width)
    {
        var maxBand = Math.Max(1, _frameHeight / 3);
        var rightSkip = Math.Max(1, (int)Math.Ceiling(width * 0.04));
        var contentWidth = Math.Max(1, width - rightSkip);
        var columnStep = Math.Max(1, contentWidth / SampleColumns);

        var header = 0;
        while (header < maxBand && RowsMatch(next, _lastFrame, header, header, width, contentWidth, columnStep))
        {
            header++;
        }

        var footer = 0;
        while (footer < maxBand &&
               RowsMatch(next, _lastFrame, _frameHeight - 1 - footer, _frameHeight - 1 - footer, width, contentWidth, columnStep))
        {
            footer++;
        }

        if (footer > 0 && !BandHasStructure(next, width, _frameHeight - footer, _frameHeight, contentWidth, columnStep))
        {
            footer = 0;
        }

        if (header > _headerRows)
        {
            _headerRows = Math.Min(header, maxBand);
        }

        if (footer > _footerRows)
        {
            _footerRows = Math.Min(footer, maxBand);
        }

        return (_headerRows, _footerRows);
    }

    private bool BandHasStructure(byte[] frame, int width, int startRow, int endRow, int contentWidth, int columnStep)
    {
        var stride = width * BytesPerPixel;
        var rowStep = Math.Max(1, (endRow - startRow) / 16);
        var first = true;
        byte b = 0, g = 0, r = 0;
        for (var row = startRow; row < endRow; row += rowStep)
        {
            var rowStart = row * stride;
            for (var x = 0; x < contentWidth; x += columnStep)
            {
                var index = rowStart + x * BytesPerPixel;
                if (first)
                {
                    b = frame[index];
                    g = frame[index + 1];
                    r = frame[index + 2];
                    first = false;
                    continue;
                }

                if (Math.Abs(frame[index] - b) > ChannelTolerance ||
                    Math.Abs(frame[index + 1] - g) > ChannelTolerance ||
                    Math.Abs(frame[index + 2] - r) > ChannelTolerance)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool RowsMatch(
        byte[] a,
        byte[] b,
        int rowA,
        int rowB,
        int width,
        int contentWidth,
        int columnStep)
    {
        var stride = width * BytesPerPixel;
        var startA = rowA * stride;
        var startB = rowB * stride;
        for (var x = 0; x < contentWidth; x += columnStep)
        {
            var pa = startA + x * BytesPerPixel;
            var pb = startB + x * BytesPerPixel;
            if (Math.Abs(a[pa] - b[pb]) > ChannelTolerance ||
                Math.Abs(a[pa + 1] - b[pb + 1]) > ChannelTolerance ||
                Math.Abs(a[pa + 2] - b[pb + 2]) > ChannelTolerance)
            {
                return false;
            }
        }

        return true;
    }

    private bool IsDuplicate(byte[] next, int width)
    {
        var score = ScoreShift(next, width, 0);
        return score.Mean <= MaxAverageDiff && score.ChangedFraction <= MaxDuplicateChangedFraction;
    }

    private int? FindShift(byte[] next, int width)
    {
        if (_frameHeight < 2)
        {
            return null;
        }

        var minOverlap = Math.Min(_frameHeight - 1, Math.Max(4, _frameHeight / 8));
        var maxShift = _frameHeight - minOverlap;
        int? bestShift = null;
        var bestScore = double.MaxValue;
        for (var shift = 1; shift <= maxShift; shift++)
        {
            var score = ScoreShift(next, width, shift);
            if (score.Mean <= MaxAverageDiff && score.Mean < bestScore)
            {
                bestScore = score.Mean;
                bestShift = shift;
            }
        }

        return bestShift;
    }

    /// <summary>
    /// Average per-channel clipped difference between the previous frame and the
    /// next frame shifted by <paramref name="shift"/> rows, plus the fraction of
    /// sampled pixels whose strongest channel changed by more than
    /// <see cref="ChangedPixelThreshold"/>. Returns <see cref="ShiftScore.NoMatch"/>
    /// when the shift cannot match. Comparing magnitudes instead of exact pixels
    /// tolerates smooth scrolling frames and subpixel text rendering while still
    /// rejecting neighbouring rows.
    /// </summary>
    private ShiftScore ScoreShift(byte[] next, int width, int shift)
    {
        // Content rows of the next frame that have a corresponding row in the
        // previous frame: [header, frameHeight - footer - shift).
        var minBandRows = Math.Max(4, _frameHeight / 8);
        var endRow = _frameHeight - _footerRows - shift;
        var startRow = _headerRows;
        if (endRow - startRow < minBandRows)
        {
            // Bands may have been misdetected (for example a full-screen dialog);
            // relax the header then the footer assumption.
            startRow = 0;
            if (endRow - startRow < minBandRows)
            {
                endRow = _frameHeight - shift;
            }
        }

        if (endRow <= startRow)
        {
            return ShiftScore.NoMatch;
        }

        // Ignore the right edge where the scrollbar thumb moves.
        var rightSkip = Math.Max(1, (int)Math.Ceiling(width * 0.04));
        var contentWidth = Math.Max(1, width - rightSkip);
        var columnStep = Math.Max(1, contentWidth / SampleColumns);
        var rowCount = endRow - startRow;
        var rowStep = Math.Max(1, rowCount / MaxSampledRows);
        var sampledRows = (rowCount + rowStep - 1) / rowStep;
        var columns = (contentWidth + columnStep - 1) / columnStep;
        var sampleCount = sampledRows * columns;
        if (sampleCount <= 0)
        {
            return ShiftScore.NoMatch;
        }

        var maxSum = sampleCount * 3 * MaxAverageDiff;
        double sum = 0;
        var changed = 0;
        var stride = width * BytesPerPixel;
        for (var row = startRow; row < endRow; row += rowStep)
        {
            var previousRowStart = (row + shift) * stride;
            var nextRowStart = row * stride;
            for (var x = 0; x < contentWidth; x += columnStep)
            {
                var p = previousRowStart + x * BytesPerPixel;
                var n = nextRowStart + x * BytesPerPixel;
                var db = Math.Abs(_lastFrame[p] - next[n]);
                var dg = Math.Abs(_lastFrame[p + 1] - next[n + 1]);
                var dr = Math.Abs(_lastFrame[p + 2] - next[n + 2]);
                sum += Math.Min(ChannelCap, db) + Math.Min(ChannelCap, dg) + Math.Min(ChannelCap, dr);
                if (db > ChangedPixelThreshold || dg > ChangedPixelThreshold || dr > ChangedPixelThreshold)
                {
                    changed++;
                }

                if (sum > maxSum)
                {
                    return ShiftScore.NoMatch;
                }
            }
        }

        return new ShiftScore(sum / (sampleCount * 3), changed / (double)sampleCount);
    }

    private readonly record struct ShiftScore(double Mean, double ChangedFraction)
    {
        public static ShiftScore NoMatch => new(double.MaxValue, 1.0);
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
