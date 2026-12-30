using GestureClip.Core.Screenshot;

namespace GestureClip.Core.Abstractions;

public interface IScreenCaptureSource
{
    ScreenshotRect GetVirtualScreenBounds();

    byte[]? CapturePng(ScreenshotRect bounds);

    /// <summary>
    /// Captures raw BGRA32 pixels (top-down rows of width * height * 4 bytes) for
    /// latency-sensitive paths such as long-screenshot settle polling and stitching.
    /// Returns null when the source only supports PNG capture.
    /// </summary>
    byte[]? CaptureBgra(ScreenshotRect bounds, out int width, out int height)
    {
        width = 0;
        height = 0;
        return null;
    }

    ScreenshotRect? FindWindowAtCursor();

    /// <summary>
    /// Bring the top-level window under the given screen pixel to the foreground so
    /// synthesized wheel input reaches it. Returns false when unavailable.
    /// </summary>
    bool ActivateWindowAt(int x, int y) => false;
}
