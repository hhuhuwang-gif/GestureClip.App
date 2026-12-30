using System.Text;
using GestureClip.Core.Clipboard;

namespace GestureClip.App.ViewModels;

public sealed partial class ClipboardOverlayViewModel
{
    private async Task<IReadOnlyList<ClipboardItem>> CollectPlainItemsAsync(IReadOnlyList<ClipboardItem> selectedItems)
    {
        var plainItems = new List<ClipboardItem>(selectedItems.Count);
        foreach (var item in selectedItems)
        {
            var full = await ResolveFullItemAsync(item);
            var raw = full.TextContent ?? item.TextContent ?? item.PreviewText ?? "";
            var plain = CleanPlainText(raw);
            if (string.IsNullOrEmpty(plain))
            {
                continue;
            }

            plainItems.Add(full with
            {
                ContentType = "text",
                TextContent = plain,
                PreviewText = plain.Length > TextPreviewLength ? plain[..TextPreviewLength] : plain
            });
        }
        return plainItems;
    }

    private async Task<IReadOnlyList<string>> ExportItemsAsync(IReadOnlyList<ClipboardItem> selectedItems)
    {
        var exportDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GestureClip",
            "exports");
        System.IO.Directory.CreateDirectory(exportDir);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var files = new List<string>();
        var index = 0;
        foreach (var item in selectedItems)
        {
            var full = await ResolveFullItemAsync(item);
            index++;
            var suffix = selectedItems.Count > 1 ? $"_{index}" : "";
            if (full.IsImage && !string.IsNullOrEmpty(full.TextContent))
            {
                var path = System.IO.Path.Combine(exportDir, $"剪贴板_{stamp}{suffix}.png");
                await System.IO.File.WriteAllBytesAsync(
                    path,
                    GestureClip.Infrastructure.Clipboard.ClipboardImageFactory.GetPngBytes(full.TextContent));
                files.Add(path);
            }
            else
            {
                var text = full.TextContent ?? full.PreviewText;
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                var path = System.IO.Path.Combine(exportDir, $"剪贴板_{stamp}{suffix}.txt");
                await System.IO.File.WriteAllTextAsync(path, text);
                files.Add(path);
            }
        }
        return files;
    }

    /// <summary>
    /// Exports the selected history records into one local Markdown summary file (time, source, content).
    /// Images use their local OCR text; no upload or re-recognition happens.
    /// </summary>
    public async Task<bool> ExportSelectedAsMarkdownAsync(
        IReadOnlyList<ClipboardItem> selectedItems,
        string? exportDirectory = null,
        Action<string>? publishFile = null)
    {
        if (selectedItems.Count == 0)
        {
            StatusText = "先选中要导出的记录";
            return false;
        }

        try
        {
            ErrorMessage = null;
            var path = await Task.Run(() => ExportMarkdownFileAsync(selectedItems, exportDirectory));
            var publishFailed = false;
            try
            {
                (publishFile ?? PublishExportedFile)(path);
            }
            catch
            {
                publishFailed = true;
            }

            var fileName = System.IO.Path.GetFileName(path);
            StatusText = publishFailed
                ? $"已导出 Markdown 汇总：{fileName}（文件在本机 exports 文件夹）"
                : $"已导出 Markdown 汇总：{fileName}（已复制文件，可直接粘贴）";
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"导出 Markdown 汇总失败：{ex.Message}";
            StatusText = "导出 Markdown 汇总失败";
            return false;
        }
    }

    private async Task<string> ExportMarkdownFileAsync(
        IReadOnlyList<ClipboardItem> selectedItems, string? exportDirectory)
    {
        var directory = string.IsNullOrWhiteSpace(exportDirectory)
            ? System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GestureClip",
                "exports")
            : exportDirectory;
        System.IO.Directory.CreateDirectory(directory);

        var markdown = await BuildMarkdownSummaryAsync(selectedItems);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        var path = System.IO.Path.Combine(directory, $"剪贴板汇总_{stamp}.md");
        await System.IO.File.WriteAllTextAsync(path, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    private async Task<string> BuildMarkdownSummaryAsync(IReadOnlyList<ClipboardItem> selectedItems)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# 剪贴板选中汇总");
        builder.AppendLine();
        builder.AppendLine($"- 导出时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine($"- 共 {selectedItems.Count} 条记录");
        builder.AppendLine();

        var index = 0;
        foreach (var item in selectedItems)
        {
            // Image rows already carry OCR text and metadata; reading the full base64 payload is unnecessary.
            var full = item.IsImage ? item : await ResolveFullItemAsync(item);
            index++;
            var createdAt = full.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            var source = string.IsNullOrWhiteSpace(full.SourceProcess) ? "来源未知" : full.SourceProcess!;
            builder.AppendLine($"## {index}. {(full.IsImage ? "图片" : "文本")}");
            builder.AppendLine();
            builder.AppendLine($"- 时间：{createdAt}");
            builder.AppendLine($"- 来源：{source}");
            builder.AppendLine();

            if (full.IsImage)
            {
                if (full.HasOcrText)
                {
                    builder.AppendLine("OCR 文字：");
                    builder.AppendLine();
                    builder.AppendLine(NormalizeMarkdownContent(full.OcrText!));
                }
                else
                {
                    builder.AppendLine("（图片记录，本机未识别到 OCR 文字）");
                }
            }
            else
            {
                var content = full.TextContent ?? full.PreviewText;
                builder.AppendLine(string.IsNullOrWhiteSpace(content)
                    ? "（空内容）"
                    : NormalizeMarkdownContent(content));
            }

            builder.AppendLine();
        }

        return builder.ToString();
    }

    private static string NormalizeMarkdownContent(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

    private static void PublishExportedFile(string path)
    {
        var dropList = new System.Collections.Specialized.StringCollection();
        dropList.Add(path);
        System.Windows.Clipboard.SetFileDropList(dropList);
    }

    private async Task<ClipboardItem> ResolveFullItemAsync(ClipboardItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.TextContent))
        {
            return item;
        }
        return await _clipboardService.GetByIdAsync(item.Id, CancellationToken.None) ?? item;
    }
}
