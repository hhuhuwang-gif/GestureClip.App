using System.Windows.Threading;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Screenshot;

namespace GestureClip.App.Services.Screenshot;

public sealed class ScrollScreenshotPrompt : IScrollScreenshotPrompt
{
    public async Task<ManualScrollDecision> PromptAsync(
        int capturedFrames,
        int currentHeight,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var application = System.Windows.Application.Current;
        if (application is null)
        {
            return ManualScrollDecision.Cancel;
        }

        return await application.Dispatcher.InvokeAsync(() =>
        {
            var window = new ScrollScreenshotPromptWindow(capturedFrames, currentHeight);
            window.ShowDialog();
            return window.Decision;
        }, DispatcherPriority.Normal).Task;
    }
}
