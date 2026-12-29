namespace GestureClip.Core.Abstractions;

using GestureClip.Core.Screenshot;

public interface IScreenshotService
{
    Task<bool> CaptureRegionAsync(CancellationToken cancellationToken = default);

    Task<bool> CaptureWindowAtCursorAsync(CancellationToken cancellationToken = default);

    Task<LongScreenshotResult> CaptureLongAsync(CancellationToken cancellationToken = default);
}
