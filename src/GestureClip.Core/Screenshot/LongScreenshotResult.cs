namespace GestureClip.Core.Screenshot;

public enum LongScreenshotEndReason
{
    Completed,
    NoNewContent,
    MaxHeightReached,
    Cancelled,
    Failed
}

public enum ManualScrollDecision
{
    Continue,
    Finish,
    Cancel
}

public sealed record LongScreenshotResult(
    LongScreenshotEndReason Reason,
    byte[]? Png,
    int FrameCount,
    int Width,
    int Height)
{
    public bool Succeeded => Png is { Length: > 0 };
}
