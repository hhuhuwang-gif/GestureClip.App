using Xunit;
using GestureClip.Tests.TestDoubles;

namespace GestureClip.Tests.App;

public sealed partial class ThemeResourceTests
{

    [Fact]
    public void ClipboardOverlayWindow_uses_compact_opaque_panel_styling()
    {
        var path = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(path);

        Assert.Contains("Width=\"700\"", xaml);
        Assert.Contains("Height=\"760\"", xaml);
        Assert.Contains("AllowsTransparency=\"False\"", xaml);
        Assert.Contains("Background=\"{DynamicResource BrushClipboardOverlayPanel}\"", xaml);
        Assert.Contains("IsSelected", xaml);
        Assert.Contains("ShortcutNumberConverter", xaml);
        Assert.Contains("VirtualizingPanel.IsVirtualizing=\"True\"", xaml);
        Assert.Contains("VirtualizingPanel.VirtualizationMode=\"Recycling\"", xaml);
        Assert.Contains("ScrollViewer.CanContentScroll=\"True\"", xaml);
        Assert.Contains("ScrollViewer.IsDeferredScrollingEnabled=\"True\"", xaml);
        Assert.Contains("<VirtualizingStackPanel />", xaml);
        Assert.Contains("Binding ThumbnailContent, IsAsync=True", xaml);
        var accent = System.Xml.Linq.XDocument.Parse(xaml).Descendants().Single(node =>
            (string?)node.Attribute(System.Xml.Linq.XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "TypeAccentBar");
        Assert.Null(accent.Attribute("Background"));
        Assert.Null(accent.Attribute("Width"));
        Assert.Contains(accent.Descendants(), node =>
            (string?)node.Attribute("Binding") == "{Binding IsSessionCopied}" &&
            node.Elements().Any(setter => (string?)setter.Attribute("Property") == "Background" &&
                (string?)setter.Attribute("Value") == "{DynamicResource BrushSuccess}"));

    }


    [Fact]
    public void ClipboardOverlayWindow_uses_scroll_to_load_more_without_covering_button()
    {
        var xamlPath = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(xamlPath);
        var source = ReadClipboardOverlaySources();

        Assert.Contains("ScrollChanged=\"HistoryList_ScrollChanged\"", xaml);
        Assert.DoesNotContain("加载更多", xaml);
        Assert.Contains("LoadMoreAsync", source);
    }

    [Fact]
    public void ClipboardOverlayWindow_keeps_context_actions_without_building_hidden_detail_panel()
    {
        var path = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(path);

        Assert.DoesNotContain("DetailCopyButton", xaml);
        Assert.DoesNotContain("SelectedImagePreviewPanel", xaml);
        Assert.Contains("CopySelectedMenuItem_Click", xaml);
        Assert.Contains("PasteSelectedMenuItem_Click", xaml);
        Assert.Contains("TogglePinnedMenuItem_Click", xaml);
        Assert.Contains("ToggleFavoriteMenuItem_Click", xaml);
        Assert.Contains("DeleteSelectedMenuItem_Click", xaml);
    }

    [Fact]
    public void ClipboardOverlayWindow_exposes_per_item_quick_action_buttons()
    {
        var xamlPath = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(xamlPath);
        var source = ReadClipboardOverlaySources();

        Assert.Contains("x:Name=\"ItemQuickCopyButton\"", xaml);
        Assert.Contains("x:Name=\"ItemQuickPasteButton\"", xaml);
        Assert.Contains("x:Name=\"ItemQuickPinButton\"", xaml);
        Assert.Contains("x:Name=\"ItemQuickDeleteButton\"", xaml);
        Assert.Contains("QuickCopyItemButton_Click", source);
        Assert.Contains("QuickPasteItemButton_Click", source);
        Assert.Contains("QuickPinItemButton_Click", source);
        Assert.Contains("QuickDeleteItemButton_Click", source);
        Assert.Contains("ConfirmDeleteSelectedItems", source);
        Assert.Contains("删除剪贴板记录", source);
        Assert.Contains("这会从本机剪贴板历史里删除", source);
        Assert.Contains("SelectSingleItem", source);
        Assert.Contains("CopyItemAndHideAsync", source);
        Assert.Contains("OriginalSource", source);
    }

    [Fact]
    public void ClipboardOverlayWindow_supports_search_friendly_keyboard_shortcuts()
    {
        var source = ReadClipboardOverlaySources();

        Assert.Contains("ClearSearchAsync", source);
        Assert.Contains("Key.F", source);
        Assert.Contains("FocusSearchBox", source);
    }

    [Fact]
    public void ClipboardOverlayWindow_exposes_clear_search_button()
    {
        var xamlPath = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(xamlPath);
        var source = ReadClipboardOverlaySources();

        Assert.Contains("x:Name=\"ClearSearchButton\"", xaml);
        Assert.Contains("Click=\"ClearSearchButton_Click\"", xaml);
        Assert.Contains("ClearSearchButton_Click", source);
        Assert.Contains("ClearSearchAsync", source);
    }

    [Fact]
    public void ClipboardOverlayWindow_supports_fast_office_keyboard_shortcuts()
    {
        var source = ReadClipboardOverlaySources();

        Assert.Contains("Key.S", source);
        Assert.Contains("ToggleSelectedFavoriteAsync", source);
        Assert.Contains("Key.P", source);
        Assert.Contains("ToggleSelectedPinnedAsync", source);
        Assert.Contains("SelectFilterByShortcut", source);
    }

    [Fact]
    public void ClipboardOverlayWindow_shows_office_shortcut_hints()
    {
        var path = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(path);

        Assert.Contains("ShortcutHintText", xaml);
        Assert.Contains("IconToolbarButtonStyle", xaml);
        Assert.Contains("SegmentedFilter", xaml);
        Assert.Contains("EmptyStatePanelStyle", xaml);
        Assert.Contains("ShortcutHelpText", xaml);
    }

    [Fact]
    public void ClipboardOverlayWindow_shows_selection_summary()
    {
        var xamlPath = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(xamlPath);
        var source = ReadClipboardOverlaySources();

        Assert.Contains("Text=\"{Binding SummaryText}\"", xaml);
        Assert.Contains("SelectionChanged=\"HistoryList_SelectionChanged\"", xaml);
        Assert.Contains("UpdateSelectedCount", source);
    }

    [Fact]
    public void ClipboardOverlay_loads_thumbnails_only_for_image_rows()
    {
        var path = FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml");
        var xaml = File.ReadAllText(path);
        var codeBehind = ReadClipboardOverlaySources();

        Assert.Contains("ClipboardRowThumbnail", xaml);
        Assert.Contains("Text=\"{Binding ImagePreviewText}\"", xaml);
        Assert.Contains("CopySelectedAsync(GetSelectedItems())", codeBehind);
        Assert.DoesNotContain("SelectedImagePreviewPanel", xaml);
        Assert.Contains("ImageItemPreviewTextBlock", xaml);
        Assert.Contains("Image Source=\"{Binding ThumbnailContent, IsAsync=True", xaml);
        Assert.DoesNotContain("Image Source=\"{Binding TextContent", xaml);
        Assert.DoesNotContain("Image Source=\"{Binding SelectedItem.TextContent", xaml);
        Assert.DoesNotContain("_viewModel.SelectedItem?.IsImage == true", codeBehind);
        Assert.Contains("CopySelectedAsync(GetSelectedItems())", codeBehind);
    }

    [Fact]
    public void ClipboardOverlay_exposes_ocr_text_copy_action()
    {
        var xaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml"));
        var codeBehind = ReadClipboardOverlaySources();
        var copyViewModel = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ViewModels", "ClipboardOverlayViewModel.Copy.cs"));
        var mainViewModel = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ViewModels", "ClipboardOverlayViewModel.cs"));

        Assert.Contains("CopyOcrTextMenuItem", xaml);
        Assert.Contains("Header=\"复制图片中的文字（OCR）\"", xaml);
        Assert.Contains("IsEnabled=\"{Binding SelectedHasOcrText}\"", xaml);
        Assert.Contains("CopyOcrTextMenuItem_Click", codeBehind);
        Assert.Contains("CopySelectedOcrTextAsync(GetSelectedItems())", codeBehind);
        Assert.Contains("CopySelectedOcrTextAsync", copyViewModel);
        Assert.Contains("SelectedHasOcrText", mainViewModel);
        Assert.Contains("复制图片中的文字（OCR）", File.ReadAllText(FindRepositoryFile("HELP.md")));
        Assert.Contains("复制图片中的文字（OCR）", File.ReadAllText(FindRepositoryFile("README.md")));
        Assert.Contains("复制图片中的文字（OCR）", File.ReadAllText(FindRepositoryFile("CHANGELOG.md")));
    }

    [Fact]
    public void ClipboardOverlay_exposes_markdown_summary_export()
    {
        var xaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml"));
        var codeBehind = ReadClipboardOverlaySources();
        var exportViewModel = File.ReadAllText(
            FindRepositoryFile("src", "GestureClip.App", "ViewModels", "ClipboardOverlayViewModel.Export.cs"));

        Assert.Contains("ExportMarkdownMenuItem", xaml);
        Assert.Contains("Header=\"导出选中为 Markdown 汇总\"", xaml);
        Assert.Contains("ExportMarkdownMenuItem_Click", codeBehind);
        Assert.Contains("ExportSelectedAsMarkdownAsync(GetSelectedItems())", codeBehind);
        Assert.Contains("ExportSelectedAsMarkdownAsync", exportViewModel);
        Assert.Contains("导出选中为 Markdown 汇总", File.ReadAllText(FindRepositoryFile("HELP.md")));
        Assert.Contains("导出选中为 Markdown 汇总", File.ReadAllText(FindRepositoryFile("README.md")));
        Assert.Contains("导出选中为 Markdown 汇总", File.ReadAllText(FindRepositoryFile("CHANGELOG.md")));
    }

    [Fact]
    public void ClipboardOverlay_exposes_text_diff_action_and_local_window()
    {
        var xaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml"));
        var codeBehind = ReadClipboardOverlaySources();
        var diffViewModel = File.ReadAllText(
            FindRepositoryFile("src", "GestureClip.App", "ViewModels", "ClipboardOverlayViewModel.Diff.cs"));
        var windowXaml = File.ReadAllText(
            FindRepositoryFile("src", "GestureClip.App", "TextDiffWindow.xaml"));
        var windowCode = File.ReadAllText(
            FindRepositoryFile("src", "GestureClip.App", "TextDiffWindow.xaml.cs"));

        Assert.Contains("CompareTextDiffMenuItem", xaml);
        Assert.Contains("Header=\"对比文本差异（恰好两条文本）\"", xaml);
        Assert.Contains("CompareTextDiffMenuItem_Click", codeBehind);
        Assert.Contains("PrepareTextDiffAsync(GetSelectedItems())", codeBehind);
        Assert.Contains("new TextDiffWindow(presentation).Show()", codeBehind);
        Assert.Contains("PrepareTextDiffAsync", diffViewModel);
        Assert.Contains("恰好选中两条文本记录", diffViewModel);
        Assert.Contains("TextDiffComparer.TryCompare", diffViewModel);
        Assert.Contains("复制差异结果", windowXaml);
        Assert.Contains("CopyReportButton_Click", windowXaml);
        Assert.Contains("Clipboard.SetText(_report)", windowCode);
        Assert.Contains("新增", windowCode);
        Assert.Contains("对比文本差异", File.ReadAllText(FindRepositoryFile("HELP.md")));
        Assert.Contains("对比文本差异", File.ReadAllText(FindRepositoryFile("README.md")));
        Assert.Contains("对比文本差异", File.ReadAllText(FindRepositoryFile("CHANGELOG.md")));
        Assert.Contains("对比文本差异", File.ReadAllText(FindRepositoryFile("docs", "OFFICE_WORKFLOW.md")));
    }

    [Fact]
    public void ClipboardOverlay_exposes_merge_new_record_action()
    {
        var xaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml"));
        var codeBehind = ReadClipboardOverlaySources();
        var mergeViewModel = File.ReadAllText(
            FindRepositoryFile("src", "GestureClip.App", "ViewModels", "ClipboardOverlayViewModel.Merge.cs"));
        var service = File.ReadAllText(
            FindRepositoryFile("src", "GestureClip.Features", "Clipboard", "ClipboardService.History.cs"));

        Assert.Contains("MergeNewRecordMenuItem", xaml);
        Assert.Contains("Header=\"合并为新记录（按顺序，保留原记录）\"", xaml);
        Assert.Contains("MergeNewRecordMenuItem_Click", codeBehind);
        Assert.Contains("MergeSelectedAsNewItemAsync(GetSelectedItems())", codeBehind);
        Assert.Contains("MergeSelectedAsNewItemAsync", mergeViewModel);
        Assert.Contains("AddTextRecordAsync", mergeViewModel);
        Assert.Contains("请至少选中两条文本记录再合并为新记录", mergeViewModel);
        Assert.Contains("合并为新记录只支持文本记录", mergeViewModel);
        Assert.Contains("AddTextRecordAsync", service);
        Assert.Contains("合并为新记录", File.ReadAllText(FindRepositoryFile("CHANGELOG.md")));
        Assert.Contains("合并为新记录", File.ReadAllText(FindRepositoryFile("README.md")));
        Assert.Contains("合并为新记录", File.ReadAllText(FindRepositoryFile("HELP.md")));
        Assert.Contains("合并为新记录", File.ReadAllText(FindRepositoryFile("docs", "OFFICE_WORKFLOW.md")));
    }

    [Fact]
    public void ClipboardOverlay_exposes_batch_clean_pipeline_actions()
    {
        var xaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml"));
        var codeBehind = ReadClipboardOverlaySources();
        var pipelineViewModel = File.ReadAllText(FindRepositoryFile(
            "src", "GestureClip.App", "ViewModels", "ClipboardOverlayViewModel.BatchPipeline.cs"));

        Assert.Contains("BatchCleanCopyMenuItem", xaml);
        Assert.Contains("Header=\"一键整理并复制（清洗+去重+JSON 格式化）\"", xaml);
        Assert.Contains("BatchCleanExportMenuItem", xaml);
        Assert.Contains("Header=\"一键整理并导出 Markdown（清洗+去重+JSON 格式化）\"", xaml);
        Assert.Contains("BatchCleanCopyMenuItem_Click", codeBehind);
        Assert.Contains("BatchCleanExportMenuItem_Click", codeBehind);
        Assert.Contains("RunBatchCleanCopyAsync(GetSelectedItems())", codeBehind);
        Assert.Contains("RunBatchCleanExportMarkdownAsync(GetSelectedItems())", codeBehind);
        Assert.Contains("RunBatchCleanCopyAsync", pipelineViewModel);
        Assert.Contains("RunBatchCleanExportMarkdownAsync", pipelineViewModel);
        Assert.Contains("TryFormatJson", pipelineViewModel);
        Assert.Contains("seenTexts.Add", pipelineViewModel);
        Assert.Contains("一键整理并复制", File.ReadAllText(FindRepositoryFile("HELP.md")));
        Assert.Contains("一键整理并复制", File.ReadAllText(FindRepositoryFile("README.md")));
        Assert.Contains("一键整理并复制", File.ReadAllText(FindRepositoryFile("CHANGELOG.md")));
        Assert.Contains("一键整理并复制", File.ReadAllText(FindRepositoryFile("docs", "OFFICE_WORKFLOW.md")));
        Assert.Contains("一键整理并导出 Markdown", File.ReadAllText(FindRepositoryFile("HELP.md")));
        Assert.Contains("一键整理并导出 Markdown", File.ReadAllText(FindRepositoryFile("README.md")));
        Assert.Contains("一键整理并导出 Markdown", File.ReadAllText(FindRepositoryFile("CHANGELOG.md")));
        Assert.Contains("一键整理并导出 Markdown", File.ReadAllText(FindRepositoryFile("docs", "OFFICE_WORKFLOW.md")));
    }
}
