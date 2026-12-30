using GestureClip.App.ViewModels;
using Xunit;

namespace GestureClip.Tests.App;

public sealed partial class ClipboardOverlayViewModelTests
{
    [Fact]
    public async Task ExportSelectedAsMarkdownAsync_writes_single_summary_with_time_source_and_content()
    {
        var tempDir = CreateExportTempDirectory();
        try
        {
            var text = TextItem("第一行\n第二行") with
            {
                SourceProcess = "WINWORD.EXE",
                CreatedAt = new DateTimeOffset(2026, 12, 30, 9, 30, 0, TimeSpan.FromHours(8))
            };
            var image = ImageItem("截图", ocrText: "发票编号 12345\n金额 88.00") with
            {
                SourceProcess = "SnippingTool.exe"
            };
            var service = new FakeClipboardService([text, image]);
            var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);
            string? publishedPath = null;

            var exported = await viewModel.ExportSelectedAsMarkdownAsync(
                [text, image], tempDir, path => publishedPath = path);

            Assert.True(exported);
            var file = Assert.Single(Directory.GetFiles(tempDir, "*.md"));
            Assert.Equal(file, publishedPath);
            var markdown = await File.ReadAllTextAsync(file);
            Assert.Contains("# 剪贴板选中汇总", markdown);
            Assert.Contains("- 共 2 条记录", markdown);
            Assert.Contains("## 1. 文本", markdown);
            var expectedLocalTime = text.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            Assert.Contains($"- 时间：{expectedLocalTime}", markdown);
            Assert.Contains("- 来源：WINWORD.EXE", markdown);
            Assert.Contains("第一行\n第二行", markdown);
            Assert.Contains("## 2. 图片", markdown);
            Assert.Contains("- 来源：SnippingTool.exe", markdown);
            Assert.Contains("OCR 文字：", markdown);
            Assert.Contains("发票编号 12345\n金额 88.00", markdown);
            Assert.Empty(service.GetByIdRequests);
            Assert.Contains("已导出 Markdown 汇总", viewModel.StatusText);
            Assert.Contains("已复制文件", viewModel.StatusText);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportSelectedAsMarkdownAsync_explains_missing_ocr_and_keeps_file_when_clipboard_publish_fails()
    {
        var tempDir = CreateExportTempDirectory();
        try
        {
            var image = ImageItem("截图");
            var service = new FakeClipboardService([image]);
            var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

            var exported = await viewModel.ExportSelectedAsMarkdownAsync(
                [image], tempDir, _ => throw new InvalidOperationException("clipboard busy"));

            Assert.True(exported);
            var markdown = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(tempDir, "*.md")));
            Assert.Contains("（图片记录，本机未识别到 OCR 文字）", markdown);
            Assert.Contains("文件在本机 exports 文件夹", viewModel.StatusText);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportSelectedAsMarkdownAsync_fetches_missing_text_content_and_rejects_empty_selection()
    {
        var tempDir = CreateExportTempDirectory();
        try
        {
            var full = TextItem("完整正文");
            var previewOnly = full with { TextContent = null };
            var service = new FakeClipboardService([full]);
            var viewModel = new ClipboardOverlayViewModel(service, TimeSpan.Zero);

            Assert.False(await viewModel.ExportSelectedAsMarkdownAsync([], tempDir, _ => { }));
            Assert.Contains("先选中要导出的记录", viewModel.StatusText);
            Assert.Empty(Directory.GetFiles(tempDir, "*.md"));

            var exported = await viewModel.ExportSelectedAsMarkdownAsync([previewOnly], tempDir, _ => { });

            Assert.True(exported);
            Assert.Equal([full.Id], service.GetByIdRequests);
            var markdown = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(tempDir, "*.md")));
            Assert.Contains("完整正文", markdown);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static string CreateExportTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gestureclip-md-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
