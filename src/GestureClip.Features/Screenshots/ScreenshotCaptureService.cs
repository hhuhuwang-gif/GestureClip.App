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

    private readonly IScreenCaptureSource _captureSource;
    private readonly IScreenshotRegionSelector _regionSelector;
    private readonly IClipboardWriter _clipboardWriter;
    private readonly IScrollScreenshotPrompt _scrollPrompt;
    private readonly IRightClickSynthesizer _wheelSynthesizer;
    private readonly ILogger<ScreenshotCaptureService> _logger;
    private readonly TimeSpan _scrollSettleDelay;
    private int _busy;

    public ScreenshotCaptureService(
        IScreenCaptureSource captureSource,
        IScreenshotRegionSelector regionSelector,
        IClipboardWriter clipboardWriter,
        IScrollScreenshotPrompt scrollPrompt,
        IRightClickSynthesizer wheelSynthesizer,
        ILogger<ScreenshotCaptureService> logger,
        TimeSpan? scrollSettleDelay = null)
    {
        _captureSource = captureSource;
        _regionSelector = regionSelector;
        _clipboardWriter = clipboardWriter;
        _scrollPrompt = scrollPrompt;
        _wheelSynthesizer = wheelSynthesizer;
        _logger = logger;
        _scrollSettleDelay = scrollSettleDelay ?? TimeSpan.FromMilliseconds(250);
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
            if (selection is null || selection.Value.IsEmpty)
            {
                return false;
            }

            var pixelSize = ScreenshotPngTools.TryGetPixelSize(fullPng);
            var bitmapWidth = pixelSize?.Width ?? virtualScreen.Width;
            var bitmapHeight = pixelSize?.Height ?? virtualScreen.Height;
            var cropRect = ScreenshotGeometry.Clamp(
                selection.Value,
                new ScreenshotRect(0, 0, bitmapWidth, bitmapHeight));
            if (cropRect.IsEmpty)
            {
                _logger.LogWarning("Region screenshot selection was outside the captured image.");
                return false;
            }

            var croppedPng = ScreenshotPngTools.CropToPng(fullPng, cropRect);
            if (croppedPng is null || croppedPng.Length == 0)
            {
                _logger.LogWarning("Region screenshot crop failed. Rect={Rect}", cropRect);
                return false;
            }

            await WriteToClipboardAsync(croppedPng, cancellationToken);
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

            await WriteToClipboardAsync(png, cancellationToken);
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

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            if (selection is null || selection.Value.IsEmpty)
            {
                return LongCancelled();
            }

            var pixelSize = ScreenshotPngTools.TryGetPixelSize(fullPng);
            var bitmapWidth = pixelSize?.Width ?? virtualScreen.Width;
            var bitmapHeight = pixelSize?.Height ?? virtualScreen.Height;
            var selectionBitmap = ScreenshotGeometry.Clamp(
                selection.Value,
                new ScreenshotRect(0, 0, bitmapWidth, bitmapHeight));
            if (selectionBitmap.IsEmpty)
            {
                return LongFailed();
            }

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

                byte[]? nextPng;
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

                    nextPng = _captureSource.CapturePng(targetScreen);
                }
                else
                {
                    _wheelSynthesizer.SynthesizeWheel(WheelScrollDownDelta, centerX, centerY);
                    await Task.Delay(_scrollSettleDelay, cancellationToken);
                    nextPng = _captureSource.CapturePng(targetScreen);
                }

                if (nextPng is null || nextPng.Length == 0)
                {
                    _logger.LogWarning(
                        manualMode
                            ? "Manual long screenshot frame capture failed; keeping captured content and prompting again."
                            : "Long screenshot frame capture failed; switching to manual fallback.");
                    manualMode = true;
                    continue;
                }

                var outcome = stitcher.Append(nextPng);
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
        catch (OperationCanceledException)
        {
            return LongCancelled();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Long screenshot failed.");
            return LongFailed();
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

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

        await WriteToClipboardAsync(png, cancellationToken);
        _logger.LogInformation(
            "Long screenshot copied to clipboard. Reason={Reason} Frames={Frames} Size={Width}x{Height}",
            reason,
            stitcher.FrameCount,
            stitcher.Width,
            stitcher.Height);
        return new LongScreenshotResult(reason, png, stitcher.FrameCount, stitcher.Width, stitcher.Height);
    }

    private static LongScreenshotResult LongFailed() =>
        new(LongScreenshotEndReason.Failed, null, 0, 0, 0);

    private static LongScreenshotResult LongCancelled() =>
        new(LongScreenshotEndReason.Cancelled, null, 0, 0, 0);

    private async Task WriteToClipboardAsync(byte[] pngBytes, CancellationToken cancellationToken)
    {
        await _clipboardWriter.SetImagePngBase64Async(
            Convert.ToBase64String(pngBytes),
            cancellationToken);
        _logger.LogInformation("Screenshot copied to clipboard. Bytes={Bytes}", pngBytes.Length);
    }
}
