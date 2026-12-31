using GestureClip.Core.Screenshot;

namespace GestureClip.App.Services.Screenshot;

public sealed record LongScreenshotToastContent(
    string Badge,
    string Title,
    string Detail,
    bool IsSuccess,
    TimeSpan AutoCloseDelay)
{
    private static readonly TimeSpan SuccessDelay = TimeSpan.FromMilliseconds(2600);
    private static readonly TimeSpan FailureDelay = TimeSpan.FromMilliseconds(4500);

    public static LongScreenshotToastContent? FromResult(LongScreenshotResult result)
    {
        var summary = result.Width > 0 && result.Height > 0
            ? $"{result.Width}×{result.Height}" + (result.FrameCount > 0 ? $" · {result.FrameCount} 帧" : string.Empty)
            : string.Empty;
        var copied = summary.Length > 0
            ? $"已复制到剪贴板 · {summary}"
            : "已复制到剪贴板";

        return result.Reason switch
        {
            LongScreenshotEndReason.Completed => new LongScreenshotToastContent(
                "✓",
                result.FrameCount > 1 ? "长截图已完成" : "截图已完成",
                copied,
                true,
                SuccessDelay),
            LongScreenshotEndReason.NoNewContent => new LongScreenshotToastContent(
                "✓",
                "长截图已完成",
                $"已到页面底部 · {copied}",
                true,
                SuccessDelay),
            LongScreenshotEndReason.MaxHeightReached => new LongScreenshotToastContent(
                "✓",
                "长截图已完成（达到最大高度）",
                copied,
                true,
                SuccessDelay),
            LongScreenshotEndReason.Cancelled => null,
            _ => new LongScreenshotToastContent(
                "!",
                "长截图未完成",
                "未复制到剪贴板，请重试、手动分段截图或使用 Win + Shift + S",
                false,
                FailureDelay)
        };
    }
}
