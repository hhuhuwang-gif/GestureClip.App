using GestureClip.Core.Clipboard;
using GestureClip.Features.Clipboard;

namespace GestureClip.App.ViewModels;

public sealed record TextDiffPresentation(string LeftLabel, string RightLabel, TextDiffResult Diff);

public sealed partial class ClipboardOverlayViewModel
{
    /// <summary>
    /// Validates exactly two selected text records and builds an in-memory line diff.
    /// Read-only: never edits, deletes, or uploads the source records.
    /// </summary>
    public async Task<TextDiffPresentation?> PrepareTextDiffAsync(IReadOnlyList<ClipboardItem> selectedItems)
    {
        if (selectedItems.Count != 2)
        {
            StatusText = "请恰好选中两条文本记录再对比差异";
            return null;
        }

        if (selectedItems.Any(item => !item.IsText))
        {
            StatusText = "文本差异对比只支持两条文本记录";
            return null;
        }

        try
        {
            ErrorMessage = null;
            var left = await ResolveFullItemAsync(selectedItems[0]);
            var right = await ResolveFullItemAsync(selectedItems[1]);
            var leftText = left.TextContent ?? left.PreviewText ?? "";
            var rightText = right.TextContent ?? right.PreviewText ?? "";
            if (!TextDiffComparer.TryCompare(leftText, rightText, out var result, out var error) || result is null)
            {
                StatusText = error ?? "无法对比文本差异";
                return null;
            }

            StatusText = "已生成文本差异对比（本机处理）";
            return new TextDiffPresentation(
                $"记录 1 · {left.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}",
                $"记录 2 · {right.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}",
                result);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"对比文本差异失败：{ex.Message}";
            StatusText = "对比文本差异失败";
            return null;
        }
    }
}
