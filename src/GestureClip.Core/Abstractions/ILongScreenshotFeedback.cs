using GestureClip.Core.Screenshot;

namespace GestureClip.Core.Abstractions;

public interface ILongScreenshotFeedback
{
    Task NotifyAsync(LongScreenshotResult result);
}
