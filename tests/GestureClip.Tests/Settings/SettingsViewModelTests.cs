using GestureClip.App.ViewModels;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Configuration;
using GestureClip.Core.Diagnostics;
using GestureClip.Core.Maintenance;
using GestureClip.Core.Gestures;
using GestureClip.Core.Hotkeys;
using GestureClip.Core.Privacy;
using GestureClip.Core.Runtime;
using GestureClip.Core.Screenshot;
using GestureClip.Core.Settings;
using GestureClip.Core.SystemInfo;
using GestureClip.Features.Gestures;
using GestureClip.Infrastructure.Paths;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GestureClip.Tests.Settings;

public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task RefreshClipboardStatsAsync_updates_clipboard_item_count()
    {
        var repository = new FakeClipboardRepository { Count = 3 };
        var viewModel = CreateViewModel(repository: repository);

        await viewModel.RefreshClipboardStatsAsync();

        Assert.Equal(3, viewModel.ClipboardItemCount);
    }

    [Fact]
    public async Task ClearAllClipboardItemsAsync_deletes_when_user_confirms()
    {
        var repository = new FakeClipboardRepository { Count = 4 };
        var overlay = new FakeClipboardOverlayService();
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(repository: repository, overlay: overlay, confirmation: confirmation);

        await viewModel.ClearAllClipboardItemsAsync();

        Assert.Equal(1, repository.ClearAllCount);
        Assert.Equal(1, overlay.RefreshCount);
        Assert.Equal(0, viewModel.ClipboardItemCount);
    }

    [Fact]
    public async Task ClearAllClipboardItemsAsync_does_not_delete_when_user_cancels()
    {
        var repository = new FakeClipboardRepository { Count = 4 };
        var confirmation = new FakeConfirmationService { Result = false };
        var viewModel = CreateViewModel(repository: repository, confirmation: confirmation);

        await viewModel.ClearAllClipboardItemsAsync();

        Assert.Equal(0, repository.ClearAllCount);
        Assert.Equal(4, viewModel.ClipboardItemCount);
    }

    [Fact]
    public async Task ClearUnpinnedClipboardItemsAsync_calls_repository_and_refreshes_overlay()
    {
        var repository = new FakeClipboardRepository { Count = 5 };
        var overlay = new FakeClipboardOverlayService();
        var viewModel = CreateViewModel(repository: repository, overlay: overlay, confirmation: new FakeConfirmationService { Result = true });

        await viewModel.ClearUnpinnedClipboardItemsAsync();

        Assert.Equal(1, repository.ClearUnpinnedCount);
        Assert.Equal(1, overlay.RefreshCount);
    }

    [Fact]
    public async Task ApplyClipboardCleanupAsync_calls_repository_with_current_settings()
    {
        var repository = new FakeClipboardRepository { Count = 8 };
        var viewModel = CreateViewModel(repository: repository, confirmation: new FakeConfirmationService { Result = true });
        viewModel.ClipboardMaxItems = 500;
        viewModel.SelectedClipboardRetentionOption = viewModel.ClipboardRetentionOptions.Single(option => option.Days == 90);

        await viewModel.ApplyClipboardCleanupAsync();

        Assert.Equal((500, 90), repository.LastCleanup);
    }

    [Fact]
    public async Task Clipboard_cleanup_setting_changes_are_saved()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.ClipboardMaxItems = 5000;
        viewModel.SelectedClipboardRetentionOption = viewModel.ClipboardRetentionOptions.Single(option => option.Days == 0);

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.ClipboardMaxItems, out var maxItems) && Equals(maxItems, 5000) &&
            settings.Values.TryGetValue(SettingKeys.ClipboardRetentionDays, out var retentionDays) && Equals(retentionDays, 0));
    }

    [Fact]
    public async Task Changing_clipboard_hotkey_saves_setting_and_restarts_hotkey_service()
    {
        var settings = new FakeSettingsService();
        var hotkey = new FakeGlobalHotkeyService();
        var viewModel = CreateViewModel(settings: settings, hotkey: hotkey);

        viewModel.OpenClipboardHotkeyText = "Ctrl+Alt+V";

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.HotkeyOpenClipboardOverlayKey, out var value) &&
            Equals(value, "Ctrl + Alt + V"));
        Assert.Equal(1, hotkey.StopCount);
        Assert.Equal(1, hotkey.StartCount);
    }

    [Fact]
    public async Task Changing_region_screenshot_hotkey_saves_setting_and_restarts_hotkey_service()
    {
        var settings = new FakeSettingsService();
        var hotkey = new FakeGlobalHotkeyService();
        var viewModel = CreateViewModel(settings: settings, hotkey: hotkey);

        viewModel.RegionScreenshotHotkeyText = "Ctrl+Alt+S";

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.HotkeyRegionScreenshotKey, out var value) &&
            Equals(value, "Ctrl + Alt + S"));
        Assert.Equal(1, hotkey.StopCount);
        Assert.Equal(1, hotkey.StartCount);
    }

    [Fact]
    public async Task Capture_screenshot_actions_update_status_text()
    {
        var screenshot = new FakeScreenshotService();
        var viewModel = CreateViewModel(screenshotService: screenshot);

        await viewModel.CaptureRegionScreenshotAsync();
        Assert.Equal(1, screenshot.RegionCalls);
        Assert.Contains("区域截图已复制到剪贴板", viewModel.ScreenshotStatusText);

        await viewModel.CaptureWindowScreenshotAsync();
        Assert.Equal(1, screenshot.WindowCalls);
        Assert.Contains("窗口截图已复制到剪贴板", viewModel.ScreenshotStatusText);

        await viewModel.CaptureLongScreenshotAsync();
        Assert.Equal(1, screenshot.LongCalls);
        Assert.Contains("100×300", viewModel.ScreenshotStatusText);
        Assert.Contains("2 帧", viewModel.ScreenshotStatusText);
    }

    [Fact]
    public async Task Capture_long_screenshot_maps_cancel_and_failure_status()
    {
        var screenshot = new FakeScreenshotService
        {
            LongResult = new LongScreenshotResult(LongScreenshotEndReason.Cancelled, null, 1, 0, 0)
        };
        var viewModel = CreateViewModel(screenshotService: screenshot);

        await viewModel.CaptureLongScreenshotAsync();
        Assert.Contains("已取消", viewModel.ScreenshotStatusText);

        screenshot.LongResult = new LongScreenshotResult(LongScreenshotEndReason.Failed, null, 1, 0, 0);
        await viewModel.CaptureLongScreenshotAsync();
        Assert.Contains("失败", viewModel.ScreenshotStatusText);
    }

    [Fact]
    public void Privacy_sensitive_suppression_defaults_on_and_loads_saved_values()
    {
        var defaults = CreateViewModel(settings: new FakeSettingsService());
        Assert.True(defaults.PrivacySuppressSensitive);
        Assert.True(defaults.PrivacySuppressPasswordFields);

        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.PrivacySuppressSensitive] = false;
        settings.Values[SettingKeys.PrivacySuppressPasswordFields] = true;
        var viewModel = CreateViewModel(settings: settings);
        Assert.False(viewModel.PrivacySuppressSensitive);
        Assert.True(viewModel.PrivacySuppressPasswordFields);
    }

    [Fact]
    public async Task Privacy_sensitive_suppression_toggles_persist_settings()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.PrivacySuppressSensitive = false;
        viewModel.PrivacySuppressPasswordFields = false;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.PrivacySuppressSensitive, out var suppressSensitive) &&
            Equals(suppressSensitive, false) &&
            settings.Values.TryGetValue(SettingKeys.PrivacySuppressPasswordFields, out var suppressPasswordFields) &&
            Equals(suppressPasswordFields, false));
    }

    [Fact]
    public void Gesture_action_quick_commands_set_new_and_selected_actions()
    {
        var viewModel = CreateViewModel();

        viewModel.SetNewGestureActionCommand.Execute("SearchSelectedTextWithBaidu");
        viewModel.SetSelectedGestureActionCommand.Execute("SearchSelectedTextWithGoogle");

        Assert.Equal(BuiltInGestureAction.SearchSelectedTextWithBaidu, viewModel.NewGestureAction);
        Assert.Equal(BuiltInGestureAction.SearchSelectedTextWithGoogle, viewModel.SelectedGestureBindingCard!.SelectedAction);
    }

    [Fact]
    public void Gesture_binding_cards_are_created_for_supported_patterns()
    {
        var viewModel = CreateViewModel();

        Assert.True(viewModel.GestureBindingCards.Count >= 20);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "U" && card.SelectedAction == BuiltInGestureAction.Copy);
        var downCard = Assert.Single(viewModel.GestureBindingCards, card => card.Pattern == "D");
        Assert.Equal(BuiltInGestureAction.SmartPaste, downCard.SelectedAction);
        Assert.Equal("智能粘贴", downCard.ActionName);
        Assert.Contains("智能粘贴", downCard.ActionSummaryText, StringComparison.Ordinal);
        Assert.Contains("画手势时再点一下左键，会执行增强动作", downCard.InstructionText, StringComparison.Ordinal);
        Assert.Contains("左键增强", downCard.InstructionText, StringComparison.Ordinal);
        Assert.Contains(downCard.ActionOptions, option => option.Action == BuiltInGestureAction.Paste && option.Name == "粘贴");
        Assert.Contains(downCard.ActionOptions, option =>
            option.Action == BuiltInGestureAction.SmartPaste &&
            option.DisplayName.Contains("智能粘贴", StringComparison.Ordinal) &&
            option.DisplayName.Contains("保留原格式", StringComparison.Ordinal));
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "DL" && card.SelectedAction == BuiltInGestureAction.PasteAndEnter);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "R+L" && card.SelectedAction == BuiltInGestureAction.PasteAndEnter);
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "DL");
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "R+L");
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "DR" && card.SelectedAction == BuiltInGestureAction.NewTab);
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "UR" && card.SelectedAction == BuiltInGestureAction.SearchSelectedTextWithGoogle);
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "UL" && card.SelectedAction == BuiltInGestureAction.SearchSelectedTextWithBaidu);
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "R+L" && card.ShortDirectionText == "R+L");
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "DL" && card.ActionSummaryText.Contains("粘贴并回车", StringComparison.Ordinal));
        Assert.Contains(viewModel.AdvancedGestureBindingCards, card => card.Pattern == "URD" && card.SelectedAction == BuiltInGestureAction.None);
        Assert.Contains(viewModel.AdvancedGestureBindingCards, card => card.Pattern == "RDL" && card.SelectedAction == BuiltInGestureAction.None);
    }

    [Fact]
    public void Gesture_binding_cards_show_primary_and_left_button_modifier_actions()
    {
        var viewModel = CreateViewModel();

        var downCard = Assert.Single(viewModel.GestureBindingCards, card => card.Pattern == "D");
        Assert.Equal("普通动作", downCard.PrimaryActionLabel);
        Assert.Equal("智能粘贴", downCard.PrimaryActionValueText);
        Assert.Equal("点左键增强", downCard.LeftButtonModifierLabel);
        Assert.Equal("智能粘贴 / 干净粘贴", downCard.LeftButtonModifierValueText);
        Assert.True(downCard.HasLeftButtonModifierAction);
        Assert.Equal("点左键增强：智能粘贴 / 干净粘贴", downCard.LeftButtonModifierBadgeText);

        var upCard = Assert.Single(viewModel.GestureBindingCards, card => card.Pattern == "U");
        Assert.Equal("全选", upCard.LeftButtonModifierValueText);
        Assert.True(upCard.HasLeftButtonModifierAction);

        var noModifierCard = Assert.Single(viewModel.GestureBindingCards, card => card.Pattern == "DL");
        Assert.Equal("暂无增强动作", noModifierCard.LeftButtonModifierValueText);
        Assert.False(noModifierCard.HasLeftButtonModifierAction);
        Assert.Equal("点左键增强：暂无增强动作", noModifierCard.LeftButtonModifierBadgeText);
    }

    [Fact]
    public async Task SmartPaste_setting_defaults_on_and_saves_changes()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        Assert.True(viewModel.IsSmartPasteEnabled);

        viewModel.IsSmartPasteEnabled = false;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.SmartPasteEnabled, out var value) &&
            Equals(value, false));
    }

    [Fact]
    public void SmartPaste_setting_reads_saved_value()
    {
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.SmartPasteEnabled] = false;

        var viewModel = CreateViewModel(settings: settings);

        Assert.False(viewModel.IsSmartPasteEnabled);
    }

    [Fact]
    public void Gesture_action_options_render_as_readable_text()
    {
        var viewModel = CreateViewModel();
        var option = viewModel.GestureActionOptions.Single(item => item.Action == BuiltInGestureAction.StartMenu);

        Assert.Equal(option.DisplayName, option.ToString());
        Assert.DoesNotContain(nameof(GestureActionOptionViewModel), option.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(viewModel.GestureActionOptions, item => item.Action == BuiltInGestureAction.LeftMouseClick);
        Assert.DoesNotContain(viewModel.GestureActionOptions, item => item.Action == BuiltInGestureAction.RightMouseClick);
    }

    [Fact]
    public void Gesture_trigger_modes_show_only_global_trigger_choices_without_left_button_trigger()
    {
        var viewModel = CreateViewModel();

        Assert.Contains(viewModel.GestureTriggerModes, mode => mode.Name == "鼠标右键" && mode.IsEnabled && mode.Status == "默认推荐");
        Assert.Contains(viewModel.GestureTriggerModes, mode => mode.Name == "鼠标中键" && mode.Status == "可选");
        Assert.Contains(viewModel.GestureTriggerModes, mode => mode.Name == "鼠标侧键 1" && mode.Status == "可选");
        Assert.Contains(viewModel.GestureTriggerModes, mode => mode.Name == "鼠标侧键 2" && mode.Status == "可选");
        Assert.Contains(viewModel.GestureTriggerModes, mode => mode.Name == "屏幕边缘 + 鼠标滑动" && mode.Status == "可选");
        Assert.Equal(5, viewModel.GestureTriggerModes.Count);
        Assert.DoesNotContain(viewModel.GestureTriggerModes, mode => mode.Name.Contains("左键", StringComparison.Ordinal));
        Assert.Equal(BuiltInGestureAction.PasteAndEnter, viewModel.EdgeTriggerSlideBottomAction);
    }


    [Fact]
    public async Task Gesture_trigger_summary_reflects_enabled_optional_triggers()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        Assert.Equal("当前启用：鼠标右键", viewModel.EnabledGestureTriggerSummary);

        viewModel.GestureMiddleButtonEnabled = true;
        viewModel.GestureXButton1Enabled = true;
        viewModel.EdgeTriggerEnabled = true;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.GestureTriggerMiddleButtonEnabled, out var middle) && Equals(middle, true) &&
            settings.Values.TryGetValue(SettingKeys.GestureTriggerXButton1Enabled, out var x1) && Equals(x1, true) &&
            settings.Values.TryGetValue(SettingKeys.EdgeTriggerEnabled, out var edge) && Equals(edge, true));

        Assert.Equal("当前启用：鼠标右键 + 鼠标中键 + 鼠标侧键 1 + 屏幕边缘", viewModel.EnabledGestureTriggerSummary);
    }
    [Fact]
    public void Custom_gesture_direction_buttons_build_pattern_preview()
    {
        var viewModel = CreateViewModel();

        viewModel.AppendGestureDirectionCommand.Execute("D");
        viewModel.AppendGestureDirectionCommand.Execute("R");

        Assert.Equal("DR", viewModel.NewGesturePattern);
        Assert.Equal("↓→", viewModel.NewGestureDirectionPreview);

        viewModel.RemoveLastGestureDirectionCommand.Execute(null);

        Assert.Equal("D", viewModel.NewGesturePattern);
        Assert.Equal("↓", viewModel.NewGestureDirectionPreview);

        viewModel.ClearNewGesturePatternCommand.Execute(null);

        Assert.Equal("", viewModel.NewGesturePattern);
        Assert.Equal("点击方向按钮设计手势", viewModel.NewGestureDirectionPreview);
    }


    [Fact]
    public void Custom_gesture_template_sets_pattern_and_action_together()
    {
        var viewModel = CreateViewModel();

        viewModel.SetNewGestureTemplateCommand.Execute("RDU|SearchSelectedTextWithGoogle");

        Assert.Equal("RDU", viewModel.NewGesturePattern);
        Assert.Equal(BuiltInGestureAction.SearchSelectedTextWithGoogle, viewModel.NewGestureAction);
    }
    [Fact]
    public void Custom_gesture_template_buttons_set_complex_pattern()
    {
        var viewModel = CreateViewModel();

        viewModel.SetNewGesturePatternCommand.Execute("URD");

        Assert.Equal("URD", viewModel.NewGesturePattern);
        Assert.Equal("↑→↓", viewModel.NewGestureDirectionPreview);
        Assert.Equal("确认添加到手势列表", viewModel.NewGestureAddButtonText);
    }

    [Fact]
    public void Recording_custom_gesture_sets_recognized_pattern()
    {
        var viewModel = CreateViewModel();
        var now = DateTimeOffset.UtcNow;

        viewModel.SetNewGesturePatternFromRecordedPoints(
        [
            new GesturePoint(0, 0, now),
            new GesturePoint(60, 0, now.AddMilliseconds(80)),
            new GesturePoint(60, 60, now.AddMilliseconds(160)),
            new GesturePoint(0, 60, now.AddMilliseconds(240))
        ]);

        Assert.Equal("RDL", viewModel.NewGesturePattern);
        Assert.Contains("识别为", viewModel.RecordGestureStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void Recording_short_custom_gesture_keeps_existing_pattern_and_shows_hint()
    {
        var viewModel = CreateViewModel();
        viewModel.NewGesturePattern = "DR";
        var now = DateTimeOffset.UtcNow;

        viewModel.SetNewGesturePatternFromRecordedPoints(
        [
            new GesturePoint(0, 0, now),
            new GesturePoint(2, 2, now.AddMilliseconds(50))
        ]);

        Assert.Equal("DR", viewModel.NewGesturePattern);
        Assert.Equal("没识别出来，画得稍微长一点。", viewModel.RecordGestureStatusText);
    }

    [Fact]
    public async Task Changing_gesture_binding_saves_custom_preset()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);
        var upCard = viewModel.GestureBindingCards.Single(card => card.Pattern == "U");

        upCard.SelectedAction = BuiltInGestureAction.OpenClipboardOverlay;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.GesturePreset, out var preset) && Equals(preset, GesturePreset.Custom) &&
            settings.Values.TryGetValue(SettingKeys.GestureCustomBindingsJson, out var json) &&
            json is string text && text.Contains("\"U\"", StringComparison.Ordinal));
        Assert.Equal(GesturePreset.Custom, viewModel.SelectedGesturePresetOption?.Value);
    }

    [Fact]
    public async Task Adding_custom_gesture_pattern_requires_second_confirm_click_before_saving()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.NewGesturePattern = "urdl";
        viewModel.NewGestureAction = BuiltInGestureAction.Enter;

        viewModel.AddCustomGestureBindingCommand.Execute(null);

        Assert.DoesNotContain(viewModel.GestureBindingCards, card => card.Pattern == "URDL");
        Assert.False(settings.Values.ContainsKey(SettingKeys.GestureCustomBindingsJson));
        Assert.Contains("确认添加", viewModel.NewGestureAddButtonText, StringComparison.Ordinal);

        viewModel.AddCustomGestureBindingCommand.Execute(null);

        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "URDL" && card.SelectedAction == BuiltInGestureAction.Enter);
        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.GestureCustomBindingsJson, out var json) &&
            json is string text && text.Contains("\"URDL\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Selecting_gesture_binding_updates_editor_card()
    {
        var viewModel = CreateViewModel();
        var card = viewModel.GestureBindingCards.Single(item => item.Pattern == "DR");

        viewModel.SelectedGestureBindingCard = card;

        Assert.Same(card, viewModel.SelectedGestureBindingCard);
        Assert.True(viewModel.HasSelectedGestureBinding);
        Assert.Equal("DR", viewModel.SelectedGestureBindingPattern);
        Assert.Equal(card.ActionName, viewModel.SelectedGestureBindingActionName);
    }

    [Fact]
    public void Gesture_binding_selection_key_ignores_empty_values_from_other_lists()
    {
        var viewModel = CreateViewModel();
        var card = viewModel.GestureBindingCards.Single(item => item.Pattern == "DR");

        viewModel.SelectedGestureBindingSelectionKey = card.Pattern;
        viewModel.SelectedGestureBindingSelectionKey = "";

        Assert.Same(card, viewModel.SelectedGestureBindingCard);
        Assert.Equal("DR", viewModel.SelectedGestureBindingSelectionKey);
    }

    [Fact]
    public void Select_gesture_binding_command_selects_visible_gesture_card()
    {
        var viewModel = CreateViewModel();

        viewModel.SelectGestureBindingCommand.Execute("DL");

        Assert.Equal("DL", viewModel.SelectedGestureBindingCard?.Pattern);
        Assert.Equal("DL", viewModel.SelectedGestureBindingSelectionKey);
        Assert.Contains("粘贴并回车", viewModel.SelectedGestureBindingActionName, StringComparison.Ordinal);
        Assert.True(viewModel.SelectedGestureBindingCard!.IsSelected);
        Assert.DoesNotContain(viewModel.GestureBindingCards.Where(card => card.Pattern != "DL"), card => card.IsSelected);
    }

    [Fact]
    public async Task Deleting_selected_gesture_binding_selects_next_card()
    {
        var settings = new FakeSettingsService();
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(settings: settings, confirmation: confirmation);
        var card = viewModel.GestureBindingCards.Single(item => item.Pattern == "DL");
        var index = viewModel.GestureBindingCards.IndexOf(card);
        var expectedNext = viewModel.GestureBindingCards[index + 1];

        viewModel.SelectedGestureBindingCard = card;
        await viewModel.DeleteSelectedGestureBindingAsync();

        Assert.DoesNotContain(viewModel.GestureBindingCards, item => item.Pattern == "DL");
        Assert.Same(expectedNext, viewModel.SelectedGestureBindingCard);
        Assert.True(viewModel.SelectedGestureBindingCard!.IsSelected);
        Assert.Contains(confirmation.Prompts, prompt => prompt.Title.Contains("删除", StringComparison.Ordinal));
        var prompt = Assert.Single(confirmation.Prompts);
        Assert.Contains("手势：下左划（DL）", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("方向：↓←", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("当前动作：粘贴并回车", prompt.Message, StringComparison.Ordinal);
        Assert.Contains("删除后，这个手势不会再触发任何动作。", prompt.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_last_selected_gesture_binding_selects_previous_card()
    {
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(confirmation: confirmation);
        var card = viewModel.GestureBindingCards.Last();
        var expectedPrevious = viewModel.GestureBindingCards[^2];

        viewModel.SelectedGestureBindingCard = card;
        await viewModel.DeleteSelectedGestureBindingAsync();

        Assert.DoesNotContain(viewModel.GestureBindingCards, item => item.Pattern == card.Pattern);
        Assert.Same(expectedPrevious, viewModel.SelectedGestureBindingCard);
    }

    [Fact]
    public async Task Deleting_selected_gesture_binding_does_not_delete_when_user_cancels()
    {
        var settings = new FakeSettingsService();
        var confirmation = new FakeConfirmationService { Result = false };
        var viewModel = CreateViewModel(settings: settings, confirmation: confirmation);
        var card = viewModel.GestureBindingCards.Single(item => item.Pattern == "DL");

        viewModel.SelectedGestureBindingCard = card;
        await viewModel.DeleteSelectedGestureBindingAsync();

        Assert.Contains(viewModel.GestureBindingCards, item => item.Pattern == "DL");
        Assert.Same(card, viewModel.SelectedGestureBindingCard);
        Assert.True(card.IsSelected);
        Assert.False(settings.Values.ContainsKey(SettingKeys.GestureCustomBindingsJson));
        Assert.Contains(confirmation.Prompts, prompt => prompt.Title.Contains("删除", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_all_gesture_bindings_clears_selection_and_shows_empty_state()
    {
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(confirmation: confirmation);

        foreach (var card in viewModel.GestureBindingCards.ToArray())
        {
            viewModel.SelectedGestureBindingCard = card;
            await viewModel.DeleteSelectedGestureBindingAsync();
        }

        Assert.Empty(viewModel.GestureBindingCards);
        Assert.Null(viewModel.SelectedGestureBindingCard);
        Assert.False(viewModel.HasSelectedGestureBinding);
        Assert.Equal("还没有自定义手势。你可以先使用推荐配置，也可以添加一个自己的手势。", viewModel.GestureBindingEmptyStateText);
        Assert.Equal("还没有选中手势。请先从上方卡片选择一个手势，再更换动作或删除。", viewModel.SelectedGestureBindingEmptyText);
    }

    [Fact]
    public async Task Deleting_gesture_binding_saves_custom_preset()
    {
        var settings = new FakeSettingsService();
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(settings: settings, confirmation: confirmation);
        var card = viewModel.GestureBindingCards.Single(item => item.Pattern == "DL");

        card.DeleteCommand.Execute(null);

        Assert.DoesNotContain(viewModel.GestureBindingCards, item => item.Pattern == "DL");
        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.GestureCustomBindingsJson, out var json) &&
            json is string text && !text.Contains("\"DL\"", StringComparison.Ordinal));
        Assert.Equal(GesturePreset.Custom, viewModel.SelectedGesturePresetOption?.Value);
        Assert.Contains(confirmation.Prompts, prompt => prompt.Title.Contains("删除", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Applying_recommended_gestures_adds_only_missing_bindings_and_keeps_existing_custom()
    {
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.GesturePreset] = GesturePreset.Custom;
        var provider = new GestureClip.Features.Gestures.GesturePresetProvider();
        provider.UpdateCustomBindings(new Dictionary<string, BuiltInGestureAction>(StringComparer.Ordinal)
        {
            ["URDL"] = BuiltInGestureAction.Enter,
            ["U"] = BuiltInGestureAction.Copy
        });
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(settings: settings, confirmation: confirmation, gesturePresetProvider: provider);

        viewModel.ApplyRecommendedGestureBindingsCommand.Execute(null);

        await WaitForAsync(() => viewModel.RecommendedGestureStatusText.Contains("已添加 2 个", StringComparison.Ordinal));
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "URDL" && card.SelectedAction == BuiltInGestureAction.Enter);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "U" && card.SelectedAction == BuiltInGestureAction.Copy);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "D" && card.SelectedAction == BuiltInGestureAction.SmartPaste);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "LR" && card.SelectedAction == BuiltInGestureAction.Copy);
        Assert.Contains("已跳过 1 个已存在手势", viewModel.RecommendedGestureStatusText, StringComparison.Ordinal);
        Assert.Contains(confirmation.Prompts, prompt => prompt.Message.Contains("已有的自定义手势不会被删除", StringComparison.Ordinal));
        Assert.True(settings.Values.TryGetValue(SettingKeys.GestureCustomBindingsJson, out var json));
        var text = Assert.IsType<string>(json);
        Assert.Contains("\"URDL\"", text, StringComparison.Ordinal);
        Assert.Contains("\"D\"", text, StringComparison.Ordinal);
        Assert.Contains("\"LR\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Applying_recommended_gestures_does_not_overwrite_when_all_recommendations_exist()
    {
        var settings = new FakeSettingsService();
        var confirmation = new FakeConfirmationService { Result = true };
        var viewModel = CreateViewModel(settings: settings, confirmation: confirmation);
        var upCard = viewModel.GestureBindingCards.Single(card => card.Pattern == "U");

        viewModel.ApplyRecommendedGestureBindingsCommand.Execute(null);

        await WaitForAsync(() => viewModel.RecommendedGestureStatusText.Contains("已经都在列表里", StringComparison.Ordinal));
        Assert.Equal(BuiltInGestureAction.Copy, upCard.SelectedAction);
        Assert.False(settings.Values.ContainsKey(SettingKeys.GestureCustomBindingsJson));
    }

    [Fact]
    public async Task Applying_recommended_gestures_does_not_change_bindings_when_user_cancels()
    {
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.GesturePreset] = GesturePreset.Custom;
        var provider = new GestureClip.Features.Gestures.GesturePresetProvider();
        provider.UpdateCustomBindings(new Dictionary<string, BuiltInGestureAction>(StringComparer.Ordinal)
        {
            ["URDL"] = BuiltInGestureAction.Enter
        });
        var confirmation = new FakeConfirmationService { Result = false };
        var viewModel = CreateViewModel(settings: settings, confirmation: confirmation, gesturePresetProvider: provider);

        viewModel.ApplyRecommendedGestureBindingsCommand.Execute(null);

        await WaitForAsync(() => viewModel.RecommendedGestureStatusText.Contains("已取消", StringComparison.Ordinal));
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "URDL" && card.SelectedAction == BuiltInGestureAction.Enter);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "U" && card.SelectedAction == BuiltInGestureAction.None);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "D" && card.SelectedAction == BuiltInGestureAction.None);
        Assert.Contains(viewModel.GestureBindingCards, card => card.Pattern == "LR" && card.SelectedAction == BuiltInGestureAction.None);
        Assert.False(settings.Values.ContainsKey(SettingKeys.GestureCustomBindingsJson));
    }

    [Fact]
    public void Recommended_down_gesture_uses_smart_paste_and_plain_paste_still_exists()
    {
        var viewModel = CreateViewModel();

        Assert.Contains(viewModel.RecommendedGestureBindings, item =>
            item.Pattern == "D" &&
            item.Action == BuiltInGestureAction.SmartPaste &&
            item.ActionName == "智能粘贴" &&
            item.InstructionText.Contains("默认保留原格式", StringComparison.Ordinal));
        Assert.Contains(viewModel.GestureActionOptions, item => item.Action == BuiltInGestureAction.Paste);
    }

    [Fact]
    public async Task Changing_gesture_stroke_color_saves_setting()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.SelectedGestureStrokeColorOption = viewModel.GestureStrokeColorOptions.Single(option => option.Color == "#6EE7D8");

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.GestureStrokeColor, out var color) &&
            Equals(color, "#6EE7D8"));
    }

    [Fact]
    public async Task Changing_extra_gesture_trigger_toggles_saves_settings()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.GestureMiddleButtonEnabled = false;
        viewModel.GestureXButton1Enabled = false;
        viewModel.GestureXButton2Enabled = false;
        viewModel.GestureLeftButtonEnabled = true;
        viewModel.GestureMiddleButtonEnabled = true;
        viewModel.GestureXButton1Enabled = true;
        viewModel.GestureXButton2Enabled = true;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.GestureTriggerLeftButtonEnabled, out var left) && Equals(left, true) &&
            settings.Values.TryGetValue(SettingKeys.GestureTriggerMiddleButtonEnabled, out var middle) && Equals(middle, true) &&
            settings.Values.TryGetValue(SettingKeys.GestureTriggerXButton1Enabled, out var x1) && Equals(x1, true) &&
            settings.Values.TryGetValue(SettingKeys.GestureTriggerXButton2Enabled, out var x2) && Equals(x2, true));
    }

    [Fact]
    public async Task Changing_edge_trigger_settings_saves_settings_and_starts_service()
    {
        var settings = new FakeSettingsService();
        var edge = new FakeEdgeTriggerService();
        var viewModel = CreateViewModel(settings: settings, edgeTriggerService: edge);

        viewModel.EdgeTriggerEnabled = false;
        viewModel.EdgeTriggerEnabled = true;
        viewModel.EdgeTriggerTopLeftAction = BuiltInGestureAction.ShowDesktop;
        viewModel.EdgeTriggerBottomRightAction = BuiltInGestureAction.StartMenu;

        await WaitForAsync(() =>
            edge.StartCount == 1 &&
            settings.Values.TryGetValue(SettingKeys.EdgeTriggerEnabled, out var enabled) && Equals(enabled, true) &&
            settings.Values.TryGetValue(SettingKeys.EdgeTriggerTopLeftAction, out var topLeft) && Equals(topLeft, BuiltInGestureAction.ShowDesktop) &&
            settings.Values.TryGetValue(SettingKeys.EdgeTriggerBottomRightAction, out var bottomRight) && Equals(bottomRight, BuiltInGestureAction.StartMenu));
    }

    [Fact]
    public async Task Changing_workstation_dashboard_settings_saves_settings()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.WorkstationEnabled = false;
        viewModel.WorkstationMonthlySalary = 18000m;
        viewModel.WorkstationWorkStartTime = "09:30";
        viewModel.WorkstationWorkEndTime = "18:30";
        viewModel.WorkstationLunchStartTime = "12:10";
        viewModel.WorkstationLunchEndTime = "13:20";
        viewModel.WorkstationWorkdays = "1,2,3,4";
        viewModel.WorkstationPayday = 8;
        viewModel.WorkstationShowFishingValue = false;
        viewModel.WorkstationShowOffWorkCountdown = false;
        viewModel.WorkstationDailyReportEnabled = true;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.WorkstationEnabled, out var enabled) && Equals(enabled, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationMonthlySalary, out var salary) && Equals(salary, 18000m) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationWorkStartTime, out var start) && Equals(start, "09:30") &&
            settings.Values.TryGetValue(SettingKeys.WorkstationWorkEndTime, out var end) && Equals(end, "18:30") &&
            settings.Values.TryGetValue(SettingKeys.WorkstationLunchStartTime, out var lunchStart) && Equals(lunchStart, "12:10") &&
            settings.Values.TryGetValue(SettingKeys.WorkstationLunchEndTime, out var lunchEnd) && Equals(lunchEnd, "13:20") &&
            settings.Values.TryGetValue(SettingKeys.WorkstationWorkdays, out var workdays) && Equals(workdays, "1,2,3,4") &&
            settings.Values.TryGetValue(SettingKeys.WorkstationPayday, out var payday) && Equals(payday, 8) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationShowFishingValue, out var showFishing) && Equals(showFishing, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationShowOffWorkCountdown, out var showCountdown) && Equals(showCountdown, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationDailyReportEnabled, out var dailyReport) && Equals(dailyReport, true));
    }

    [Fact]
    public async Task Adding_custom_gesture_refreshes_visible_primary_list_and_selects_added_card()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.NewGesturePattern = "RDLU";
        viewModel.NewGestureAction = BuiltInGestureAction.SearchSelectedTextWithGoogle;

        viewModel.AddCustomGestureBindingCommand.Execute(null);

        viewModel.AddCustomGestureBindingCommand.Execute(null);

        await WaitForAsync(() => viewModel.PrimaryGestureBindingCards.Any(card => card.Pattern == "RDLU"));
        Assert.Equal("RDLU", viewModel.SelectedGestureBindingCard?.Pattern);
        Assert.Contains(viewModel.PrimaryGestureBindingCards, card => card.Pattern == "RDLU" && card.SelectedAction == BuiltInGestureAction.SearchSelectedTextWithGoogle);
    }

    [Fact]
    public void Recording_custom_gesture_uses_designer_threshold_not_global_runtime_threshold()
    {
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.GestureTriggerThreshold] = 120;
        var viewModel = CreateViewModel(settings: settings);
        var now = DateTimeOffset.UtcNow;

        viewModel.SetNewGesturePatternFromRecordedPoints(
        [
            new GesturePoint(0, 0, now),
            new GesturePoint(36, 0, now.AddMilliseconds(80)),
            new GesturePoint(36, 36, now.AddMilliseconds(160))
        ]);

        Assert.Equal("RD", viewModel.NewGesturePattern);
        Assert.Contains("识别为", viewModel.RecordGestureStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void Recording_custom_gesture_smooths_noisy_rectangle_path()
    {
        var viewModel = CreateViewModel();
        var now = DateTimeOffset.UtcNow;

        viewModel.SetNewGesturePatternFromRecordedPoints(
        [
            new GesturePoint(20, 30, now),
            new GesturePoint(70, 30, now.AddMilliseconds(40)),
            new GesturePoint(125, 31, now.AddMilliseconds(80)),
            new GesturePoint(126, 64, now.AddMilliseconds(120)),
            new GesturePoint(125, 96, now.AddMilliseconds(160)),
            new GesturePoint(82, 97, now.AddMilliseconds(200)),
            new GesturePoint(34, 96, now.AddMilliseconds(240)),
        ]);

        Assert.Equal("RDL", viewModel.NewGesturePattern);
        Assert.Contains("识别为", viewModel.RecordGestureStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changing_overwork_reminder_settings_saves_clamped_values()
    {
        var settings = new FakeSettingsService();
        var viewModel = CreateViewModel(settings: settings);

        viewModel.WorkstationEnableOverworkReminder = false;
        viewModel.WorkstationOverworkReminderIntervalMinutes = 10;
        viewModel.WorkstationOverworkHighRiskAfterHours = 20;
        viewModel.WorkstationEnableHudTimeColor = false;
        viewModel.WorkstationEnableStrongOverworkWarning = true;
        viewModel.WorkstationOverworkReminderCanSnooze = false;
        viewModel.WorkstationOverworkSnoozeMinutes = 1;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.WorkstationEnableOverworkReminder, out var enabled) && Equals(enabled, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationOverworkReminderIntervalMinutes, out var interval) && Equals(interval, 30) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationOverworkHighRiskAfterHours, out var highRisk) && Equals(highRisk, 12d) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationEnableHudTimeColor, out var hudColor) && Equals(hudColor, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationEnableStrongOverworkWarning, out var strong) && Equals(strong, true) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationOverworkReminderCanSnooze, out var canSnooze) && Equals(canSnooze, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkstationOverworkSnoozeMinutes, out var snooze) && Equals(snooze, 5));
    }

    [Fact]
    public void Overwork_reminder_preview_uses_plain_local_text()
    {
        var viewModel = CreateViewModel();

        Assert.Contains("当前阶段", viewModel.OverworkPreviewStageText);
        Assert.Contains("HUD 颜色", viewModel.OverworkPreviewHudColorText);
        Assert.Contains("下次提醒", viewModel.OverworkPreviewNextReminderText);
        Assert.Contains("今日连续工作", viewModel.OverworkPreviewWorkedText);
    }

    [Fact]
    public void Edge_trigger_defaults_are_responsive()
    {
        var viewModel = CreateViewModel();

        Assert.Equal(160, viewModel.EdgeTriggerDwellMs);
        Assert.Equal(450, viewModel.EdgeTriggerCooldownMs);
        Assert.Equal(56, viewModel.EdgeTriggerSlideThreshold);
    }

    [Fact]
    public async Task Worker_level_settings_are_visible_and_saved()
    {
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.WorkerLevelShowLevelUpPopup] = true;
        settings.Values[SettingKeys.WorkerLevelShowLevelInHud] = true;
        settings.Values[SettingKeys.HudFunTextEnabled] = true;
        settings.Values[SettingKeys.HudStatusLevelEnabled] = true;
        var worker = new FakeWorkerLevelService();
        var viewModel = CreateViewModel(settings: settings, workerLevel: worker);

        await WaitForAsync(() => viewModel.WorkerLevelText.Contains("Lv.3", StringComparison.Ordinal));
        viewModel.WorkerLevelShowLevelUpPopup = false;
        viewModel.WorkerLevelShowLevelInHud = false;
        viewModel.HudFunTextEnabled = false;
        viewModel.HudStatusLevelEnabled = false;

        await WaitForAsync(() =>
            settings.Values.TryGetValue(SettingKeys.WorkerLevelShowLevelUpPopup, out var popup) && Equals(popup, false) &&
            settings.Values.TryGetValue(SettingKeys.WorkerLevelShowLevelInHud, out var level) && Equals(level, false) &&
            settings.Values.TryGetValue(SettingKeys.HudFunTextEnabled, out var fun) && Equals(fun, false) &&
            settings.Values.TryGetValue(SettingKeys.HudStatusLevelEnabled, out var status) && Equals(status, false));
        Assert.Equal("XP 128 / 250", viewModel.WorkerXpText);
    }

    [Fact]
    public void Workstation_preview_updates_from_salary_and_payday_settings()
    {
        var viewModel = CreateViewModel();

        viewModel.WorkstationMonthlySalary = 21750m;
        viewModel.WorkstationPayday = 20;

        Assert.Contains("今天已赚", viewModel.WorkstationPreviewTodayEarnedText);
        Assert.Contains("¥", viewModel.WorkstationPreviewTodayEarnedText);
        Assert.Contains("距离下班", viewModel.WorkstationPreviewOffWorkText);
        Assert.Contains("发薪", viewModel.WorkstationPreviewPaydayText);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.WorkstationPreviewStatusText));
    }

    [Fact]
    public void Workstation_template_command_fills_plain_work_rules()
    {
        var viewModel = CreateViewModel();
        var template = viewModel.WorkstationTemplateOptions.Single(item => item.Name == "标准双休 09:00-18:00");

        viewModel.ApplyWorkstationTemplateCommand.Execute(template);

        Assert.Equal("09:00", viewModel.WorkstationWorkStartTime);
        Assert.Equal("18:00", viewModel.WorkstationWorkEndTime);
        Assert.Equal("12:00", viewModel.WorkstationLunchStartTime);
        Assert.Equal("13:00", viewModel.WorkstationLunchEndTime);
        Assert.Equal("1,2,3,4,5", viewModel.WorkstationWorkdays);
    }
    [Fact]
    public async Task Maintenance_load_reads_clipboard_history_off_constructing_thread()
    {
        var clipboardService = new FakeClipboardService();
        var constructingThreadId = Environment.CurrentManagedThreadId;
        var viewModel = CreateViewModel(clipboardService: clipboardService);

        await WaitForAsync(() => clipboardService.GetAllThreadId is not null);

        Assert.NotEqual(constructingThreadId, clipboardService.GetAllThreadId);
        Assert.NotNull(viewModel.SnippetLibraryStatusText);
    }

    [Fact]
    public async Task Construct_loads_settings_data_off_constructing_thread()
    {
        var constructingThreadId = Environment.CurrentManagedThreadId;
        var workerLevel = new FakeWorkerLevelService();
        var repository = new FakeClipboardRepository();
        var blacklist = new FakeAppBlacklistService();
        var smartPaste = new FakeAppSmartPasteRuleService();
        var diagnostics = new FakeDiagnosticsService();
        CreateViewModel(
            workerLevel: workerLevel,
            repository: repository,
            blacklistService: blacklist,
            smartPasteRuleService: smartPaste,
            diagnosticsService: diagnostics);

        // Check synchronously right after construction: work must not have run on the constructing
        // thread. Do not compare after awaiting, because the test thread itself is a pool thread and
        // may be reused to run the queued work after it yields.
        int?[] idsAtConstruction =
        [
            workerLevel.SnapshotThreadId,
            repository.CountThreadId,
            blacklist.GetAllThreadId,
            smartPaste.GetAllThreadId,
            diagnostics.SnapshotThreadId
        ];
        Assert.DoesNotContain(constructingThreadId, idsAtConstruction.Where(id => id.HasValue).Select(id => id!.Value));

        await WaitForAsync(() =>
            workerLevel.SnapshotThreadId is not null &&
            repository.CountThreadId is not null &&
            blacklist.GetAllThreadId is not null &&
            smartPaste.GetAllThreadId is not null &&
            diagnostics.SnapshotThreadId is not null);
    }

    [Fact]
    public async Task Maintenance_commands_are_mutually_exclusive_and_busy_flag_resets()
    {
        var gate = new TaskCompletionSource<DatabaseMaintenanceResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var database = new FakeDatabaseMaintenanceService { CheckpointStarted = started, CheckpointHandler = gate.Task };
        var backup = new FakeClipboardBackupService();
        var viewModel = CreateViewModel(clipboardBackup: backup, databaseMaintenance: database);
        await WaitForAsync(() => database.SnapshotCalls >= 1);

        viewModel.CheckpointDatabaseCommand.Execute(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(viewModel.IsMaintenanceBusy);
        Assert.False(viewModel.IsMaintenanceIdle);
        Assert.Equal("正在执行 WAL 检查点…", viewModel.DatabaseStatusText);

        viewModel.RunAutoBackupNowCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(0, backup.AutoBackupCalls);
        Assert.True(viewModel.IsMaintenanceBusy);

        gate.SetResult(new DatabaseMaintenanceResult("checkpoint", 1024, 1024, 0, 0, 0, 0, "WAL 检查点完成。"));
        await WaitForAsync(() => !viewModel.IsMaintenanceBusy && viewModel.DatabaseStatusText.Contains("WAL 检查点完成"));

        Assert.True(viewModel.IsMaintenanceIdle);
        viewModel.RunAutoBackupNowCommand.Execute(null);
        await WaitForAsync(() => backup.AutoBackupCalls == 1 && !viewModel.IsMaintenanceBusy);
    }

    [Fact]
    public async Task Vacuum_cancelled_confirmation_leaves_busy_gate_idle()
    {
        var confirmation = new FakeConfirmationService { Result = false };
        var database = new FakeDatabaseMaintenanceService();
        var viewModel = CreateViewModel(confirmation: confirmation, databaseMaintenance: database);
        await WaitForAsync(() => database.SnapshotCalls >= 1);

        viewModel.VacuumDatabaseCommand.Execute(null);
        await WaitForAsync(() => viewModel.DatabaseStatusText.Contains("已取消数据库整理"));

        Assert.False(viewModel.IsMaintenanceBusy);
        Assert.True(viewModel.IsMaintenanceIdle);
        Assert.Equal(0, database.VacuumCalls);
    }

    [Fact]
    public async Task Database_maintenance_failures_show_actionable_corrupt_message_with_path()
    {
        var failure = new SqliteException("file is not a database", 26);
        var database = new FakeDatabaseMaintenanceService { SnapshotException = failure };
        var viewModel = CreateViewModel(databaseMaintenance: database);

        await WaitForAsync(() => viewModel.DatabaseSummaryText.Contains("已损坏"));
        Assert.Contains(viewModel.DatabasePath, viewModel.DatabaseSummaryText);
        Assert.Contains("不会自动删除", viewModel.DatabaseSummaryText);

        database.SnapshotException = null;
        database.CheckpointException = failure;
        viewModel.CheckpointDatabaseCommand.Execute(null);
        await WaitForAsync(() =>
            viewModel.DatabaseStatusText.Contains("已损坏") && !viewModel.IsMaintenanceBusy);
        Assert.Contains("WAL 检查点失败", viewModel.DatabaseStatusText);
        Assert.Contains(viewModel.DatabasePath, viewModel.DatabaseStatusText);

        database.CheckpointException = null;
        database.VacuumException = new SqliteException("attempt to write a readonly database", 8);
        viewModel.VacuumDatabaseCommand.Execute(null);
        await WaitForAsync(() =>
            viewModel.DatabaseStatusText.Contains("只读") && !viewModel.IsMaintenanceBusy);
        Assert.Contains("数据库整理（VACUUM）失败", viewModel.DatabaseStatusText);
        Assert.Contains("未被修改", viewModel.DatabaseStatusText);
    }

    [Fact]
    public async Task Auto_backup_runs_under_busy_gate_and_reports_result()
    {
        var backup = new FakeClipboardBackupService();
        var viewModel = CreateViewModel(clipboardBackup: backup);
        var busyDuringRun = false;
        backup.AutoBackupHandler = _ =>
        {
            busyDuringRun = viewModel.IsMaintenanceBusy;
            return Task.FromResult(new ClipboardAutoBackupResult(true, @"C:\temp\backups\a.gcbak", 3, 1));
        };

        viewModel.RunAutoBackupNowCommand.Execute(null);
        await WaitForAsync(() => backup.AutoBackupCalls == 1 && !viewModel.IsMaintenanceBusy);

        Assert.True(busyDuringRun);
        Assert.True(viewModel.IsMaintenanceIdle);
        Assert.Contains("已生成自动备份", viewModel.BackupStatusText);
        Assert.Contains("清理旧的自动备份 1 个", viewModel.BackupStatusText);
    }

    [Fact]
    public void Restart_failure_reports_error_and_releases_busy_gate()
    {
        var confirmation = new FakeConfirmationService { Result = true };
        var lifecycle = new FakeAppLifecycleService
        {
            RestartException = new InvalidOperationException("restart boom")
        };
        var viewModel = CreateViewModel(confirmation: confirmation, lifecycle: lifecycle);

        viewModel.RestartApplicationCommand.Execute(null);

        Assert.False(viewModel.IsMaintenanceBusy);
        Assert.True(viewModel.IsMaintenanceIdle);
        Assert.Contains("重启失败", viewModel.RestartStatusText);
        Assert.Contains("restart boom", viewModel.RestartStatusText);
    }

    [Fact]
    public async Task Restart_and_update_failure_releases_busy_gate()
    {
        var lifecycle = new FakeAppLifecycleService
        {
            RestartAndUpdateHandler = () => Task.FromException(new InvalidOperationException("update boom"))
        };
        var viewModel = CreateViewModel(lifecycle: lifecycle);

        viewModel.RestartAndUpdateCommand.Execute(null);
        await WaitForAsync(() => viewModel.RestartStatusText.Contains("update boom"));

        Assert.False(viewModel.IsMaintenanceBusy);
        Assert.True(viewModel.IsMaintenanceIdle);
        Assert.Contains("重启并更新失败", viewModel.RestartStatusText);
    }

    private static SettingsViewModel CreateViewModel(
        FakeClipboardRepository? repository = null,
        FakeClipboardOverlayService? overlay = null,
        FakeConfirmationService? confirmation = null,
        FakeSettingsService? settings = null,
        FakeEdgeTriggerService? edgeTriggerService = null,
        FakeGlobalHotkeyService? hotkey = null,
        FakeWorkerLevelService? workerLevel = null,
        GestureClip.Features.Gestures.GesturePresetProvider? gesturePresetProvider = null,
        FakeClipboardService? clipboardService = null,
        FakeAppLifecycleService? lifecycle = null,
        FakeClipboardBackupService? clipboardBackup = null,
        FakeDatabaseMaintenanceService? databaseMaintenance = null,
        FakeScreenshotService? screenshotService = null,
        FakeAppBlacklistService? blacklistService = null,
        FakeAppSmartPasteRuleService? smartPasteRuleService = null,
        FakeDiagnosticsService? diagnosticsService = null)
    {
        settings ??= new FakeSettingsService();
        return new SettingsViewModel(
            new AppPathProvider(Path.Combine(Path.GetTempPath(), "gestureclip-settings-tests")),
            new FakePermissionService(),
            settings,
            new FakeMouseGestureService(),
            new FakeGestureSettingsProvider(),
            new FakeFeatureToggleService(),
            hotkey ?? new FakeGlobalHotkeyService(),
            blacklistService ?? new FakeAppBlacklistService(),
            smartPasteRuleService ?? new FakeAppSmartPasteRuleService(),
            new FakeForegroundAppService(),
            new FakeStartupService(),
            diagnosticsService ?? new FakeDiagnosticsService(),
            clipboardService ?? new FakeClipboardService(),
            new FakeClipboardWriter(),
            repository ?? new FakeClipboardRepository(),
            overlay ?? new FakeClipboardOverlayService(),
            confirmation ?? new FakeConfirmationService { Result = true },
            gesturePresetProvider ?? new GestureClip.Features.Gestures.GesturePresetProvider(),
            new GestureClip.Features.Gestures.GestureConfigTransferService(),
            edgeTriggerService ?? new FakeEdgeTriggerService(),
            workerLevel ?? new FakeWorkerLevelService(),
            appLifecycleService: lifecycle,
            clipboardBackupService: clipboardBackup,
            databaseMaintenanceService: databaseMaintenance,
            screenshotService: screenshotService);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(2);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    private sealed class FakeScreenshotService : IScreenshotService
    {
        public bool RegionResult { get; set; } = true;
        public bool WindowResult { get; set; } = true;
        public LongScreenshotResult LongResult { get; set; } = new(
            LongScreenshotEndReason.Completed,
            [1],
            2,
            100,
            300);

        public int RegionCalls { get; private set; }
        public int WindowCalls { get; private set; }
        public int LongCalls { get; private set; }

        public Task<bool> CaptureRegionAsync(CancellationToken cancellationToken = default)
        {
            RegionCalls++;
            return Task.FromResult(RegionResult);
        }

        public Task<bool> CaptureWindowAtCursorAsync(CancellationToken cancellationToken = default)
        {
            WindowCalls++;
            return Task.FromResult(WindowResult);
        }

        public Task<LongScreenshotResult> CaptureLongAsync(CancellationToken cancellationToken = default)
        {
            LongCalls++;
            return Task.FromResult(LongResult);
        }
    }

    private sealed class FakeWorkerLevelService : IWorkerLevelService
    {
        public int? SnapshotThreadId { get; private set; }

        public Task<Core.WorkerLevel.WorkerLevelSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            SnapshotThreadId ??= Environment.CurrentManagedThreadId;
            return Task.FromResult(new Core.WorkerLevel.WorkerLevelSnapshot(
                128,
                10,
                new Core.WorkerLevel.WorkerLevelDefinition(3, 120, "粘贴熟练工"),
                new Core.WorkerLevel.WorkerLevelDefinition(4, 250, "摸鱼见习生"),
                8,
                130,
                0.06,
                false,
                3,
                null));
        }

        public Task<Core.WorkerLevel.WorkerLevelSnapshot> RecordActionAsync(BuiltInGestureAction action, bool isGestureSuccess, DateTimeOffset now, CancellationToken cancellationToken)
        {
            return GetSnapshotAsync(cancellationToken);
        }

        public Task<Core.WorkerLevel.WorkerLevelSnapshot> RecordBonusXpAsync(int xp, DateTimeOffset now, CancellationToken cancellationToken)
        {
            return GetSnapshotAsync(cancellationToken);
        }
    }
    private sealed class FakeClipboardRepository : Support.UnsupportedClipboardSearchIndex, IClipboardRepository
    {
        public int Count { get; set; }
        public int ClearAllCount { get; private set; }
        public int ClearUnpinnedCount { get; private set; }
        public (int MaxItems, int RetentionDays)? LastCleanup { get; private set; }

        public int? CountThreadId { get; private set; }

        public Task<int> GetCountAsync(CancellationToken cancellationToken)
        {
            CountThreadId ??= Environment.CurrentManagedThreadId;
            return Task.FromResult(Count);
        }

        public Task<int> ClearAllAsync(CancellationToken cancellationToken)
        {
            ClearAllCount++;
            var deleted = Count;
            Count = 0;
            return Task.FromResult(deleted);
        }

        public Task<int> ClearUnpinnedAsync(CancellationToken cancellationToken)
        {
            ClearUnpinnedCount++;
            Count = Math.Min(1, Count);
            return Task.FromResult(0);
        }

        public Task<int> CleanupAsync(int maxItems, int retentionDays, CancellationToken cancellationToken)
        {
            LastCleanup = (maxItems, retentionDays);
            Count = Math.Min(Count, Math.Max(maxItems, 0));
            return Task.FromResult(0);
        }

        public Task<ClipboardItem?> FindByHashAsync(string hash, CancellationToken cancellationToken) => Task.FromResult<ClipboardItem?>(null);
        public Task InsertAsync(ClipboardItem item, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
        public Task<ClipboardItem?> GetLatestAsync(CancellationToken cancellationToken) => Task.FromResult<ClipboardItem?>(null);
        public Task IncrementUseCountAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => Task.FromResult(ids.Count);
        public Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsProcessBlockedAsync(string? processName, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class FakeConfirmationService : IConfirmationService
    {
        public bool Result { get; set; }
        public List<(string Title, string Message)> Prompts { get; } = [];
        public bool Confirm(string title, string message)
        {
            Prompts.Add((title, message));
            return Result;
        }
    }

    private sealed class FakeClipboardOverlayService : IClipboardOverlayService
    {
        public int RefreshCount { get; private set; }
        public Task ShowAsync() => Task.CompletedTask;
        public Task ToggleAsync() => Task.CompletedTask;
        public Task RefreshAsync()
        {
            RefreshCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSettingsService : ISettingsService
    {
        public Dictionary<string, object?> Values { get; } = new();
        public T Get<T>(string key, T defaultValue) => Values.TryGetValue(key, out var value) ? (T)value! : defaultValue;
        public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePermissionService : ISystemPermissionService
    {
        public PermissionStatus GetCurrentStatus() => PermissionStatus.Normal;
    }

    private sealed class FakeMouseGestureService : IMouseGestureService
    {
        public bool IsEnabled => true;
        public GestureDiagnosticsSnapshot Diagnostics => new("已安装", GestureRuntimeState.Idle, null, BuiltInGestureAction.None, null, null, false);
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeEdgeTriggerService : IEdgeTriggerService
    {
        public bool IsEnabled { get; private set; }
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public EdgeTriggerDiagnosticsSnapshot Diagnostics => new(IsEnabled, "测试", "1, 2", BuiltInGestureAction.ShowDesktop, "已触发", DateTimeOffset.UtcNow, null);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            IsEnabled = true;
            StartCount++;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            IsEnabled = false;
            StopCount++;
            return Task.CompletedTask;
        }

        public void RefreshSettings() { }
    }

    private sealed class FakeGestureSettingsProvider : IGestureSettingsProvider
    {
        public GestureSettings GetCurrent() => new(true, true, false, false, GesturePreset.EditEnhanced, new GestureOptions(20, 16, 2000, 2));
        public void Update(GestureSettings settings) { }
    }

    private sealed class FakeFeatureToggleService : IFeatureToggleService
    {
        public FeatureToggleSnapshot GetSnapshot() => new(true, true);
        public Task SetClipboardCaptureEnabledAsync(bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetGestureEnabledAsync(bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task ToggleClipboardCaptureAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task ToggleGestureAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeGlobalHotkeyService : IGlobalHotkeyService
    {
        public HotkeyStatus Status { get; } = new(HotkeyRegistrationState.Registered, "Ctrl + ` 已注册");
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public void Start() => StartCount++;
        public void Stop() => StopCount++;
    }


    private sealed class FakeAppSmartPasteRuleService : IAppSmartPasteRuleService
    {
        public int? GetAllThreadId { get; private set; }

        public Task<IReadOnlyList<AppSmartPasteRule>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            GetAllThreadId ??= Environment.CurrentManagedThreadId;
            return Task.FromResult<IReadOnlyList<AppSmartPasteRule>>([]);
        }

        public Task SetAsync(string processName, string strategy, string? note = null, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task DeleteAsync(string processName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public string? TryGetStrategy(string? processName) => null;

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeForegroundAppService : IForegroundAppService
    {
        public ForegroundAppInfo GetCurrent() => new("notepad.exe", "Untitled");
    }

    private sealed class FakeAppBlacklistService : IAppBlacklistService
    {
        public int? GetAllThreadId { get; private set; }

        public Task<IReadOnlyList<AppBlacklistItem>> GetAllAsync(CancellationToken cancellationToken)
        {
            GetAllThreadId ??= Environment.CurrentManagedThreadId;
            return Task.FromResult<IReadOnlyList<AppBlacklistItem>>([]);
        }
        public Task AddAsync(string processName, bool blockClipboard, bool blockGesture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task UpdateAsync(Guid id, bool blockClipboard, bool blockGesture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsClipboardBlockedAsync(string? processName, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsGestureBlockedAsync(string? processName, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public bool IsGestureBlockedCached(string? processName) => false;
    }

    private sealed class FakeStartupService : IStartupService
    {
        public bool IsEnabled() => false;
        public void Enable() { }
        public void Disable() { }
        public string GetStartupCommand() => "";
        public bool IsDevelopmentRunMode() => false;
    }

    private sealed class FakeDiagnosticsService : IDiagnosticsService
    {
        public int? SnapshotThreadId { get; private set; }

        public Task<DiagnosticsSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            SnapshotThreadId ??= Environment.CurrentManagedThreadId;
            return Task.FromResult(new DiagnosticsSnapshot("1.0", "app.exe", "db", "logs", false, true, true, "hotkey", "hook", null, null, null, null));
        }

        public Task<string> BuildReportAsync(CancellationToken cancellationToken) => Task.FromResult("diagnostics");

        public Task<string> ExportPackageAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(Path.Combine(Path.GetTempPath(), "GestureClip-Diagnostics-test.zip"));
        }
    }

    private sealed class FakeClipboardService : Support.UnsupportedClipboardSearchIndex, IClipboardService
    {
        public int? GetAllThreadId { get; private set; }

        public bool IsCaptureEnabled => true;
        public DateTimeOffset? SuppressCaptureUntil => null;
        public void SuppressCaptureFor(TimeSpan duration) { }
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetCaptureEnabledAsync(bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task CaptureTextAsync(ClipboardCapture capture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
        public Task<ClipboardItem?> GetLatestAsync(CancellationToken cancellationToken) => Task.FromResult<ClipboardItem?>(null);
        public Task PasteAsync(ClipboardItem item, PasteOptions options, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task CopyItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> DeleteItemsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => Task.FromResult(ids.Count);
        public Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ClipboardItem>> GetAllAsync(CancellationToken cancellationToken)
        {
            GetAllThreadId = Environment.CurrentManagedThreadId;
            return Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
        }
    }

    private sealed class FakeClipboardWriter : IClipboardWriter
    {
        public Task SetTextAsync(string text, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetImagePngBase64Async(string pngBase64, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendPasteHotkeyAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeAppLifecycleService : IAppLifecycleService
    {
        public bool IsExplicitExit => false;
        public Exception? RestartException { get; set; }
        public Func<Task>? RestartAndUpdateHandler { get; set; }
        public void ShowSettingsWindow(string? page = null) { }
        public void ShowGestureBindingEditor(string? pattern = null) { }
        public void ToggleSettingsWindow() { }
        public void ShowWorkstationDashboardWindow() { }
        public void OpenLatestReleasePage() { }
        public Task CheckForUpdatesAsync() => Task.CompletedTask;
        public Task StartCoverUpdateAsync() => Task.CompletedTask;
        public void ExitApplication() { }
        public void RestartApplication()
        {
            if (RestartException is not null)
            {
                throw RestartException;
            }
        }
        public Task RestartAndUpdateAsync() => RestartAndUpdateHandler?.Invoke() ?? Task.CompletedTask;
    }

    private sealed class FakeClipboardBackupService : IClipboardBackupService
    {
        public string BackupDirectory => "C:\\temp\\backups";
        public int AutoBackupCalls { get; private set; }
        public Func<CancellationToken, Task<ClipboardAutoBackupResult>>? AutoBackupHandler { get; set; }
        public Task<string> ExportAsync(string filePath, CancellationToken cancellationToken) => Task.FromResult(filePath);
        public Task<ClipboardImportResult> ImportAsync(string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(new ClipboardImportResult(0, 0, 0));
        public Task<ClipboardAutoBackupResult> RunAutoBackupIfDueAsync(CancellationToken cancellationToken)
        {
            AutoBackupCalls++;
            return AutoBackupHandler?.Invoke(cancellationToken)
                ?? Task.FromResult(new ClipboardAutoBackupResult(false, null, 0, 0));
        }
        public IReadOnlyList<ClipboardBackupFileInfo> ListBackups() => [];
    }

    private sealed class FakeDatabaseMaintenanceService : IDatabaseMaintenanceService
    {
        public int SnapshotCalls { get; private set; }
        public int CheckpointCalls { get; private set; }
        public int VacuumCalls { get; private set; }
        public TaskCompletionSource<bool>? CheckpointStarted { get; set; }
        public Task<DatabaseMaintenanceResult>? CheckpointHandler { get; set; }
        public Exception? SnapshotException { get; set; }
        public Exception? CheckpointException { get; set; }
        public Exception? VacuumException { get; set; }
        public Task<DatabaseMaintenanceSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            SnapshotCalls++;
            if (SnapshotException is not null)
            {
                return Task.FromException<DatabaseMaintenanceSnapshot>(SnapshotException);
            }

            return Task.FromResult(new DatabaseMaintenanceSnapshot("db", 1024, 0, 1, 4096, 0, 0, 2));
        }
        public Task<DatabaseMaintenanceResult> CheckpointAsync(CancellationToken cancellationToken)
        {
            CheckpointCalls++;
            CheckpointStarted?.TrySetResult(true);
            if (CheckpointException is not null)
            {
                return Task.FromException<DatabaseMaintenanceResult>(CheckpointException);
            }

            return CheckpointHandler
                ?? Task.FromResult(new DatabaseMaintenanceResult("checkpoint", 1024, 1024, 0, 0, 0, 0, "WAL 检查点完成。"));
        }
        public Task<DatabaseMaintenanceResult> VacuumAsync(CancellationToken cancellationToken)
        {
            VacuumCalls++;
            if (VacuumException is not null)
            {
                return Task.FromException<DatabaseMaintenanceResult>(VacuumException);
            }

            return Task.FromResult(new DatabaseMaintenanceResult("vacuum", 2048, 1024, 1024, 0, 0, 0, "数据库整理完成。"));
        }
    }
}






