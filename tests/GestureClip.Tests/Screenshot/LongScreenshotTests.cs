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

    private static ScreenshotCaptureService CreateService(
        FakeDocumentCaptureSource source,
        FakeSelector selector,
        FakeClipboardWriter writer,
        FakeWheelSynthesizer wheel,
        FakeScrollPrompt prompt) =>
        new(
            source,
            selector,
            writer,
            prompt,
            wheel,
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.Zero);

    private static (byte B, byte G, byte R) DocumentPixel(int documentRow, int x, int seed) =>
        ((byte)((documentRow * 13 + x * 5 + seed) % 256),
         (byte)((documentRow * 7 + x * 3 + seed) % 256),
         (byte)((documentRow * 3 + x * 11 + seed) % 256));

    private sealed class FakeDocumentCaptureSource : IScreenCaptureSource
    {
        private int _scrollOffset;

        public ScreenshotRect VirtualBounds { get; set; } = new(0, 0, 20, 30);
        public int FrameWidth { get; set; } = 20;
        public int FrameHeight { get; set; } = 30;
        public int DocumentHeight { get; set; } = 60;
        public int CaptureCount { get; private set; }
        public bool FailNextCapture { get; set; }

        public int ScrollOffset
        {
            get => _scrollOffset;
            set => _scrollOffset = Math.Clamp(value, 0, Math.Max(0, DocumentHeight - FrameHeight));
        }

        public ScreenshotRect GetVirtualScreenBounds() => VirtualBounds;

        public byte[]? CapturePng(ScreenshotRect bounds)
        {
            CaptureCount++;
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
                    var color = DocumentPixel(ScrollOffset + y, x, 0);
                    var index = (y * FrameWidth + x) * 4;
                    pixels[index] = color.B;
                    pixels[index + 1] = color.G;
                    pixels[index + 2] = color.R;
                    pixels[index + 3] = 255;
                }
            }

            return LongScreenshotStitcherTests.EncodePng(pixels, FrameWidth, FrameHeight);
        }

        public ScreenshotRect? FindWindowAtCursor() => null;
    }

    private sealed class FakeSelector : IScreenshotRegionSelector
    {
        public ScreenshotRect? Selection { get; set; } = new(0, 0, 20, 30);

        public Task<ScreenshotRect?> SelectRegionAsync(
            byte[] fullScreenshotPng,
            ScreenshotRect virtualScreen,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Selection);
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
