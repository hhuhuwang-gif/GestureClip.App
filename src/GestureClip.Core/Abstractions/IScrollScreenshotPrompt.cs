namespace GestureClip.Core.Abstractions;

using GestureClip.Core.Screenshot;

public interface IScrollScreenshotPrompt
{
    /// <summary>
    /// Shown when automatic scrolling cannot continue. The user can scroll the
    /// target page manually and choose to continue, finish with what was captured,
    /// or cancel without writing to the clipboard.
    /// </summary>
    Task<ManualScrollDecision> PromptAsync(
        int capturedFrames,
        int currentHeight,
        CancellationToken cancellationToken = default);
}
