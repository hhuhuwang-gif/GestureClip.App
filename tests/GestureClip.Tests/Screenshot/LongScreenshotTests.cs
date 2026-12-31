using System.Windows.Media;
using System.Windows.Media.Imaging;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Gestures;
using GestureClip.Core.Screenshot;
using GestureClip.Features.Screenshots;
using GestureClip.Infrastructure.Screenshots;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Screenshot;

public sealed class LongScreenshotStitcherTests
{
    [Fact]
    public void Append_stitches_vertical_scroll_frames_without_duplicating_overlap()
    {
        var stitcher = LongScreenshotStitcher.TryCreate(RenderFrame(12, 20, 0));
        Assert.NotNull(stitcher);

        Assert.Equal(LongScreenshotAppendOutcome.Appended, stitcher!.Append(RenderFrame(12, 20, 8)));
        Assert.Equal(28, stitcher.Height);
        Assert.Equal(2, stitcher.FrameCount);

        Assert.Equal(LongScreenshotAppendOutcome.Appended, stitcher.Append(RenderFrame(12, 20, 16)));
        Assert.Equal(36, stitcher.Height);
        Assert.Equal(3, stitcher.FrameCount);

        var png = stitcher.ToPng();
        Assert.NotNull(png);
        var pixels = DecodePng(png!, out var width, out var height);
        Assert.Equal(12, width);
        Assert.Equal(36, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                AssertPixel(pixels, width, x, y, DocumentPixel(y, x, 0));
            }
        }
    }

    [Fact]
    public void Append_reports_duplicate_frame_without_growing()
    {
        var frame = RenderFrame(12, 20, 0);
        var stitcher = LongScreenshotStitcher.TryCreate(frame)!;

        Assert.Equal(LongScreenshotAppendOutcome.Duplicate, stitcher.Append(frame));
        Assert.Equal(20, stitcher.Height);
        Assert.Equal(1, stitcher.FrameCount);
    }

    [Fact]
    public void Append_stitches_sparse_text_scroll_even_when_average_difference_is_low()
    {
        var width = 200;
        var height = 150;
        var headerRows = 5;
        var footerRows = 7;
        var first = RenderSparseChromeBgra(width, height, headerRows, footerRows, documentOffset: 0);
        var second = RenderSparseChromeBgra(width, height, headerRows, footerRows, documentOffset: 10);

        // Regression: on a white page with sparse text, a real scroll changes a
        // noticeable fraction of pixels while the clipped whole-frame mean stays
        // under MaxAverageDiff; the old duplicate check treated that as no movement.
        var (mean, changed) = CompareBgra(first, second);
        Assert.True(mean < 10, $"mean={mean:F2}");
        Assert.True(changed > 0.002, $"changed={changed:P2}");

        var stitcher = LongScreenshotStitcher.TryCreateFromBgra(first, width, height)!;
        Assert.Equal(LongScreenshotAppendOutcome.Appended, stitcher.AppendBgra(second, width, height));
        Assert.Equal(2, stitcher.FrameCount);
        Assert.Equal(height - footerRows + 10, stitcher.Height);

        // A genuinely identical frame is still rejected as a duplicate.
        Assert.Equal(LongScreenshotAppendOutcome.Duplicate, stitcher.AppendBgra(second, width, height));
        Assert.Equal(2, stitcher.FrameCount);

        // Last stitched row must be the document row appended from the second frame.
        var png = stitcher.ToPng();
        Assert.NotNull(png);
        var pixels = DecodePng(png!, out var outWidth, out var outHeight);
        Assert.Equal(width, outWidth);
        Assert.Equal(height - footerRows + 10, outHeight);
        var lastRowDocumentRow = 10 + (height - 1 - footerRows - headerRows);
        for (var x = 0; x < width; x++)
        {
            AssertPixel(pixels, outWidth, x, outHeight - 1, SparseTextPixel(lastRowDocumentRow, x));
        }
    }

    [Fact]
    public void Append_reports_no_overlap_for_unrelated_frame()
    {
        var stitcher = LongScreenshotStitcher.TryCreate(RenderFrame(12, 20, 0))!;

        var outcome = stitcher.Append(RenderFrame(12, 20, 100, seed: 73));

        Assert.Equal(LongScreenshotAppendOutcome.NoOverlap, outcome);
        Assert.Equal(20, stitcher.Height);
        Assert.Equal(1, stitcher.FrameCount);
    }

    [Fact]
    public void Append_truncates_at_max_height_and_reports_reason()
    {
        var stitcher = LongScreenshotStitcher.TryCreate(RenderFrame(12, 20, 0), maxHeight: 24)!;

        var outcome = stitcher.Append(RenderFrame(12, 20, 8));

        Assert.Equal(LongScreenshotAppendOutcome.MaxHeightReached, outcome);
        Assert.True(stitcher.ReachedMaxHeight);
        Assert.Equal(24, stitcher.Height);
        Assert.Equal(2, stitcher.FrameCount);
        var size = ScreenshotPngTools.TryGetPixelSize(stitcher.ToPng()!);
        Assert.Equal((12, 24), size);
    }

    [Fact]
    public void Append_rejects_invalid_or_resized_frames()
    {
        var stitcher = LongScreenshotStitcher.TryCreate(RenderFrame(12, 20, 0))!;

        Assert.Equal(LongScreenshotAppendOutcome.InvalidFrame, stitcher.Append(RenderFrame(10, 20, 8)));
        Assert.Equal(LongScreenshotAppendOutcome.InvalidFrame, stitcher.Append([1, 2, 3]));
        Assert.Null(LongScreenshotStitcher.TryCreate([]));
        Assert.Null(LongScreenshotStitcher.TryCreate([1, 2, 3]));
    }

    [Fact]
    public void AppendBgra_stitches_without_png_and_matches_png_result()
    {
        var firstPng = RenderFrame(12, 20, 0);
        var secondPng = RenderFrame(12, 20, 8);
        var firstPixels = DecodePng(firstPng, out var width, out var height);
        var secondPixels = DecodePng(secondPng, out _, out _);

        Assert.Null(LongScreenshotStitcher.TryCreateFromBgra(new byte[4], 2, 2));

        var fromPng = LongScreenshotStitcher.TryCreate(firstPng)!;
        var fromRaw = LongScreenshotStitcher.TryCreateFromBgra(firstPixels, width, height)!;
        Assert.Equal(LongScreenshotAppendOutcome.InvalidFrame, fromRaw.AppendBgra(new byte[3], width, height));
        Assert.Equal(fromPng.Append(secondPng), fromRaw.AppendBgra(secondPixels, width, height));
        Assert.Equal(fromPng.Height, fromRaw.Height);
        Assert.Equal(fromPng.ToPng(), fromRaw.ToPng());
    }

    [Fact]
    public void Append_stitches_when_page_has_fixed_header_footer_and_moving_scrollbar()
    {
        var width = 64;
        var height = 60;
        var headerRows = 5;
        var footerRows = 7;
        var first = RenderChromeFrame(width, height, headerRows, footerRows, documentOffset: 0, scrollbarPos: 6);
        var second = RenderChromeFrame(width, height, headerRows, footerRows, documentOffset: 12, scrollbarPos: 14);
        var third = RenderChromeFrame(width, height, headerRows, footerRows, documentOffset: 24, scrollbarPos: 22);
        var stitcher = LongScreenshotStitcher.TryCreate(first)!;

        Assert.Equal(LongScreenshotAppendOutcome.Appended, stitcher.Append(second));
        Assert.Equal(2, stitcher.FrameCount);
        Assert.Equal(height - footerRows + 12, stitcher.Height);

        Assert.Equal(LongScreenshotAppendOutcome.Appended, stitcher.Append(third));
        Assert.Equal(3, stitcher.FrameCount);
        Assert.Equal(height - footerRows + 24, stitcher.Height);

        var png = stitcher.ToPng();
        Assert.NotNull(png);
        var pixels = DecodePng(png!, out var outWidth, out var outHeight);
        Assert.Equal(width, outWidth);
        Assert.Equal(height - footerRows + 24, outHeight);
        // Row right after the first frame's visible content must contain the document
        // row that was hidden behind the fixed footer in the first frame.
        var contentRow = height - footerRows;
        var documentRow = contentRow - headerRows;
        var index = (contentRow * width + 20) * 4;
        var expected = DocumentPixel(documentRow, 20, 0);
        Assert.Equal(expected.B, pixels[index]);
        Assert.Equal(expected.G, pixels[index + 1]);
        Assert.Equal(expected.R, pixels[index + 2]);
    }

    [Fact]
    public void Append_tolerates_subpixel_rendering_noise_and_scrollbar_changes()
    {
        var first = RenderFrame(40, 60, 0);
        var second = AddNoiseAndScrollbar(
            RenderFrame(40, 60, 14),
            width: 40,
            height: 60,
            noise: 8,
            scrollbarColumn: 38);
        var stitcher = LongScreenshotStitcher.TryCreate(first)!;

        Assert.Equal(LongScreenshotAppendOutcome.Appended, stitcher.Append(second));
        Assert.Equal(74, stitcher.Height);
    }

    private static byte[] RenderChromeFrame(
        int width,
        int height,
        int headerRows,
        int footerRows,
        int documentOffset,
        int scrollbarPos)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                byte b, g, r;
                if (y < headerRows)
                {
                    // Fixed header: dark bar with a bright logo block.
                    (b, g, r) = x is >= 2 and < 12 ? ((byte)40, (byte)220, (byte)240) : ((byte)30, (byte)30, (byte)32);
                }
                else if (y >= height - footerRows)
                {
                    // Fixed footer: light bar with a button block.
                    (b, g, r) = x is >= 20 and < 40 ? ((byte)250, (byte)250, (byte)255) : ((byte)210, (byte)210, (byte)215);
                }
                else
                {
                    var documentRow = documentOffset + (y - headerRows);
                    (b, g, r) = DocumentPixel(documentRow, x, 0);
                }

                if (x == width - 1 && y >= scrollbarPos && y < scrollbarPos + 18)
                {
                    (b, g, r) = ((byte)140, (byte)140, (byte)140);
                }

                var index = (y * width + x) * 4;
                pixels[index] = b;
                pixels[index + 1] = g;
                pixels[index + 2] = r;
                pixels[index + 3] = 255;
            }
        }

        return EncodePng(pixels, width, height);
    }

    private static byte[] AddNoiseAndScrollbar(byte[] png, int width, int height, int noise, int scrollbarColumn)
    {
        var pixels = DecodePng(png, out var w, out var h);
        Assert.Equal(width, w);
        Assert.Equal(height, h);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = (y * width + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    var delta = ((y + x + c) % 3 - 1) * noise;
                    pixels[index + c] = (byte)Math.Clamp(pixels[index + c] + delta, 0, 255);
                }
                if (x == scrollbarColumn)
                {
                    pixels[index] = 120;
                    pixels[index + 1] = 120;
                    pixels[index + 2] = 120;
                }
            }
        }

        return EncodePng(pixels, width, height);
    }

    private static void AssertPixel(byte[] pixels, int width, int x, int y, (byte B, byte G, byte R) expected)
    {
        var index = (y * width + x) * 4;
        Assert.Equal(expected.B, pixels[index]);
        Assert.Equal(expected.G, pixels[index + 1]);
        Assert.Equal(expected.R, pixels[index + 2]);
    }

    private static (byte B, byte G, byte R) DocumentPixel(int documentRow, int x, int seed) =>
        ((byte)((documentRow * 13 + x * 5 + seed) % 256),
         (byte)((documentRow * 7 + x * 3 + seed) % 256),
         (byte)((documentRow * 3 + x * 11 + seed) % 256));

    private static byte[] RenderFrame(int width, int height, int documentOffset, int seed = 0)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = DocumentPixel(documentOffset + y, x, seed);
                var index = (y * width + x) * 4;
                pixels[index] = color.B;
                pixels[index + 1] = color.G;
                pixels[index + 2] = color.R;
                pixels[index + 3] = 255;
            }
        }

        return EncodePng(pixels, width, height);
    }

    private static byte[] RenderSparseChromeBgra(
        int width,
        int height,
        int headerRows,
        int footerRows,
        int documentOffset)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                (byte B, byte G, byte R) color;
                if (y < headerRows)
                {
                    color = ((byte)18, (byte)18, (byte)20);
                }
                else if (y >= height - footerRows)
                {
                    color = x is >= 40 and < 80
                        ? ((byte)230, (byte)230, (byte)235)
                        : ((byte)120, (byte)20, (byte)20);
                }
                else
                {
                    color = SparseTextPixel(documentOffset + (y - headerRows), x);
                }

                var index = (y * width + x) * 4;
                pixels[index] = color.B;
                pixels[index + 1] = color.G;
                pixels[index + 2] = color.R;
                pixels[index + 3] = 255;
            }
        }

        return pixels;
    }

    internal static (byte B, byte G, byte R) SparseTextPixel(int documentRow, int x)
    {
        var hasInk = ((documentRow * 131 + x * 17 + (x * x * 3)) % 29) < 2;
        return hasInk ? ((byte)25, (byte)25, (byte)25) : ((byte)255, (byte)255, (byte)255);
    }

    private static (double Mean, double ChangedFraction) CompareBgra(byte[] a, byte[] b)
    {
        long sum = 0;
        long changed = 0;
        var pixels = Math.Max(1, a.Length / 4);
        for (var i = 0; i < a.Length; i += 4)
        {
            var db = Math.Abs(a[i] - b[i]);
            var dg = Math.Abs(a[i + 1] - b[i + 1]);
            var dr = Math.Abs(a[i + 2] - b[i + 2]);
            sum += Math.Min(48, db) + Math.Min(48, dg) + Math.Min(48, dr);
            if (db > 24 || dg > 24 || dr > 24)
            {
                changed++;
            }
        }

        return (sum / (pixels * 3.0), changed / (double)pixels);
    }

    internal static byte[] EncodePng(byte[] pixels, int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    internal static byte[] DecodePng(byte[] png, out int width, out int height)
    {
        using var stream = new MemoryStream(png);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        BitmapSource source = frame.Format == PixelFormats.Bgra32
            ? frame
            : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        width = source.PixelWidth;
        height = source.PixelHeight;
        var pixels = new byte[width * height * 4];
        source.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }
}

public sealed class LongScreenshotCaptureServiceTests
{
    [Fact]
    public async Task CaptureLong_auto_scroll_stitches_frames_until_no_new_content()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 50 };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset =
                Math.Min(source.DocumentHeight - source.FrameHeight, source.ScrollOffset + 10)
        };
        var selector = new FakeSelector { Selection = new ScreenshotRect(0, 0, 20, 30) };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var service = CreateService(source, selector, writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.NoNewContent, result.Reason);
        Assert.True(result.Succeeded);
        Assert.Equal(3, result.FrameCount);
        Assert.Equal(20, result.Width);
        Assert.Equal(50, result.Height);
        Assert.Empty(prompt.Calls);
        Assert.Equal(3, wheel.Calls.Count);
        Assert.All(wheel.Calls, call =>
        {
            Assert.Equal(-120, call.Delta);
            Assert.Equal(10, call.X);
            Assert.Equal(15, call.Y);
        });
        var written = Assert.Single(writer.Images);
        var bytes = Convert.FromBase64String(written);
        Assert.Equal((20, 50), ScreenshotPngTools.TryGetPixelSize(bytes));
        var pixels = LongScreenshotStitcherTests.DecodePng(bytes, out var width, out var height);
        Assert.Equal(20, width);
        Assert.Equal(50, height);
        for (var y = 0; y < 50; y++)
        {
            var expected = DocumentPixel(y, 0, 0);
            var index = (y * width) * 4;
            Assert.Equal(expected.B, pixels[index]);
            Assert.Equal(expected.G, pixels[index + 1]);
            Assert.Equal(expected.R, pixels[index + 2]);
        }
    }

    [Fact]
    public async Task CaptureLong_auto_scroll_keeps_scrolling_sparse_text_page_instead_of_false_no_movement()
    {
        var source = new FakeDocumentCaptureSource
        {
            VirtualBounds = new ScreenshotRect(0, 0, 200, 150),
            FrameWidth = 200,
            FrameHeight = 150,
            DocumentHeight = 190,
            SparseText = true
        };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset =
                Math.Min(source.DocumentHeight - source.FrameHeight, source.ScrollOffset + 10)
        };
        var selector = new FakeSelector { Selection = new ScreenshotRect(0, 0, 200, 150) };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var service = CreateService(source, selector, writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.NoNewContent, result.Reason);
        Assert.True(result.Succeeded);
        Assert.Equal(5, result.FrameCount);
        Assert.Equal(200, result.Width);
        Assert.Equal(183, result.Height);
        Assert.Empty(prompt.Calls);
        Assert.Equal(5, wheel.Calls.Count);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((200, 183), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_stitches_using_raw_capture_fast_path()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 50, UseRawCapture = true };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset =
                Math.Min(source.DocumentHeight - source.FrameHeight, source.ScrollOffset + 10)
        };
        var selector = new FakeSelector { Selection = new ScreenshotRect(0, 0, 20, 30) };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var service = CreateService(source, selector, writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(3, result.FrameCount);
        Assert.Equal(50, result.Height);
        Assert.Empty(prompt.Calls);
        // Only the initial full-screen overlay capture uses PNG; scroll frames use raw BGRA.
        Assert.Equal(1, source.PngCaptureCount);
    }

    [Fact]
    public async Task CaptureLong_when_toolbar_chooses_finish_writes_single_region_without_scrolling()
    {
        var source = new FakeDocumentCaptureSource();
        var wheel = new FakeWheelSynthesizer();
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var selector = new FakeSelector
        {
            Selection = new ScreenshotRect(0, 0, 20, 30),
            Action = ScreenshotSelectionAction.Finish
        };
        var service = CreateService(source, selector, writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Completed, result.Reason);
        Assert.True(result.Succeeded);
        Assert.Equal(1, result.FrameCount);
        Assert.Equal(20, result.Width);
        Assert.Equal(30, result.Height);
        Assert.Empty(wheel.Calls);
        Assert.Empty(prompt.Calls);
        var written = Assert.Single(writer.Images);
        Assert.Equal((20, 30), ScreenshotPngTools.TryGetPixelSize(Convert.FromBase64String(written)));
    }

    [Fact]
    public async Task CaptureLong_scales_wheel_delta_to_selection_height_and_activates_window_once()
    {
        var source = new FakeDocumentCaptureSource
        {
            VirtualBounds = new ScreenshotRect(0, 0, 20, 900),
            FrameWidth = 20,
            FrameHeight = 900,
            DocumentHeight = 1800
        };
        var selector = new FakeSelector { Selection = new ScreenshotRect(0, 0, 20, 900) };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (delta, _, _) => source.ScrollOffset += Math.Abs(delta) / 120 * 100
        };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var service = CreateService(source, selector, writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(1, source.ActivateCount);
        Assert.NotEmpty(wheel.Calls);
        // 900px selection * 0.35 = 315px -> 3 wheel notches -> delta -360.
        Assert.Equal(-360, wheel.Calls[0].Delta);
        Assert.Empty(prompt.Calls);
    }

    [Fact]
    public async Task CaptureLong_auto_scroll_waits_for_smooth_scroll_to_settle_before_matching()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 80 };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset = 20
        };
        source.BeforeCapture = count =>
        {
            if (count == 2)
            {
                source.ScrollOffset = 0;
            }
            else if (count == 3)
            {
                source.ScrollOffset = 10;
            }
            else if (count >= 4)
            {
                source.ScrollOffset = 20;
            }
        };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var service = new ScreenshotCaptureService(
            source,
            new FakeSelector(),
            writer,
            prompt,
            wheel,
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.FromMilliseconds(1));

        var result = await service.CaptureLongAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.FrameCount);
        Assert.Empty(prompt.Calls);
    }

    [Fact]
    public async Task CaptureLong_auto_scroll_duplicate_retries_until_smooth_scroll_finishes()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 60 };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) =>
            {
                // Simulate smooth scrolling: the page only moves after a later capture.
                source.ScrollOffset = 25;
            }
        };
        source.BeforeCapture = count =>
        {
            // Capture #1 is the initial full screen; #2 is the first duplicate,
            // #3 is the first duplicate retry which finally sees the scrolled content.
            if (count == 2)
            {
                source.ScrollOffset = 0;
            }
            else if (count == 3)
            {
                source.ScrollOffset = 25;
            }
        };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var service = CreateService(source, new FakeSelector(), writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.FrameCount);
        Assert.Empty(prompt.Calls);
        Assert.Single(writer.Images);
    }

    [Fact]
    public async Task CaptureLong_first_auto_scroll_no_movement_enters_manual_finish_and_keeps_content()
    {
        var source = new FakeDocumentCaptureSource();
        var wheel = new FakeWheelSynthesizer();
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Finish };
        var service = CreateService(source, new FakeSelector(), writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Completed, result.Reason);
        Assert.True(result.Succeeded);
        Assert.Equal(1, result.FrameCount);
        Assert.Equal(30, result.Height);
        Assert.Single(wheel.Calls);
        var call = Assert.Single(prompt.Calls);
        Assert.Equal((1, 30), call);
        Assert.Single(writer.Images);
    }

    [Fact]
    public async Task CaptureLong_manual_continue_captures_after_user_scrolls()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 50 };
        var wheel = new FakeWheelSynthesizer();
        var writer = new FakeClipboardWriter();
        var promptCalls = 0;
        var prompt = new FakeScrollPrompt
        {
            Handler = (_, _) =>
            {
                promptCalls++;
                if (promptCalls == 1)
                {
                    source.ScrollOffset = 10;
                    return ManualScrollDecision.Continue;
                }

                if (promptCalls == 2)
                {
                    source.ScrollOffset = 20;
                    return ManualScrollDecision.Continue;
                }

                return ManualScrollDecision.Finish;
            }
        };
        var service = CreateService(source, new FakeSelector(), writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Completed, result.Reason);
        Assert.Equal(3, result.FrameCount);
        Assert.Equal(50, result.Height);
        Assert.Equal(3, prompt.Calls.Count);
        Assert.Equal((1, 30), prompt.Calls[0]);
        Assert.Equal((2, 40), prompt.Calls[1]);
        Assert.Equal((3, 50), prompt.Calls[2]);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((20, 50), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_manual_cancel_does_not_write_clipboard()
    {
        var source = new FakeDocumentCaptureSource();
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Cancel };
        var service = CreateService(source, new FakeSelector(), writer, new FakeWheelSynthesizer(), prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Cancelled, result.Reason);
        Assert.False(result.Succeeded);
        Assert.Null(result.Png);
        Assert.Empty(writer.Images);
        Assert.Single(prompt.Calls);
    }

    [Fact]
    public async Task CaptureLong_selection_cancel_does_not_scroll_or_write()
    {
        var source = new FakeDocumentCaptureSource();
        var wheel = new FakeWheelSynthesizer();
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt();
        var selector = new FakeSelector { Selection = null };
        var service = CreateService(source, selector, writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Cancelled, result.Reason);
        Assert.Empty(writer.Images);
        Assert.Empty(wheel.Calls);
        Assert.Empty(prompt.Calls);
        Assert.Equal(1, source.CaptureCount);
    }

    [Fact]
    public async Task CaptureLong_no_overlap_enters_manual_fallback_without_losing_first_frame()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 120 };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset = 29
        };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Finish };
        var service = CreateService(source, new FakeSelector(), writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Completed, result.Reason);
        Assert.Equal(1, result.FrameCount);
        Assert.Equal(30, result.Height);
        Assert.Single(prompt.Calls);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((20, 30), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_manual_continue_with_no_new_content_finishes_and_keeps_content()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 30 };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Continue };
        var service = CreateService(source, new FakeSelector(), writer, new FakeWheelSynthesizer(), prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.NoNewContent, result.Reason);
        Assert.True(result.Succeeded);
        Assert.Equal(1, result.FrameCount);
        Assert.Equal(30, result.Height);
        Assert.Single(prompt.Calls);
        Assert.Equal((1, 30), prompt.Calls[0]);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((20, 30), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_manual_capture_failure_reprompts_and_finish_keeps_content()
    {
        var source = new FakeDocumentCaptureSource();
        var writer = new FakeClipboardWriter();
        var promptCalls = 0;
        var prompt = new FakeScrollPrompt
        {
            Handler = (_, _) =>
            {
                promptCalls++;
                if (promptCalls == 1)
                {
                    source.FailNextCapture = true;
                    return ManualScrollDecision.Continue;
                }

                return ManualScrollDecision.Finish;
            }
        };
        var service = CreateService(source, new FakeSelector(), writer, new FakeWheelSynthesizer(), prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Completed, result.Reason);
        Assert.True(result.Succeeded);
        Assert.Equal(1, result.FrameCount);
        Assert.Equal(2, prompt.Calls.Count);
        Assert.Equal((1, 30), prompt.Calls[0]);
        Assert.Equal((1, 30), prompt.Calls[1]);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((20, 30), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_no_overlap_manual_recovery_stitches_remaining_content()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 60 };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset = 29
        };
        var writer = new FakeClipboardWriter();
        var promptCalls = 0;
        var prompt = new FakeScrollPrompt
        {
            Handler = (_, _) =>
            {
                promptCalls++;
                if (promptCalls == 1)
                {
                    source.ScrollOffset = 10;
                    return ManualScrollDecision.Continue;
                }

                if (promptCalls == 2)
                {
                    source.ScrollOffset = 20;
                    return ManualScrollDecision.Continue;
                }

                return ManualScrollDecision.Finish;
            }
        };
        var service = CreateService(source, new FakeSelector(), writer, wheel, prompt);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.Completed, result.Reason);
        Assert.Equal(3, result.FrameCount);
        Assert.Equal(20, result.Width);
        Assert.Equal(50, result.Height);
        Assert.Equal(3, prompt.Calls.Count);
        Assert.Equal((1, 30), prompt.Calls[0]);
        Assert.Equal((2, 40), prompt.Calls[1]);
        Assert.Equal((3, 50), prompt.Calls[2]);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((20, 50), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_failures_return_failed_and_release_busy_guard()
    {
        var source = new FakeDocumentCaptureSource { FailNextCapture = true };
        var writer = new FakeClipboardWriter();
        var prompt = new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Finish };
        var service = CreateService(source, new FakeSelector(), writer, new FakeWheelSynthesizer(), prompt);

        var first = await service.CaptureLongAsync();
        Assert.Equal(LongScreenshotEndReason.Failed, first.Reason);
        Assert.Empty(writer.Images);

        writer.ThrowOnWrite = true;
        var second = await service.CaptureLongAsync();
        Assert.Equal(LongScreenshotEndReason.Failed, second.Reason);

        writer.ThrowOnWrite = false;
        var third = await service.CaptureLongAsync();
        Assert.Equal(LongScreenshotEndReason.Completed, third.Reason);
        Assert.Single(writer.Images);
    }

    [Fact]
    public async Task CaptureLong_cancelled_token_returns_cancelled_without_capture()
    {
        var source = new FakeDocumentCaptureSource();
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, new FakeSelector(), writer, new FakeWheelSynthesizer(), new FakeScrollPrompt());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await service.CaptureLongAsync(cts.Token);

        Assert.Equal(LongScreenshotEndReason.Cancelled, result.Reason);
        Assert.Equal(0, source.CaptureCount);
        Assert.Empty(writer.Images);
    }

    [Fact]
    public async Task CaptureLong_success_reports_completion_feedback_once()
    {
        var source = new FakeDocumentCaptureSource { DocumentHeight = 50 };
        var wheel = new FakeWheelSynthesizer
        {
            OnWheel = (_, _, _) => source.ScrollOffset =
                Math.Min(source.DocumentHeight - source.FrameHeight, source.ScrollOffset + 10)
        };
        var feedback = new FakeLongScreenshotFeedback();
        var service = CreateService(
            source,
            new FakeSelector(),
            new FakeClipboardWriter(),
            wheel,
            new FakeScrollPrompt(),
            feedback);

        var result = await service.CaptureLongAsync();

        Assert.Equal(LongScreenshotEndReason.NoNewContent, result.Reason);
        var notified = Assert.Single(feedback.Results);
        Assert.Equal(result, notified);
    }

    [Fact]
    public async Task CaptureLong_failures_report_feedback_but_cancel_does_not()
    {
        var source = new FakeDocumentCaptureSource { FailNextCapture = true };
        var writer = new FakeClipboardWriter();
        var feedback = new FakeLongScreenshotFeedback();
        var service = CreateService(
            source,
            new FakeSelector(),
            writer,
            new FakeWheelSynthesizer(),
            new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Finish },
            feedback);

        var failed = await service.CaptureLongAsync();
        Assert.Equal(LongScreenshotEndReason.Failed, failed.Reason);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelled = await service.CaptureLongAsync(cts.Token);
        Assert.Equal(LongScreenshotEndReason.Cancelled, cancelled.Reason);

        Assert.Equal([LongScreenshotEndReason.Failed], feedback.Results.Select(item => item.Reason));
    }

    [Fact]
    public async Task CaptureRegion_long_flow_reports_completion_feedback()
    {
        var source = new FakeDocumentCaptureSource();
        var feedback = new FakeLongScreenshotFeedback();
        var writer = new FakeClipboardWriter();
        var service = CreateService(
            source,
            new FakeSelector(),
            writer,
            new FakeWheelSynthesizer(),
            new FakeScrollPrompt { Handler = (_, _) => ManualScrollDecision.Finish },
            feedback);

        var ok = await service.CaptureRegionAsync();

        Assert.True(ok);
        var notified = Assert.Single(feedback.Results);
        Assert.True(notified.Succeeded);
        Assert.True(notified.Width > 0 && notified.Height > 0);
    }

    private static ScreenshotCaptureService CreateService(
        FakeDocumentCaptureSource source,
        FakeSelector selector,
        FakeClipboardWriter writer,
        FakeWheelSynthesizer wheel,
        FakeScrollPrompt prompt,
        ILongScreenshotFeedback? feedback = null) =>
        new(
            source,
            selector,
            writer,
            prompt,
            wheel,
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.Zero,
            feedback);

    private static (byte B, byte G, byte R) DocumentPixel(int documentRow, int x, int seed) =>
        ((byte)((documentRow * 13 + x * 5 + seed) % 256),
         (byte)((documentRow * 7 + x * 3 + seed) % 256),
         (byte)((documentRow * 3 + x * 11 + seed) % 256));

    private static (byte B, byte G, byte R) SparseFramePixel(int scrollOffset, int y, int x, int frameHeight)
    {
        const int headerRows = 5;
        const int footerRows = 7;
        if (y < headerRows)
        {
            return ((byte)18, (byte)18, (byte)20);
        }

        if (y >= frameHeight - footerRows)
        {
            return x is >= 40 and < 80
                ? ((byte)230, (byte)230, (byte)235)
                : ((byte)120, (byte)20, (byte)20);
        }

        return LongScreenshotStitcherTests.SparseTextPixel(scrollOffset + (y - headerRows), x);
    }

    private sealed class FakeDocumentCaptureSource : IScreenCaptureSource
    {
        private int _scrollOffset;

        public ScreenshotRect VirtualBounds { get; set; } = new(0, 0, 20, 30);
        public int FrameWidth { get; set; } = 20;
        public int FrameHeight { get; set; } = 30;
        public int DocumentHeight { get; set; } = 60;
        public int CaptureCount { get; private set; }
        public int PngCaptureCount { get; private set; }
        public bool UseRawCapture { get; set; }
        public bool SparseText { get; set; }
        public bool FailNextCapture { get; set; }
        public Action<int>? BeforeCapture { get; set; }
        public int ActivateCount { get; private set; }

        public int ScrollOffset
        {
            get => _scrollOffset;
            set => _scrollOffset = Math.Clamp(value, 0, Math.Max(0, DocumentHeight - FrameHeight));
        }

        public ScreenshotRect GetVirtualScreenBounds() => VirtualBounds;

        public byte[]? CapturePng(ScreenshotRect bounds)
        {
            PngCaptureCount++;
            var pixels = CapturePixels();
            return pixels is null
                ? null
                : LongScreenshotStitcherTests.EncodePng(pixels, FrameWidth, FrameHeight);
        }

        public byte[]? CaptureBgra(ScreenshotRect bounds, out int width, out int height)
        {
            if (!UseRawCapture)
            {
                width = 0;
                height = 0;
                return null;
            }

            var pixels = CapturePixels();
            width = pixels is null ? 0 : FrameWidth;
            height = pixels is null ? 0 : FrameHeight;
            return pixels;
        }

        private byte[]? CapturePixels()
        {
            CaptureCount++;
            BeforeCapture?.Invoke(CaptureCount);
            if (FailNextCapture)
            {
                FailNextCapture = false;
                return null;
            }

            var pixels = new byte[FrameWidth * FrameHeight * 4];
            for (var y = 0; y < FrameHeight; y++)
            {
                for (var x = 0; x < FrameWidth; x++)
                {
                    var color = SparseText
                        ? SparseFramePixel(ScrollOffset, y, x, FrameHeight)
                        : DocumentPixel(ScrollOffset + y, x, 0);
                    var index = (y * FrameWidth + x) * 4;
                    pixels[index] = color.B;
                    pixels[index + 1] = color.G;
                    pixels[index + 2] = color.R;
                    pixels[index + 3] = 255;
                }
            }

            return pixels;
        }

        public ScreenshotRect? FindWindowAtCursor() => null;

        public bool ActivateWindowAt(int x, int y)
        {
            ActivateCount++;
            return true;
        }
    }

    private sealed class FakeSelector : IScreenshotRegionSelector
    {
        public ScreenshotRect? Selection { get; set; } = new(0, 0, 20, 30);
        public ScreenshotSelectionAction Action { get; set; } = ScreenshotSelectionAction.Long;

        public Task<ScreenshotSelectionResult?> SelectRegionAsync(
            byte[] fullScreenshotPng,
            ScreenshotRect virtualScreen,
            CancellationToken cancellationToken = default)
        {
            ScreenshotSelectionResult? result = Selection is { } rect
                ? new ScreenshotSelectionResult(rect, Action)
                : null;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeWheelSynthesizer : IRightClickSynthesizer
    {
        public List<(int Delta, int X, int Y)> Calls { get; } = [];
        public Action<int, int, int>? OnWheel { get; set; }

        public void SynthesizeRightClick(int x, int y)
        {
        }

        public void SynthesizeClick(GestureTriggerButton button, int x, int y)
        {
        }

        public void SynthesizeWheel(int delta, int x, int y)
        {
            Calls.Add((delta, x, y));
            OnWheel?.Invoke(delta, x, y);
        }
    }

    private sealed class FakeScrollPrompt : IScrollScreenshotPrompt
    {
        public List<(int Frames, int Height)> Calls { get; } = [];
        public Func<int, int, ManualScrollDecision>? Handler { get; set; }

        public Task<ManualScrollDecision> PromptAsync(
            int capturedFrames,
            int currentHeight,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((capturedFrames, currentHeight));
            return Task.FromResult(Handler?.Invoke(capturedFrames, currentHeight) ?? ManualScrollDecision.Finish);
        }
    }

    private sealed class FakeLongScreenshotFeedback : ILongScreenshotFeedback
    {
        public List<LongScreenshotResult> Results { get; } = [];

        public Task NotifyAsync(LongScreenshotResult result)
        {
            Results.Add(result);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClipboardWriter : IClipboardWriter
    {
        public List<string> Images { get; } = [];
        public bool ThrowOnWrite { get; set; }

        public Task SetTextAsync(string text, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SetImagePngBase64Async(string pngBase64, CancellationToken cancellationToken)
        {
            if (ThrowOnWrite)
            {
                throw new InvalidOperationException("clipboard busy");
            }

            Images.Add(pngBase64);
            return Task.CompletedTask;
        }

        public Task SendPasteHotkeyAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
