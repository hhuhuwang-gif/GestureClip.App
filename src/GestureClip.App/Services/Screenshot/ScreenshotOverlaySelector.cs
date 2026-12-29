using System.Windows.Threading;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Screenshot;

namespace GestureClip.App.Services.Screenshot;

public sealed class ScreenshotOverlaySelector : IScreenshotRegionSelector
{
    private readonly IScreenCaptureSource _captureSource;

    public ScreenshotOverlaySelector(IScreenCaptureSource captureSource)
    {
        _captureSource = captureSource;
    }

    public async Task<ScreenshotRect?> SelectRegionAsync(
        byte[] fullScreenshotPng,
        ScreenshotRect virtualScreen,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var application = System.Windows.Application.Current
            ?? throw new InvalidOperationException("Screenshot overlay requires a WPF application.");

        var result = await application.Dispatcher.InvokeAsync(() =>
        {
            var window = new ScreenshotOverlayWindow(fullScreenshotPng);
            var accepted = window.ShowDialog() == true && !window.IsCancelled;
            if (!accepted)
            {
                return new OverlayResult(null, false, window.BitmapWidth, window.BitmapHeight);
            }

            return new OverlayResult(
                window.SelectionInBitmapPixels,
                window.IsWindowClick,
                window.BitmapWidth,
                window.BitmapHeight);
        }, DispatcherPriority.Normal).Task;

        cancellationToken.ThrowIfCancellationRequested();
        if (result.Selection is { IsEmpty: false } selection)
        {
            return selection;
        }

        if (!result.IsWindowClick)
        {
            return null;
        }

        var windowRect = _captureSource.FindWindowAtCursor();
        if (windowRect is null || windowRect.Value.IsEmpty)
        {
            return null;
        }

        return ScreenshotGeometry.MapScreenRectToBitmap(
            windowRect.Value,
            virtualScreen,
            result.BitmapWidth,
            result.BitmapHeight);
    }

    private sealed record OverlayResult(
        ScreenshotRect? Selection,
        bool IsWindowClick,
        int BitmapWidth,
        int BitmapHeight);
}
