using GestureClip.Core.Clipboard;

namespace GestureClip.App.ViewModels;

public sealed partial class ClipboardOverlayViewModel
{
    /// <summary>
    /// Merges the selected text records (in order) into one new normal text history record.
    /// Source records are only read; nothing is deleted or uploaded.
    /// </summary>
    public async Task<bool> MergeSelectedAsNewItemAsync(IReadOnlyList<ClipboardItem> selectedItems)
    {
        if (selectedItems.Count < 2)
        {
            StatusText = "请至少选中两条文本记录再合并为新记录";
            return false;
        }

        if (selectedItems.Any(item => !item.IsText))
        {
            StatusText = "合并为新记录只支持文本记录";
            return false;
        }

        try
        {
            ErrorMessage = null;
            var parts = new List<string>(selectedItems.Count);
            foreach (var item in selectedItems)
            {
                var full = await ResolveFullItemAsync(item);
                var raw = full.TextContent ?? item.TextContent ?? item.PreviewText ?? "";
                var normalized = raw
                    .Replace("\r\n", "\n", StringComparison.Ordinal)
                    .Replace('\r', '\n')
                    .TrimEnd('\n');
                if (normalized.Length > 0)
                {
                    parts.Add(normalized);
                }
            }

            if (parts.Count == 0)
            {
                StatusText = "选中的记录没有可合并的文本";
                return false;
            }

            var merged = string.Join("\n", parts);
            var created = await _clipboardService.AddTextRecordAsync(merged, CancellationToken.None);
            if (created is null)
            {
                StatusText = "合并失败：没有可保存的文本";
                return false;
            }

            StatusText = $"已合并 {selectedItems.Count} 条为新剪贴板记录 · 原记录保留";
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"合并为新记录失败：{ex.Message}";
            StatusText = "合并为新记录失败";
            return false;
        }
    }
}
