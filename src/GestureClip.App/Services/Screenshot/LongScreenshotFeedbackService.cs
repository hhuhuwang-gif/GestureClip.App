using System.Windows.Threading;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Screenshot;

namespace GestureClip.App.Services.Screenshot;

public sealed class LongScreenshotFeedbackService : ILongScreenshotFeedback
{
    private LongScreenshotToastWindow? _current;

    public async Task NotifyAsync(LongScreenshotResult result)
    {
        var content = LongScreenshotToastContent.FromResult(result);
        if (content is null)
        {
            return;
        }

        var application = System.Windows.Application.Current;
        if (application is null)
        {
            return;
        }

        await application.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                _current?.Close();
                var window = new LongScreenshotToastWindow(content);
                window.Closed += (_, _) =>
                {
                    if (ReferenceEquals(_current, window))
                    {
                        _current = null;
                    }
                };
                _current = window;
                window.Show();
            }
            catch
            {
                // Completion feedback must never break the screenshot flow.
            }
        }, DispatcherPriority.Normal).Task;
    }
}
