namespace GestureClip.Core.Screenshot;

public enum ScreenshotSelectionAction
{
    Finish,
    Long
}

public sealed record ScreenshotSelectionResult(
    ScreenshotRect Region,
    ScreenshotSelectionAction Action);
