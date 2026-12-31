using GestureClip.App.ViewModels;
using GestureClip.Features.Assistant;
using Xunit;

namespace GestureClip.Tests.App;

public sealed partial class ClipboardOverlayViewModelTests
{
    [Fact]
    public async Task RunBatchCleanCopyAsync_cleans_dedupes_formats_json_and_merges_in_order()
    {
        var messy = TextItem("第一行   \r\n\r\n\r\n第二行  \r\n");
        var compactJson = TextItem("{\"b\":1,\"a\":[1,2]}");
        var spacedJson = TextItem("{ \"b\": 1, \"a\": [1, 2] }");
        var duplicateText = TextItem("第一行\n\n第二行");
        var fullPreview = TextItem("第三段");
        var previewOnly = fullPreview with { TextContent = null, PreviewText = "预览" };
        var service = new FakeClipboardService([messy, compactJson, spacedJson, duplicateText, previewOnly]);
        service.FullItems[fullPreview.Id] = fullPreview;
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        var copied = await viewModel.RunBatchCleanCopyAsync([messy, compactJson, spacedJson, duplicateText, previewOnly]);

        Assert.True(copied);
        Assert.True(LocalTextTransforms.TryFormatJson("{\"b\":1,\"a\":[1,2]}", out var expectedJson, out _));
        expectedJson = expectedJson.Replace("\r\n", "\n");
        var copiedItem = Assert.Single(service.LastCopiedItems!);
        Assert.Equal("第一行\n\n第二行\n" + expectedJson + "\n第三段", copiedItem.TextContent);
        Assert.Equal([previewOnly.Id], service.GetByIdRequests);
        Assert.Empty(service.AddedTextRecords);
        Assert.Empty(service.DeletedIds);
        Assert.Contains("已整理并复制 3 条", viewModel.StatusText);
        Assert.Contains("去重 2 条", viewModel.StatusText);
        Assert.Contains("JSON 格式化 1 条", viewModel.StatusText);
    }

    [Fact]
    public async Task RunBatchCleanCopyAsync_rejects_empty_image_blank_and_copy_failure()
    {
        var first = TextItem("甲");
        var second = TextItem("乙");
        var image = ImageItem("截图");
        var blank = TextItem("   \r\n\r\n   ");
        var service = new FakeClipboardService([first, second, image, blank]);
        var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

        Assert.False(await viewModel.RunBatchCleanCopyAsync([]));
        Assert.Contains("先选中要整理的文本记录", viewModel.StatusText);

        Assert.False(await viewModel.RunBatchCleanCopyAsync([first, image]));
        Assert.Contains("只支持文本记录", viewModel.StatusText);

        Assert.False(await viewModel.RunBatchCleanCopyAsync([blank, blank with { Id = Guid.NewGuid() }]));
        Assert.Contains("没有可整理的文本", viewModel.StatusText);
        Assert.Equal(0, service.CopyCount);

        service.CopyHandler = (_, _) => throw new InvalidOperationException("clipboard busy");
        var failed = await viewModel.RunBatchCleanCopyAsync([first, second]);
        Assert.False(failed);
        Assert.Contains("一键整理并复制失败", viewModel.StatusText);
        Assert.Contains("clipboard busy", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task RunBatchCleanExportMarkdownAsync_cleans_dedupes_formats_json_and_keeps_image_ocr()
    {
        var tempDir = CreateBatchExportTempDirectory();
        try
        {
            var messy = TextItem("会议纪要   \n\n\n结论：下周交付  ") with
            {
                SourceProcess = "WINWORD.EXE",
                CreatedAt = new DateTimeOffset(2026, 12, 30, 9, 30, 0, TimeSpan.FromHours(8))
            };
            var compactJson = TextItem("{\"b\":1,\"a\":[1,2]}");
            var spacedJson = TextItem("{ \"b\": 1, \"a\": [1, 2] }");
            var image = ImageItem("截图", ocrText: "发票编号 12345   \n\n\n金额 88.00  ") with
            {
                SourceProcess = "SnippingTool.exe"
            };
            var emptyOcrImage = ImageItem("无字截图");
            var service = new FakeClipboardService([messy, compactJson, spacedJson, image, emptyOcrImage]);
            var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);
            string? publishedPath = null;

            var exported = await viewModel.RunBatchCleanExportMarkdownAsync(
                [messy, compactJson, spacedJson, image, emptyOcrImage], tempDir, path => publishedPath = path);

            Assert.True(exported);
            var file = Assert.Single(Directory.GetFiles(tempDir, "*.md"));
            Assert.Equal(file, publishedPath);
            Assert.Contains("剪贴板整理_", Path.GetFileName(file));
            var markdown = await File.ReadAllTextAsync(file);
            Assert.Contains("# 剪贴板整理汇总", markdown);
            Assert.Contains("整理后 4 条（原选中 5 条 · 去重 1 条 · JSON 格式化 1 条）", markdown);
            Assert.Contains("## 1. 文本", markdown);
            Assert.Contains("- 来源：WINWORD.EXE", markdown);
            Assert.Contains("会议纪要\n\n结论：下周交付", markdown);
            Assert.True(LocalTextTransforms.TryFormatJson("{\"b\":1,\"a\":[1,2]}", out var expectedJson, out _));
            Assert.Contains(expectedJson.Replace("\r\n", "\n"), markdown);
            Assert.Contains("## 3. 图片", markdown);
            Assert.Contains("- 来源：SnippingTool.exe", markdown);
            Assert.Contains("OCR 文字：", markdown);
            Assert.Contains("发票编号 12345\n\n金额 88.00", markdown);
            Assert.Contains("（图片记录，本机未识别到 OCR 文字）", markdown);
            Assert.Contains("已导出整理后的 Markdown", viewModel.StatusText);
            Assert.Contains("已复制文件", viewModel.StatusText);
            Assert.Contains("去重 1 条", viewModel.StatusText);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task RunBatchCleanExportMarkdownAsync_handles_empty_selection_blank_text_and_publish_failure()
    {
        var tempDir = CreateBatchExportTempDirectory();
        try
        {
            var text = TextItem("可导出的内容");
            var blank = TextItem("  \n\n  ");
            var service = new FakeClipboardService([text, blank]);
            var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

            Assert.False(await viewModel.RunBatchCleanExportMarkdownAsync([], tempDir, _ => { }));
            Assert.Contains("先选中要整理的记录", viewModel.StatusText);

            Assert.False(await viewModel.RunBatchCleanExportMarkdownAsync([blank], tempDir, _ => { }));
            Assert.Contains("没有可整理的文本", viewModel.StatusText);
            Assert.Empty(Directory.GetFiles(tempDir, "*.md"));

            var exported = await viewModel.RunBatchCleanExportMarkdownAsync(
                [text], tempDir, _ => throw new InvalidOperationException("clipboard busy"));
            Assert.True(exported);
            Assert.Single(Directory.GetFiles(tempDir, "*.md"));
            Assert.Contains("文件在本机 exports 文件夹", viewModel.StatusText);

            var blockingFile = Path.Combine(tempDir, "not-a-directory.txt");
            await File.WriteAllTextAsync(blockingFile, "x");
            var failed = await viewModel.RunBatchCleanExportMarkdownAsync([text], blockingFile, _ => { });
            Assert.False(failed);
            Assert.Contains("一键整理并导出失败", viewModel.StatusText);
            Assert.Contains("一键整理并导出失败", viewModel.ErrorMessage);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static string CreateBatchExportTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gestureclip-batch-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
