using GestureClip.App.Services.Screenshot;
using GestureClip.Core.Screenshot;
using Xunit;

namespace GestureClip.Tests.App;

public sealed class LongScreenshotToastContentTests
{
    [Fact]
    public void Completed_result_shows_size_frames_and_auto_closes()
    {
        var content = LongScreenshotToastContent.FromResult(new LongScreenshotResult(
            LongScreenshotEndReason.Completed,
            [1],
            4,
            1080,
            5400));

        Assert.NotNull(content);
        Assert.True(content!.IsSuccess);
        Assert.Equal("长截图已完成", content.Title);
        Assert.Contains("已复制到剪贴板", content.Detail);
        Assert.Contains("1080×5400", content.Detail);
        Assert.Contains("4 帧", content.Detail);
        Assert.True(content.AutoCloseDelay > TimeSpan.Zero);
    }

    [Fact]
    public void Bottom_and_max_height_reasons_are_explained()
    {
        var bottom = LongScreenshotToastContent.FromResult(new LongScreenshotResult(
            LongScreenshotEndReason.NoNewContent,
            [1],
            3,
            800,
            1200))!;
        var max = LongScreenshotToastContent.FromResult(new LongScreenshotResult(
            LongScreenshotEndReason.MaxHeightReached,
            [1],
            30,
            800,
            16000))!;

        Assert.Contains("已到页面底部", bottom.Detail);
        Assert.Contains("达到最大高度", max.Title);
        Assert.Contains("16000", max.Detail);
    }

    [Fact]
    public void Failed_result_explains_next_steps_and_cancel_is_silent()
    {
        var failed = LongScreenshotToastContent.FromResult(new LongScreenshotResult(
            LongScreenshotEndReason.Failed,
            null,
            0,
            0,
            0));

        Assert.NotNull(failed);
        Assert.False(failed!.IsSuccess);
        Assert.Contains("未完成", failed.Title);
        Assert.Contains("Win + Shift + S", failed.Detail);
        Assert.Null(LongScreenshotToastContent.FromResult(new LongScreenshotResult(
            LongScreenshotEndReason.Cancelled,
            null,
            0,
            0,
            0)));
    }
}
