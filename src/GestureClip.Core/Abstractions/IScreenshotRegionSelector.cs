using GestureClip.Core.Screenshot;

namespace GestureClip.Core.Abstractions;

public interface IScreenshotRegionSelector
{
    /// <summary>
    /// Show the selection overlay over the captured screen and return the selected
    /// rectangle in full-capture bitmap pixels; null cancels.
    /// </summary>
    Task<ScreenshotRect?> SelectRegionAsync(
        byte[] fullScreenshotPng,
        ScreenshotRect virtualScreen,
        CancellationToken cancellationToken = default);
}
