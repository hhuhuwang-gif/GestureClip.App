using GestureClip.App.ViewModels;
using Xunit;

namespace GestureClip.Tests.App;

public sealed partial class ClipboardOverlayViewModelTests
{
    [Fact]
    public async Task PrepareTextDiffAsync_returns_line_diff_for_exactly_two_text_items()
    {
        var left = TextItem("标题\n旧值\n保留");
        var right = TextItem("标题\n新值\n保留\n新增");
        var service = new FakeClipboardService([left, right]);
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        var presentation = await viewModel.PrepareTextDiffAsync([left, right]);

        Assert.NotNull(presentation);
        Assert.Equal(2, presentation!.Diff.Summary.Added);
        Assert.Equal(1, presentation.Diff.Summary.Removed);
        Assert.Equal(2, presentation.Diff.Summary.Same);
        Assert.Contains("记录 1", presentation.LeftLabel);
        Assert.Contains("记录 2", presentation.RightLabel);
        Assert.Contains("已生成文本差异对比", viewModel.StatusText);
        Assert.Empty(service.GetByIdRequests);
    }

    [Fact]
    public async Task PrepareTextDiffAsync_fetches_missing_text_content_before_compare()
    {
        var full = TextItem("完整正文第一行\n完整正文第二行");
        var previewOnly = full with { TextContent = null, PreviewText = "预览" };
        var second = TextItem("完整正文第一行\n改动后的第二行");
        var service = new FakeClipboardService([previewOnly, second]);
        service.FullItems[full.Id] = full;
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        var presentation = await viewModel.PrepareTextDiffAsync([previewOnly, second]);

        Assert.NotNull(presentation);
        Assert.Equal([full.Id], service.GetByIdRequests);
        Assert.Equal(1, presentation!.Diff.Summary.Same);
        Assert.Equal(1, presentation.Diff.Summary.Added);
        Assert.Equal(1, presentation.Diff.Summary.Removed);
    }

    [Fact]
    public async Task PrepareTextDiffAsync_rejects_wrong_count_and_non_text_items()
    {
        var text = TextItem("一");
        var text2 = TextItem("二");
        var image = ImageItem("截图");
        var service = new FakeClipboardService([text, text2, image]);
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        Assert.Null(await viewModel.PrepareTextDiffAsync([text]));
        Assert.Contains("恰好选中两条文本记录", viewModel.StatusText);
        Assert.Null(await viewModel.PrepareTextDiffAsync([text, text2, image]));
        Assert.Contains("恰好选中两条文本记录", viewModel.StatusText);
        Assert.Null(await viewModel.PrepareTextDiffAsync([text, image]));
        Assert.Contains("只支持两条文本记录", viewModel.StatusText);
    }

    [Fact]
    public async Task PrepareTextDiffAsync_reports_oversized_text_without_changing_items()
    {
        var huge = string.Join('\n', Enumerable.Repeat("line", 2001));
        var left = TextItem(huge);
        var right = TextItem("small");
        var service = new FakeClipboardService([left, right]);
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        var presentation = await viewModel.PrepareTextDiffAsync([left, right]);

        Assert.Null(presentation);
        Assert.Contains("文本过长", viewModel.StatusText);
        Assert.Empty(service.GetByIdRequests);
    }
}
