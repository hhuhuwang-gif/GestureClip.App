using System.Text;
using GestureClip.Core.Clipboard;
using GestureClip.Features.Assistant;

namespace GestureClip.App.ViewModels;

public sealed partial class ClipboardOverlayViewModel
{
    private sealed record BatchCleanEntry(ClipboardItem Item, string Text, bool IsImage, bool OcrMissing);

    private sealed record BatchCleanOutcome(
        IReadOnlyList<BatchCleanEntry> Entries,
        int SourceCount,
        int FormattedJsonCount,
        int DuplicateCount)
    {
        public string MergedText => string.Join("\n", Entries.Select(entry => entry.Text));
    }

    /// <summary>
    /// One-click office pipeline for selected text records: clean trailing whitespace and blank lines,
    /// pretty-format records that are valid JSON, drop duplicates after cleaning (keeping first-seen order),
    /// merge into one plain text and copy it to the clipboard. Source records are untouched.
    /// </summary>
    public async Task<bool> RunBatchCleanCopyAsync(IReadOnlyList<ClipboardItem> selectedItems)
    {
        if (selectedItems.Count == 0)
        {
            StatusText = "先选中要整理的文本记录";
            return false;
        }

        if (selectedItems.Any(item => item.IsImage))
        {
            StatusText = "一键整理只支持文本记录（图片可先用「复制图片中的文字（OCR）」）";
            return false;
        }

        try
        {
            ErrorMessage = null;
            var outcome = await BuildBatchCleanOutcomeAsync(selectedItems, includeImages: false);
            var merged = outcome.MergedText;
            if (merged.Length == 0)
            {
                StatusText = "选中的记录没有可整理的文本";
                return false;
            }

            var template = outcome.Entries[0].Item;
            var mergedItem = template with
            {
                ContentType = "text",
                TextContent = merged,
                PreviewText = merged.Length > TextPreviewLength ? merged[..TextPreviewLength] : merged,
                ThumbnailContent = null,
                OcrText = null
            };
            await _clipboardService.CopyItemsAsync([mergedItem], CancellationToken.None);
            MarkItemsUsed(selectedItems.Select(item => item.Id).ToArray());
            StatusText = $"已整理并复制 {outcome.Entries.Count} 条（原选中 {selectedItems.Count} 条 · 去重 {outcome.DuplicateCount} 条 · JSON 格式化 {outcome.FormattedJsonCount} 条）· 面板未关闭";
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"一键整理并复制失败：{ex.Message}";
            StatusText = "一键整理并复制失败";
            return false;
        }
    }

    /// <summary>
    /// Same cleaning/formatting/dedupe pipeline as <see cref="RunBatchCleanCopyAsync"/>, but writes the
    /// organized records into one local Markdown file (text cleaned, JSON formatted, duplicates removed;
    /// images keep their cleaned local OCR text) and publishes the file to the clipboard.
    /// </summary>
    public async Task<bool> RunBatchCleanExportMarkdownAsync(
        IReadOnlyList<ClipboardItem> selectedItems,
        string? exportDirectory = null,
        Action<string>? publishFile = null)
    {
        if (selectedItems.Count == 0)
        {
            StatusText = "先选中要整理的记录";
            return false;
        }

        try
        {
            ErrorMessage = null;
            var (path, outcome) = await Task.Run(() => WriteBatchCleanMarkdownFileAsync(selectedItems, exportDirectory));
            if (outcome.Entries.Count == 0)
            {
                StatusText = "选中的记录没有可整理的文本";
                return false;
            }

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
            var summary = $"已整理 {outcome.Entries.Count} 条（去重 {outcome.DuplicateCount} 条 · JSON 格式化 {outcome.FormattedJsonCount} 条）";
            StatusText = publishFailed
                ? $"已导出整理后的 Markdown：{fileName}（{summary}；文件在本机 exports 文件夹）"
                : $"已导出整理后的 Markdown：{fileName}（{summary}；已复制文件，可直接粘贴）";
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"一键整理并导出失败：{ex.Message}";
            StatusText = "一键整理并导出失败";
            return false;
        }
    }

    private async Task<BatchCleanOutcome> BuildBatchCleanOutcomeAsync(
        IReadOnlyList<ClipboardItem> selectedItems,
        bool includeImages)
    {
        var entries = new List<BatchCleanEntry>(selectedItems.Count);
        var seenTexts = new HashSet<string>(StringComparer.Ordinal);
        var formattedJsonCount = 0;
        var duplicateCount = 0;

        foreach (var item in selectedItems)
        {
            if (item.IsImage)
            {
                if (!includeImages)
                {
                    continue;
                }

                var ocr = string.IsNullOrEmpty(item.OcrText)
                    ? string.Empty
                    : NormalizePipelineNewlines(CleanPlainText(item.OcrText));
                entries.Add(new BatchCleanEntry(item, ocr, IsImage: true, OcrMissing: ocr.Length == 0));
                continue;
            }

            var full = await ResolveFullItemAsync(item);
            var raw = full.TextContent ?? item.TextContent ?? item.PreviewText ?? "";
            var cleaned = CleanBatchText(raw, out var formattedJson);
            if (cleaned.Length == 0)
            {
                continue;
            }

            if (!seenTexts.Add(cleaned))
            {
                duplicateCount++;
                continue;
            }

            if (formattedJson)
            {
                formattedJsonCount++;
            }

            entries.Add(new BatchCleanEntry(full, cleaned, IsImage: false, OcrMissing: false));
        }

        return new BatchCleanOutcome(entries, selectedItems.Count, formattedJsonCount, duplicateCount);
    }

    private static string CleanBatchText(string raw, out bool formattedJson)
    {
        formattedJson = false;
        var cleaned = NormalizePipelineNewlines(CleanPlainText(raw));
        if (cleaned.Length == 0)
        {
            return cleaned;
        }

        if (LocalTextTransforms.TryFormatJson(cleaned, out var formatted, out _))
        {
            formattedJson = true;
            return NormalizePipelineNewlines(formatted);
        }

        return cleaned;
    }

    private static string NormalizePipelineNewlines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private async Task<(string Path, BatchCleanOutcome Outcome)> WriteBatchCleanMarkdownFileAsync(
        IReadOnlyList<ClipboardItem> selectedItems,
        string? exportDirectory)
    {
        var outcome = await BuildBatchCleanOutcomeAsync(selectedItems, includeImages: true);
        if (outcome.Entries.Count == 0)
        {
            return (string.Empty, outcome);
        }

        var directory = string.IsNullOrWhiteSpace(exportDirectory)
            ? System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GestureClip",
                "exports")
            : exportDirectory;
        System.IO.Directory.CreateDirectory(directory);

        var markdown = BuildBatchCleanMarkdown(outcome);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        var path = System.IO.Path.Combine(directory, $"剪贴板整理_{stamp}.md");
        await System.IO.File.WriteAllTextAsync(path, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return (path, outcome);
    }

    private static string BuildBatchCleanMarkdown(BatchCleanOutcome outcome)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# 剪贴板整理汇总");
        builder.AppendLine();
        builder.AppendLine($"- 导出时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine($"- 整理后 {outcome.Entries.Count} 条（原选中 {outcome.SourceCount} 条 · 去重 {outcome.DuplicateCount} 条 · JSON 格式化 {outcome.FormattedJsonCount} 条）");
        builder.AppendLine();

        var index = 0;
        foreach (var entry in outcome.Entries)
        {
            index++;
            var createdAt = entry.Item.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            var source = string.IsNullOrWhiteSpace(entry.Item.SourceProcess) ? "来源未知" : entry.Item.SourceProcess!;
            builder.AppendLine($"## {index}. {(entry.IsImage ? "图片" : "文本")}");
            builder.AppendLine();
            builder.AppendLine($"- 时间：{createdAt}");
            builder.AppendLine($"- 来源：{source}");
            builder.AppendLine();

            if (entry.IsImage)
            {
                if (entry.OcrMissing)
                {
                    builder.AppendLine("（图片记录，本机未识别到 OCR 文字）");
                }
                else
                {
                    builder.AppendLine("OCR 文字：");
                    builder.AppendLine();
                    builder.AppendLine(entry.Text);
                }
            }
            else
            {
                builder.AppendLine(entry.Text);
            }

            builder.AppendLine();
        }

        return builder.ToString();
    }
}
