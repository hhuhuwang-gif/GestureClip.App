using GestureClip.Core.Screenshot;

namespace GestureClip.Core.Abstractions;

public interface IScreenshotRegionSelector
{
    /// <summary>
    /// Show the selection overlay over the captured screen and return the selected
    /// rectangle in full-capture bitmap pixels together with the chosen action;
    /// null cancels.
    /// </summary>
    Task<ScreenshotSelectionResult?> SelectRegionAsync(
        byte[] fullScreenshotPng,
        ScreenshotRect virtualScreen,
        CancellationToken cancellationToken = default);
}
