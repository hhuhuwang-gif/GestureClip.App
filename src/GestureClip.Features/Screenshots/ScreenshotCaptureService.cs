using GestureClip.Core.Abstractions;
using GestureClip.Core.Screenshot;
using GestureClip.Infrastructure.Screenshots;
using Microsoft.Extensions.Logging;

namespace GestureClip.Features.Screenshots;

public sealed class ScreenshotCaptureService : IScreenshotService
{
    private const int LongScreenshotMaxFrames = 30;
    private const int LongScreenshotMaxHeight = LongScreenshotStitcher.DefaultMaxHeight;
    private const int WheelScrollDownDelta = -120;
    private const int AutoScrollDuplicateRetries = 3;
    private const double ScrollFractionOfViewport = 0.35;
    private const int MaxWheelNotchesPerFrame = 8;
    private const int MaxSettlePolls = 5;
    private static readonly TimeSpan SettlePollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ManualCaptureSettleDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan ActivationSettleDelay = TimeSpan.FromMilliseconds(80);

    private readonly IScreenCaptureSource _captureSource;
    private readonly IScreenshotRegionSelector _regionSelector;
    private readonly IClipboardWriter _clipboardWriter;
    private readonly IScrollScreenshotPrompt _scrollPrompt;
    private readonly IRightClickSynthesizer _wheelSynthesizer;
    private readonly ILogger<ScreenshotCaptureService> _logger;
    private readonly ILongScreenshotFeedback? _feedback;
    private readonly TimeSpan _scrollSettleDelay;
    private int _busy;

    public ScreenshotCaptureService(
        IScreenCaptureSource captureSource,
        IScreenshotRegionSelector regionSelector,
        IClipboardWriter clipboardWriter,
        IScrollScreenshotPrompt scrollPrompt,
        IRightClickSynthesizer wheelSynthesizer,
        ILogger<ScreenshotCaptureService> logger,
        TimeSpan? scrollSettleDelay = null,
        ILongScreenshotFeedback? feedback = null)
    {
        _captureSource = captureSource;
        _regionSelector = regionSelector;
        _clipboardWriter = clipboardWriter;
        _scrollPrompt = scrollPrompt;
        _wheelSynthesizer = wheelSynthesizer;
        _logger = logger;
        _feedback = feedback;
        _scrollSettleDelay = scrollSettleDelay ?? TimeSpan.FromMilliseconds(300);
    }

    public async Task<bool> CaptureRegionAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            _logger.LogDebug("Screenshot capture ignored because another capture is in progress.");
            return false;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var virtualScreen = _captureSource.GetVirtualScreenBounds();
            if (virtualScreen.IsEmpty)
            {
                _logger.LogWarning("Region screenshot failed because the virtual screen bounds are empty.");
                return false;
            }

            var fullPng = _captureSource.CapturePng(virtualScreen);
            if (fullPng is null || fullPng.Length == 0)
            {
                return false;
            }

            var selection = await _regionSelector.SelectRegionAsync(
                fullPng,
                virtualScreen,
                cancellationToken);
            if (selection is null || selection.Region.IsEmpty)
            {
                return false;
            }

            if (!TryResolveSelectionBitmap(
                    fullPng,
                    virtualScreen,
                    selection.Region,
                    out var cropRect,
                    out var bitmapWidth,
                    out var bitmapHeight))
            {
                _logger.LogWarning("Region screenshot selection was outside the captured image.");
                return false;
            }

            if (selection.Action == ScreenshotSelectionAction.Long)
            {
                var longResult = await CaptureLongFromSelectionAsync(
                    fullPng,
                    virtualScreen,
                    cropRect,
                    bitmapWidth,
                    bitmapHeight,
                    cancellationToken);
                await NotifyLongScreenshotAsync(longResult);
                return longResult.Succeeded;
            }

            var croppedPng = ScreenshotPngTools.CropToPng(fullPng, cropRect);
            if (croppedPng is null || croppedPng.Length == 0)
            {
                _logger.LogWarning("Region screenshot crop failed. Rect={Rect}", cropRect);
                return false;
            }

            await WriteToClipboardAsync(PrepareOutputPng(croppedPng), cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Region screenshot failed.");
            return false;
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public async Task<bool> CaptureWindowAtCursorAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            _logger.LogDebug("Screenshot capture ignored because another capture is in progress.");
            return false;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var windowRect = _captureSource.FindWindowAtCursor();
            if (windowRect is null || windowRect.Value.IsEmpty)
            {
                _logger.LogDebug("Window screenshot ignored because no capturable window is under the cursor.");
                return false;
            }

            var png = _captureSource.CapturePng(windowRect.Value);
            if (png is null || png.Length == 0)
            {
                return false;
            }

            await WriteToClipboardAsync(PrepareOutputPng(png), cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Window screenshot failed.");
            return false;
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public async Task<LongScreenshotResult> CaptureLongAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            _logger.LogDebug("Long screenshot ignored because another capture is in progress.");
            return LongFailed();
        }

        LongScreenshotResult result;
        try
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                result = await CaptureLongFromStartAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                result = LongCancelled();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Long screenshot failed.");
                result = LongFailed();
            }
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }

        await NotifyLongScreenshotAsync(result);
        return result;
    }

    private async Task<LongScreenshotResult> CaptureLongFromStartAsync(CancellationToken cancellationToken)
    {
        var virtualScreen = _captureSource.GetVirtualScreenBounds();
        if (virtualScreen.IsEmpty)
        {
            _logger.LogWarning("Long screenshot failed because the virtual screen bounds are empty.");
            return LongFailed();
        }

        var fullPng = _captureSource.CapturePng(virtualScreen);
        if (fullPng is null || fullPng.Length == 0)
        {
            return LongFailed();
        }

        var selection = await _regionSelector.SelectRegionAsync(fullPng, virtualScreen, cancellationToken);
        if (selection is null || selection.Region.IsEmpty)
        {
            return LongCancelled();
        }

        if (!TryResolveSelectionBitmap(
                fullPng,
                virtualScreen,
                selection.Region,
                out var selectionBitmap,
                out var bitmapWidth,
                out var bitmapHeight))
        {
            return LongFailed();
        }

        if (selection.Action == ScreenshotSelectionAction.Finish)
        {
            return await CaptureSingleFromSelectionAsync(
                fullPng,
                selectionBitmap,
                cancellationToken);
        }

        return await CaptureLongFromSelectionAsync(
            fullPng,
            virtualScreen,
            selectionBitmap,
            bitmapWidth,
            bitmapHeight,
            cancellationToken);
    }

    private static bool TryResolveSelectionBitmap(
        byte[] fullPng,
        ScreenshotRect virtualScreen,
        ScreenshotRect selection,
        out ScreenshotRect bitmapRect,
        out int bitmapWidth,
        out int bitmapHeight)
    {
        var pixelSize = ScreenshotPngTools.TryGetPixelSize(fullPng);
        bitmapWidth = pixelSize?.Width ?? virtualScreen.Width;
        bitmapHeight = pixelSize?.Height ?? virtualScreen.Height;
        bitmapRect = ScreenshotGeometry.Clamp(
            selection,
            new ScreenshotRect(0, 0, bitmapWidth, bitmapHeight));
        return !bitmapRect.IsEmpty;
    }

    private async Task<LongScreenshotResult> CaptureSingleFromSelectionAsync(
        byte[] fullPng,
        ScreenshotRect selectionBitmap,
        CancellationToken cancellationToken)
    {
        var png = ScreenshotPngTools.CropToPng(fullPng, selectionBitmap);
        if (png is null || png.Length == 0)
        {
            return LongFailed();
        }

        var outputPng = PrepareOutputPng(png);
        await WriteToClipboardAsync(outputPng, cancellationToken);
        var outputSize = ScreenshotPngTools.TryGetPixelSize(outputPng);
        return new LongScreenshotResult(
            LongScreenshotEndReason.Completed,
            outputPng,
            1,
            outputSize?.Width ?? selectionBitmap.Width,
            outputSize?.Height ?? selectionBitmap.Height);
    }

    private async Task<LongScreenshotResult> CaptureLongFromSelectionAsync(
        byte[] fullPng,
        ScreenshotRect virtualScreen,
        ScreenshotRect selectionBitmap,
        int bitmapWidth,
        int bitmapHeight,
        CancellationToken cancellationToken)
    {
        var targetScreen = ScreenshotGeometry.MapBitmapRectToScreenRect(
            selectionBitmap,
            virtualScreen,
            bitmapWidth,
            bitmapHeight);
        if (targetScreen.IsEmpty)
        {
            _logger.LogWarning("Long screenshot selection could not be mapped to screen coordinates.");
            return LongFailed();
        }

        var firstPng = ScreenshotPngTools.CropToPng(fullPng, selectionBitmap);
        if (firstPng is null || firstPng.Length == 0)
        {
            return LongFailed();
        }

        var stitcher = LongScreenshotStitcher.TryCreate(firstPng, LongScreenshotMaxHeight);
        if (stitcher is null)
        {
            return LongFailed();
        }

        var centerX = targetScreen.X + targetScreen.Width / 2;
        var centerY = targetScreen.Y + targetScreen.Height / 2;
        var manualMode = false;
        var activatedTarget = false;
        var scrollNotches = Math.Clamp(
            (int)Math.Round(targetScreen.Height * ScrollFractionOfViewport / 100.0, MidpointRounding.AwayFromZero),
            1,
            MaxWheelNotchesPerFrame);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (stitcher.ReachedMaxHeight)
            {
                return await FinishLongAsync(stitcher, LongScreenshotEndReason.MaxHeightReached, cancellationToken);
            }

            if (stitcher.FrameCount >= LongScreenshotMaxFrames)
            {
                return await FinishLongAsync(stitcher, LongScreenshotEndReason.Completed, cancellationToken);
            }

            CapturedFrame? nextFrame;
            if (manualMode)
            {
                var decision = await _scrollPrompt.PromptAsync(
                    stitcher.FrameCount,
                    stitcher.Height,
                    cancellationToken);
                if (decision == ManualScrollDecision.Cancel)
                {
                    return LongCancelled();
                }

                if (decision == ManualScrollDecision.Finish)
                {
                    return await FinishLongAsync(stitcher, LongScreenshotEndReason.Completed, cancellationToken);
                }

                var manualDelay = _scrollSettleDelay > TimeSpan.Zero
                    ? ManualCaptureSettleDelay
                    : TimeSpan.Zero;
                nextFrame = await CaptureSettledAsync(targetScreen, manualDelay, cancellationToken);
            }
            else
            {
                if (!activatedTarget)
                {
                    activatedTarget = true;
                    var activated = _captureSource.ActivateWindowAt(centerX, centerY);
                    _logger.LogDebug(
                        "Long screenshot auto scroll target activation. Activated={Activated} X={X} Y={Y}",
                        activated,
                        centerX,
                        centerY);
                    if (!activated)
                    {
                        _logger.LogInformation(
                            "Long screenshot could not activate the window under the selection; automatic scrolling may not move.");
                    }

                    var focusDelay = _scrollSettleDelay > TimeSpan.Zero
                        ? ActivationSettleDelay
                        : TimeSpan.Zero;
                    if (focusDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(focusDelay, cancellationToken);
                    }
                }

                _wheelSynthesizer.SynthesizeWheel(WheelScrollDownDelta * scrollNotches, centerX, centerY);
                nextFrame = await CaptureSettledAsync(targetScreen, _scrollSettleDelay, cancellationToken);
            }

            if (nextFrame is null || nextFrame.Value.Data.Length == 0)
            {
                _logger.LogWarning(
                    manualMode
                        ? "Manual long screenshot frame capture failed; keeping captured content and prompting again."
                        : "Long screenshot frame capture failed; switching to manual fallback.");
                manualMode = true;
                continue;
            }

            var outcome = AppendFrame(stitcher, nextFrame.Value);
            _logger.LogDebug(
                "Long screenshot frame attempt. Manual={Manual} Frame={Frame} Height={Height} Outcome={Outcome}",
                manualMode,
                stitcher.FrameCount,
                stitcher.Height,
                outcome);
            if (outcome == LongScreenshotAppendOutcome.Duplicate && !manualMode)
            {
                // Smooth scrolling or slow pages may not finish moving within the first
                // settle delay; wait a bit longer before concluding the page stopped.
                for (var attempt = 0; attempt < AutoScrollDuplicateRetries; attempt++)
                {
                    await Task.Delay(_scrollSettleDelay, cancellationToken);
                    var retryFrame = CaptureFrame(targetScreen);
                    if (retryFrame is null || retryFrame.Value.Data.Length == 0)
                    {
                        continue;
                    }

                    outcome = AppendFrame(stitcher, retryFrame.Value);
                    if (outcome != LongScreenshotAppendOutcome.Duplicate)
                    {
                        break;
                    }
                }
            }

            switch (outcome)
            {
                case LongScreenshotAppendOutcome.Appended:
                    continue;

                case LongScreenshotAppendOutcome.MaxHeightReached:
                    return await FinishLongAsync(stitcher, LongScreenshotEndReason.MaxHeightReached, cancellationToken);

                case LongScreenshotAppendOutcome.NoOverlap:
                case LongScreenshotAppendOutcome.InvalidFrame:
                    _logger.LogInformation("Long screenshot could not match the next frame; switching to manual fallback.");
                    manualMode = true;
                    continue;

                case LongScreenshotAppendOutcome.Duplicate:
                    if (!manualMode && stitcher.FrameCount == 1)
                    {
                        _logger.LogInformation("Automatic scroll produced no movement; switching to manual fallback.");
                        manualMode = true;
                        continue;
                    }

                    return await FinishLongAsync(stitcher, LongScreenshotEndReason.NoNewContent, cancellationToken);
            }
        }
    }

    private async Task<CapturedFrame?> CaptureSettledAsync(
        ScreenshotRect bounds,
        TimeSpan initialDelay,
        CancellationToken cancellationToken)
    {
        if (initialDelay > TimeSpan.Zero)
        {
            await Task.Delay(initialDelay, cancellationToken);
        }

        var previous = CaptureFrame(bounds);
        if (previous is null || previous.Value.Data.Length == 0 || initialDelay <= TimeSpan.Zero)
        {
            return previous;
        }

        // Smooth scrolling and window animations finish asynchronously; poll until two
        // consecutive captures are identical (or give up after a bounded wait). Raw
        // BGRA captures skip Png encode/decode on every poll.
        var pollInterval = initialDelay < SettlePollInterval ? initialDelay : SettlePollInterval;
        for (var poll = 0; poll < MaxSettlePolls; poll++)
        {
            await Task.Delay(pollInterval, cancellationToken);
            var current = CaptureFrame(bounds);
            if (current is null || current.Value.Data.Length == 0)
            {
                continue;
            }

            if (current.Value.IsRaw == previous.Value.IsRaw &&
                current.Value.Data.AsSpan().SequenceEqual(previous.Value.Data))
            {
                return current;
            }

            previous = current;
        }

        return previous;
    }

    private CapturedFrame? CaptureFrame(ScreenshotRect bounds)
    {
        var raw = _captureSource.CaptureBgra(bounds, out var width, out var height);
        if (raw is not null && raw.Length == width * height * 4 && width > 0 && height > 0)
        {
            return new CapturedFrame(raw, width, height, IsRaw: true);
        }

        var png = _captureSource.CapturePng(bounds);
        return png is null || png.Length == 0
            ? null
            : new CapturedFrame(png, 0, 0, IsRaw: false);
    }

    private static LongScreenshotAppendOutcome AppendFrame(
        LongScreenshotStitcher stitcher,
        CapturedFrame frame) =>
        frame.IsRaw
            ? stitcher.AppendBgra(frame.Data, frame.Width, frame.Height)
            : stitcher.Append(frame.Data);

    private readonly record struct CapturedFrame(byte[] Data, int Width, int Height, bool IsRaw);

    private async Task<LongScreenshotResult> FinishLongAsync(
        LongScreenshotStitcher stitcher,
        LongScreenshotEndReason reason,
        CancellationToken cancellationToken)
    {
        var png = stitcher.ToPng();
        if (png is null || png.Length == 0)
        {
            return LongFailed();
        }

        var outputPng = PrepareOutputPng(png);
        await WriteToClipboardAsync(outputPng, cancellationToken);
        var outputSize = ScreenshotPngTools.TryGetPixelSize(outputPng);
        var outputWidth = outputSize?.Width ?? stitcher.Width;
        var outputHeight = outputSize?.Height ?? stitcher.Height;
        _logger.LogInformation(
            "Long screenshot copied to clipboard. Reason={Reason} Frames={Frames} Size={Width}x{Height}",
            reason,
            stitcher.FrameCount,
            outputWidth,
            outputHeight);
        return new LongScreenshotResult(reason, outputPng, stitcher.FrameCount, outputWidth, outputHeight);
    }

    private static LongScreenshotResult LongFailed() =>
        new(LongScreenshotEndReason.Failed, null, 0, 0, 0);

    private static LongScreenshotResult LongCancelled() =>
        new(LongScreenshotEndReason.Cancelled, null, 0, 0, 0);

    /// <summary>
    /// Captures are physical pixels; on a scaled display (e.g. 125% / 150%) they would render
    /// larger than the screen in browsers and chats unless rescaled to logical (96-DPI) pixels.
    /// </summary>
    private byte[] PrepareOutputPng(byte[] pngBytes) =>
        ScreenshotPngTools.RescaleToDisplaySize(pngBytes, _captureSource.GetCaptureScaleFactor()) ?? pngBytes;

    private async Task NotifyLongScreenshotAsync(LongScreenshotResult result)
    {
        if (_feedback is null || result.Reason == LongScreenshotEndReason.Cancelled)
        {
            return;
        }

        try
        {
            await _feedback.NotifyAsync(result);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Long screenshot completion feedback failed.");
        }
    }

    private async Task WriteToClipboardAsync(byte[] pngBytes, CancellationToken cancellationToken)
    {
        await _clipboardWriter.SetImagePngBase64Async(
            Convert.ToBase64String(pngBytes),
            cancellationToken);
        _logger.LogInformation("Screenshot copied to clipboard. Bytes={Bytes}", pngBytes.Length);
    }
}
