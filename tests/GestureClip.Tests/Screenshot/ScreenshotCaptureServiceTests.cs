using GestureClip.Core.Abstractions;
using GestureClip.Core.Gestures;
using GestureClip.Core.Screenshot;
using GestureClip.Features.Screenshots;
using GestureClip.Infrastructure.Screenshots;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Screenshot;

public sealed class ScreenshotCaptureServiceTests
{
    [Fact]
    public async Task CaptureRegion_crops_selection_and_writes_png_to_clipboard()
    {
        var png = CreatePng(4, 4);
        var source = new FakeCaptureSource { VirtualBounds = new ScreenshotRect(-10, 0, 4, 4), FullPng = png };
        var selector = new FakeSelector { Selection = new ScreenshotRect(1, 1, 2, 2) };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, selector, writer);

        var ok = await service.CaptureRegionAsync();

        Assert.True(ok);
        Assert.Equal(png, selector.LastFullPng);
        Assert.Equal(source.VirtualBounds, selector.LastVirtualScreen);
        var written = Assert.Single(writer.Images);
        var bytes = Convert.FromBase64String(written);
        Assert.Equal((2, 2), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureRegion_cancel_does_not_write_to_clipboard()
    {
        var source = new FakeCaptureSource { VirtualBounds = new ScreenshotRect(0, 0, 4, 4), FullPng = CreatePng(4, 4) };
        var selector = new FakeSelector { Selection = null };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, selector, writer);

        var ok = await service.CaptureRegionAsync();

        Assert.False(ok);
        Assert.Empty(writer.Images);
    }

    [Fact]
    public async Task CaptureRegion_returns_false_when_screen_capture_fails()
    {
        var source = new FakeCaptureSource { VirtualBounds = new ScreenshotRect(0, 0, 4, 4), FullPng = null };
        var selector = new FakeSelector();
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, selector, writer);

        var ok = await service.CaptureRegionAsync();

        Assert.False(ok);
        Assert.Equal(0, selector.CallCount);
        Assert.Empty(writer.Images);
    }

    [Fact]
    public async Task CaptureWindow_captures_window_bounds_and_writes_to_clipboard()
    {
        var windowRect = new ScreenshotRect(20, 30, 50, 60);
        var png = CreatePng(4, 4);
        var source = new FakeCaptureSource { WindowAtCursor = windowRect, FullPng = png };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, new FakeSelector(), writer);

        var ok = await service.CaptureWindowAtCursorAsync();

        Assert.True(ok);
        Assert.Equal([windowRect], source.CapturedBounds);
        Assert.Single(writer.Images);
    }

    [Fact]
    public async Task CaptureWindow_returns_false_when_no_window_under_cursor()
    {
        var source = new FakeCaptureSource { WindowAtCursor = null };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, new FakeSelector(), writer);

        var ok = await service.CaptureWindowAtCursorAsync();

        Assert.False(ok);
        Assert.Empty(source.CapturedBounds);
        Assert.Empty(writer.Images);
    }

    [Fact]
    public async Task CaptureRegion_when_toolbar_chooses_long_enters_long_flow_from_selection()
    {
        var png = CreatePng(4, 4);
        var source = new FakeCaptureSource { VirtualBounds = new ScreenshotRect(0, 0, 4, 4), FullPng = png };
        var selector = new FakeSelector
        {
            Selection = new ScreenshotRect(1, 1, 2, 2),
            Action = ScreenshotSelectionAction.Long
        };
        var writer = new FakeClipboardWriter();
        var wheel = new FakeWheelSynthesizer();
        var prompt = new FakeScrollPrompt { Decision = ManualScrollDecision.Finish };
        var service = new ScreenshotCaptureService(
            source,
            selector,
            writer,
            prompt,
            wheel,
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.Zero);

        var ok = await service.CaptureRegionAsync();

        Assert.True(ok);
        Assert.Single(wheel.Calls);
        Assert.Single(prompt.Calls);
        var written = Assert.Single(writer.Images);
        var bytes = Convert.FromBase64String(written);
        Assert.Equal((2, 2), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task Clipboard_failure_returns_false_and_releases_busy_guard()
    {
        var source = new FakeCaptureSource { VirtualBounds = new ScreenshotRect(0, 0, 4, 4), FullPng = CreatePng(4, 4) };
        var selector = new FakeSelector { Selection = new ScreenshotRect(0, 0, 2, 2) };
        var writer = new FakeClipboardWriter { ThrowOnWrite = true };
        var service = CreateService(source, selector, writer);

        Assert.False(await service.CaptureRegionAsync());

        writer.ThrowOnWrite = false;
        Assert.True(await service.CaptureRegionAsync());
        Assert.Single(writer.Images);
    }

    [Fact]
    public async Task CaptureRegion_rescales_output_to_display_size_on_scaled_displays()
    {
        var png = CreatePng(10, 8);
        var source = new FakeCaptureSource
        {
            VirtualBounds = new ScreenshotRect(0, 0, 10, 8),
            FullPng = png,
            ScaleFactor = 1.25
        };
        var selector = new FakeSelector { Selection = new ScreenshotRect(0, 0, 10, 8) };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, selector, writer);

        Assert.True(await service.CaptureRegionAsync());

        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((8, 6), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureWindow_rescales_output_to_display_size_on_scaled_displays()
    {
        var png = CreatePng(10, 8);
        var source = new FakeCaptureSource
        {
            WindowAtCursor = new ScreenshotRect(0, 0, 10, 8),
            FullPng = png,
            ScaleFactor = 1.5
        };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, new FakeSelector(), writer);

        Assert.True(await service.CaptureWindowAtCursorAsync());

        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((7, 5), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_rescales_stitched_output_and_reports_logical_size()
    {
        var png = CreatePng(10, 8);
        var source = new FakeCaptureSource
        {
            VirtualBounds = new ScreenshotRect(0, 0, 10, 8),
            FullPng = png,
            ScaleFactor = 1.25
        };
        var selector = new FakeSelector
        {
            Selection = new ScreenshotRect(1, 1, 8, 6),
            Action = ScreenshotSelectionAction.Long
        };
        var writer = new FakeClipboardWriter();
        var service = new ScreenshotCaptureService(
            source,
            selector,
            writer,
            new FakeScrollPrompt { Decision = ManualScrollDecision.Finish },
            new FakeWheelSynthesizer(),
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.Zero);

        var result = await service.CaptureLongAsync();

        Assert.True(result.Succeeded);
        Assert.Equal((6, 5), ScreenshotPngTools.TryGetPixelSize(result.Png!));
        Assert.Equal(6, result.Width);
        Assert.Equal(5, result.Height);
        var bytes = Convert.FromBase64String(Assert.Single(writer.Images));
        Assert.Equal((6, 5), ScreenshotPngTools.TryGetPixelSize(bytes));
    }

    [Fact]
    public async Task CaptureLong_single_finish_reports_logical_size_on_scaled_displays()
    {
        var png = CreatePng(10, 8);
        var source = new FakeCaptureSource
        {
            VirtualBounds = new ScreenshotRect(0, 0, 10, 8),
            FullPng = png,
            ScaleFactor = 1.25
        };
        var selector = new FakeSelector
        {
            Selection = new ScreenshotRect(0, 0, 10, 8),
            Action = ScreenshotSelectionAction.Finish
        };
        var writer = new FakeClipboardWriter();
        var service = CreateService(source, selector, writer);

        var result = await service.CaptureLongAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(8, result.Width);
        Assert.Equal(6, result.Height);
        Assert.Equal((8, 6), ScreenshotPngTools.TryGetPixelSize(result.Png!));
    }

    private static ScreenshotCaptureService CreateService(
        FakeCaptureSource source,
        FakeSelector selector,
        FakeClipboardWriter writer) =>
        new(
            source,
            selector,
            writer,
            new FakeScrollPrompt(),
            new FakeWheelSynthesizer(),
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.Zero);

    private sealed class FakeScrollPrompt : IScrollScreenshotPrompt
    {
        public ManualScrollDecision Decision { get; set; } = ManualScrollDecision.Finish;
        public List<(int Frames, int Height)> Calls { get; } = [];

        public Task<ManualScrollDecision> PromptAsync(
            int capturedFrames,
            int currentHeight,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((capturedFrames, currentHeight));
            return Task.FromResult(Decision);
        }
    }

    private sealed class FakeWheelSynthesizer : IRightClickSynthesizer
    {
        public List<(int Delta, int X, int Y)> Calls { get; } = [];

        public void SynthesizeRightClick(int x, int y)
        {
        }

        public void SynthesizeClick(GestureTriggerButton button, int x, int y)
        {
        }

        public void SynthesizeWheel(int delta, int x, int y)
        {
            Calls.Add((delta, x, y));
        }
    }

    [Fact]
    public async Task CaptureRegion_long_flow_notifies_completion_feedback()
    {
        var png = CreatePng(4, 4);
        var source = new FakeCaptureSource { VirtualBounds = new ScreenshotRect(0, 0, 4, 4), FullPng = png };
        var selector = new FakeSelector
        {
            Selection = new ScreenshotRect(1, 1, 2, 2),
            Action = ScreenshotSelectionAction.Long
        };
        var writer = new FakeClipboardWriter();
        var feedback = new FakeFeedback();
        var service = new ScreenshotCaptureService(
            source,
            selector,
            writer,
            new FakeScrollPrompt { Decision = ManualScrollDecision.Finish },
            new FakeWheelSynthesizer(),
            NullLogger<ScreenshotCaptureService>.Instance,
            TimeSpan.Zero,
            feedback);

        Assert.True(await service.CaptureRegionAsync());

        var notified = Assert.Single(feedback.Results);
        Assert.True(notified.Succeeded);
        Assert.Equal((2, 2), (notified.Width, notified.Height));
    }

    private sealed class FakeFeedback : ILongScreenshotFeedback
    {
        public List<LongScreenshotResult> Results { get; } = [];

        public Task NotifyAsync(LongScreenshotResult result)
        {
            Results.Add(result);
            return Task.CompletedTask;
        }
    }

    private static byte[] CreatePng(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 200;
            pixels[i + 3] = 255;
        }

        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(
            width,
            height,
            96,
            96,
            System.Windows.Media.PixelFormats.Bgra32,
            null,
            pixels,
            width * 4);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private sealed class FakeCaptureSource : IScreenCaptureSource
    {
        public ScreenshotRect VirtualBounds { get; set; }
        public ScreenshotRect? WindowAtCursor { get; set; }
        public byte[]? FullPng { get; set; }
        public double ScaleFactor { get; set; } = 1.0;
        public List<ScreenshotRect> CapturedBounds { get; } = [];

        public ScreenshotRect GetVirtualScreenBounds() => VirtualBounds;

        public double GetCaptureScaleFactor() => ScaleFactor;

        public byte[]? CapturePng(ScreenshotRect bounds)
        {
            CapturedBounds.Add(bounds);
            return FullPng;
        }

        public ScreenshotRect? FindWindowAtCursor() => WindowAtCursor;
    }

    private sealed class FakeSelector : IScreenshotRegionSelector
    {
        public ScreenshotRect? Selection { get; set; }
        public ScreenshotSelectionAction Action { get; set; } = ScreenshotSelectionAction.Finish;
        public byte[]? LastFullPng { get; private set; }
        public ScreenshotRect LastVirtualScreen { get; private set; }
        public int CallCount { get; private set; }

        public Task<ScreenshotSelectionResult?> SelectRegionAsync(
            byte[] fullScreenshotPng,
            ScreenshotRect virtualScreen,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastFullPng = fullScreenshotPng;
            LastVirtualScreen = virtualScreen;
            ScreenshotSelectionResult? result = Selection is { } rect
                ? new ScreenshotSelectionResult(rect, Action)
                : null;
            return Task.FromResult(result);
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
