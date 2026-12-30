using GestureClip.App.ViewModels;
using Xunit;

namespace GestureClip.Tests.App;

public sealed partial class ClipboardOverlayViewModelTests
{
    [Fact]
    public async Task MergeSelectedAsNewItemAsync_combines_texts_in_order_and_keeps_originals()
    {
        var first = TextItem("第一行\r\n第二行\r\n");
        var fullSecond = TextItem("完整第三行");
        var previewOnly = fullSecond with { TextContent = null, PreviewText = "预览" };
        var third = TextItem("末尾");
        var service = new FakeClipboardService([first, previewOnly, third]);
        service.FullItems[fullSecond.Id] = fullSecond;
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        var merged = await viewModel.MergeSelectedAsNewItemAsync([first, previewOnly, third]);

        Assert.True(merged);
        var record = Assert.Single(service.AddedTextRecords);
        Assert.Equal("第一行\n第二行\n完整第三行\n末尾", record);
        Assert.Equal([fullSecond.Id], service.GetByIdRequests);
        Assert.Empty(service.DeletedIds);
        Assert.Contains("已合并 3 条", viewModel.StatusText);
        Assert.Contains("原记录保留", viewModel.StatusText);
    }

    [Fact]
    public async Task MergeSelectedAsNewItemAsync_rejects_single_image_and_empty_text_selection()
    {
        var first = TextItem("甲");
        var second = TextItem("乙");
        var image = ImageItem("截图");
        var empty = TextItem("");
        var service = new FakeClipboardService([first, second, image, empty]);
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        Assert.False(await viewModel.MergeSelectedAsNewItemAsync([first]));
        Assert.Contains("至少选中两条文本记录", viewModel.StatusText);

        Assert.False(await viewModel.MergeSelectedAsNewItemAsync([first, image]));
        Assert.Contains("只支持文本记录", viewModel.StatusText);

        Assert.False(await viewModel.MergeSelectedAsNewItemAsync([empty, empty with { Id = Guid.NewGuid() }]));
        Assert.Contains("没有可合并的文本", viewModel.StatusText);

        Assert.Empty(service.AddedTextRecords);
    }

    [Fact]
    public async Task MergeSelectedAsNewItemAsync_reports_insert_failure_without_touching_history()
    {
        var first = TextItem("甲");
        var second = TextItem("乙");
        var service = new FakeClipboardService([first, second])
        {
            AddTextRecordHandler = _ => throw new InvalidOperationException("disk full")
        };
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        var merged = await viewModel.MergeSelectedAsNewItemAsync([first, second]);

        Assert.False(merged);
        Assert.Contains("合并为新记录失败", viewModel.StatusText);
        Assert.Contains("disk full", viewModel.ErrorMessage);
        Assert.Empty(service.AddedTextRecords);
        Assert.Empty(service.DeletedIds);
    }
}
