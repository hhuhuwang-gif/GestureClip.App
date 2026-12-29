using GestureClip.Core.Screenshot;

namespace GestureClip.Core.Abstractions;

public interface IScreenCaptureSource
{
    ScreenshotRect GetVirtualScreenBounds();

    byte[]? CapturePng(ScreenshotRect bounds);

    ScreenshotRect? FindWindowAtCursor();
}
