using System.Text.Json;
using GestureClip.App.ViewModels;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Assistant;
using GestureClip.Core.Settings;
using GestureClip.Features.Assistant;
using GestureClip.Tests.TestDoubles;
using Xunit;

namespace GestureClip.Tests.Assistant;

public sealed class QuickActionCenterViewModelTests
{
    [Fact]
    public void Search_filters_actions_by_name_and_category()
    {
        var vm = CreateViewModel();

        vm.SearchText = "json";

        Assert.All(vm.FilteredActions, action =>
            Assert.True(
                action.DisplayName.Contains("JSON", StringComparison.OrdinalIgnoreCase) ||
                action.Category.Contains("JSON", StringComparison.OrdinalIgnoreCase) ||
                action.Id.Contains("json", StringComparison.OrdinalIgnoreCase)));
        Assert.NotEmpty(vm.FilteredActions);
    }

    [Fact]
    public void Search_matches_action_name_by_pinyin_initials()
    {
        var vm = CreateViewModel();

        vm.SearchText = "qcsw";

        Assert.Contains(vm.FilteredActions, action => action.Id == BuiltInAssistantActionCatalog.TrimId);
        Assert.NotNull(vm.SelectedAction);
    }

    [Fact]
    public void Search_finds_csv_markdown_and_timestamp_conversion_actions()
    {
        var vm = CreateViewModel();

        vm.SearchText = "csv";
        Assert.Contains(vm.FilteredActions, action => action.Id == BuiltInAssistantActionCatalog.CsvToMarkdownId);
        Assert.Contains(vm.FilteredActions, action => action.Id == BuiltInAssistantActionCatalog.MarkdownToCsvId);

        vm.SearchText = "时间戳";
        Assert.Contains(vm.FilteredActions, action => action.Id == BuiltInAssistantActionCatalog.UnixToDateTimeId);
    }

    [Fact]
    public void MoveSelection_wraps_within_filtered_list()
    {
        var vm = CreateViewModel();
        vm.SearchText = "";
        var first = vm.FilteredActions[0];
        vm.SelectedAction = first;

        vm.MoveSelection(1);
        Assert.Equal(vm.FilteredActions[1], vm.SelectedAction);

        vm.MoveSelection(-1);
        Assert.Equal(first, vm.SelectedAction);
    }

    [Fact]
    public async Task RunDefaultAsync_executes_selected_action()
    {
        var executor = new RecordingExecutor();
        var vm = CreateViewModel(executor);
        vm.SelectedAction = vm.AllActions.First(x => x.Id == BuiltInAssistantActionCatalog.TrimId);

        await vm.RunDefaultAsync();

        Assert.Equal(BuiltInAssistantActionCatalog.TrimId, executor.LastRequest?.ActionId);
        Assert.Equal(AssistantOutputKind.Clipboard, executor.LastRequest?.OutputOverride);
        Assert.Contains("完成", vm.StatusText + executor.ResultMessage);
    }

    [Fact]
    public void Empty_search_result_clears_selection_and_disables_actions()
    {
        var vm = CreateViewModel();

        vm.SearchText = "definitely-no-such-action";

        Assert.False(vm.HasFilteredActions);
        Assert.Null(vm.SelectedAction);
        Assert.False(vm.RunSelectedCommand.CanExecute(null));
        Assert.False(vm.PreviewSelectedCommand.CanExecute(null));
        Assert.False(vm.RunAndPasteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Preview_command_uses_preview_output_without_changing_selection()
    {
        var executor = new RecordingExecutor();
        var vm = CreateViewModel(executor);
        var selected = vm.AllActions.First(x => x.Id == BuiltInAssistantActionCatalog.TrimId);
        vm.SelectedAction = selected;

        vm.PreviewSelectedCommand.Execute(null);
        await WaitForAsync(() => executor.LastRequest is not null);

        Assert.Equal(AssistantOutputKind.Preview, executor.LastRequest?.OutputOverride);
        Assert.Same(selected, vm.SelectedAction);
    }

    [Fact]
    public async Task Running_action_disables_other_action_buttons()
    {
        var executor = new BlockingExecutor();
        var vm = CreateViewModel(executor);

        vm.PreviewSelectedCommand.Execute(null);
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.False(vm.RunSelectedCommand.CanExecute(null));
        Assert.False(vm.RunAndPasteCommand.CanExecute(null));
        Assert.False(vm.CanSelectAction);
        executor.Release.SetResult();
        await WaitForAsync(() => !vm.IsBusy);
        Assert.True(vm.RunSelectedCommand.CanExecute(null));
        Assert.True(vm.CanSelectAction);
    }

    [Fact]
    public async Task Changing_selection_clears_previous_preview()
    {
        var vm = CreateViewModel();
        vm.SelectedAction = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.TrimId);
        await vm.RunDefaultAsync();
        Assert.Equal("sample", vm.PreviewText);

        vm.SelectedAction = vm.AllActions.First(action => action.Id != BuiltInAssistantActionCatalog.TrimId);

        Assert.Empty(vm.PreviewText);
    }

    [Fact]
    public async Task Completed_result_is_attributed_to_executed_action_after_selection_changes()
    {
        var executor = new BlockingExecutor();
        var vm = CreateViewModel(executor);
        var executedAction = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.TrimId);
        vm.SelectedAction = executedAction;
        var execution = vm.RunDefaultAsync();
        await executor.Started.Task;
        vm.SelectedAction = vm.AllActions.First(action => action.Id != executedAction.Id);

        executor.Release.SetResult();
        await execution;

        Assert.Empty(vm.PreviewText);
        Assert.Equal($"{executedAction.DisplayName}：完成", vm.StatusText);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Arrow_navigation_keeps_selection_during_execution()
    {
        var executor = new BlockingExecutor();
        var vm = CreateViewModel(executor);
        var selectedAction = vm.SelectedAction;
        var execution = vm.RunDefaultAsync();
        await executor.Started.Task;

        vm.MoveSelection(1);

        Assert.Same(selectedAction, vm.SelectedAction);
        executor.Release.SetResult();
        await execution;
        vm.MoveSelection(1);
        Assert.NotSame(selectedAction, vm.SelectedAction);
    }

    [Fact]
    public void ToggleFavorite_pins_action_to_top_and_persists_locally()
    {
        var settings = new FakeSettingsService();
        var vm = CreateViewModel(settings: settings);
        var target = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.JsonFormatId);

        vm.ToggleFavorite(target);

        Assert.Same(target, vm.FilteredActions[0]);
        Assert.True(target.IsFavorite);
        Assert.Contains("已收藏", vm.StatusText);
        var saved = settings.Get<string>(SettingKeys.AssistantFavoriteActionIdsJson, "");
        Assert.Contains(BuiltInAssistantActionCatalog.JsonFormatId, saved);

        var reloaded = CreateViewModel(settings: settings);
        Assert.Equal(BuiltInAssistantActionCatalog.JsonFormatId, reloaded.FilteredActions[0].Id);
        Assert.True(reloaded.FilteredActions[0].IsFavorite);

        var persisted = reloaded.FilteredActions[0];
        reloaded.ToggleFavorite(persisted);

        Assert.False(persisted.IsFavorite);
        Assert.Contains("已取消收藏", reloaded.StatusText);
        Assert.Equal(BuiltInAssistantActionCatalog.TrimId, reloaded.FilteredActions[0].Id);
        Assert.DoesNotContain(
            BuiltInAssistantActionCatalog.JsonFormatId,
            settings.Get<string>(SettingKeys.AssistantFavoriteActionIdsJson, ""));
    }

    [Fact]
    public async Task RunDefaultAsync_tracks_recent_actions_in_order_and_persists_locally()
    {
        var settings = new FakeSettingsService();
        var vm = CreateViewModel(settings: settings);
        var trim = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.TrimId);
        var json = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.JsonFormatId);
        vm.SelectedAction = trim;
        await vm.RunDefaultAsync();
        vm.SelectedAction = json;
        await vm.RunDefaultAsync();

        Assert.True(trim.IsRecent);
        Assert.True(json.IsRecent);
        Assert.Equal(BuiltInAssistantActionCatalog.JsonFormatId, vm.FilteredActions[0].Id);
        Assert.Equal(BuiltInAssistantActionCatalog.TrimId, vm.FilteredActions[1].Id);
        var saved = settings.Get<string>(SettingKeys.AssistantRecentActionIdsJson, "");
        Assert.Contains(BuiltInAssistantActionCatalog.JsonFormatId, saved);
        Assert.Contains(BuiltInAssistantActionCatalog.TrimId, saved);

        var reloaded = CreateViewModel(settings: settings);
        Assert.Equal(BuiltInAssistantActionCatalog.JsonFormatId, reloaded.FilteredActions[0].Id);
        Assert.Equal(BuiltInAssistantActionCatalog.TrimId, reloaded.FilteredActions[1].Id);
        Assert.True(reloaded.FilteredActions[0].IsRecent);
    }

    [Fact]
    public async Task Recent_actions_are_capped_and_favorites_stay_above_them()
    {
        var settings = new FakeSettingsService();
        var vm = CreateViewModel(settings: settings);
        var favorite = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.ExportDiagnosticsId);
        vm.ToggleFavorite(favorite);
        var executed = vm.AllActions.Take(10).ToList();
        foreach (var action in executed)
        {
            vm.SelectedAction = action;
            await vm.RunDefaultAsync();
        }

        Assert.Same(favorite, vm.FilteredActions[0]);
        var recentOrder = vm.FilteredActions
            .Where(action => !action.IsFavorite && action.IsRecent)
            .Select(action => action.Id)
            .ToList();
        Assert.Equal(QuickActionCenterViewModel.RecentActionLimit, recentOrder.Count);
        Assert.Equal(executed[^1].Id, recentOrder[0]);
        Assert.DoesNotContain(executed[0].Id, recentOrder);
        using var document = JsonDocument.Parse(settings.Get<string>(SettingKeys.AssistantRecentActionIdsJson, ""));
        Assert.Equal(QuickActionCenterViewModel.RecentActionLimit, document.RootElement.GetArrayLength());
    }

    [Fact]
    public void Favorite_ordering_keeps_pinyin_and_keyword_search_working()
    {
        var vm = CreateViewModel(settings: new FakeSettingsService());
        var trim = vm.AllActions.First(action => action.Id == BuiltInAssistantActionCatalog.TrimId);
        vm.ToggleFavorite(trim);

        vm.SearchText = "qcsw";

        Assert.Contains(vm.FilteredActions, action => action.Id == BuiltInAssistantActionCatalog.TrimId);

        vm.SearchText = "json";

        Assert.DoesNotContain(vm.FilteredActions, action => action.Id == BuiltInAssistantActionCatalog.TrimId);
        Assert.NotEmpty(vm.FilteredActions);
        Assert.All(vm.FilteredActions, action => Assert.True(
            action.DisplayName.Contains("JSON", StringComparison.OrdinalIgnoreCase) ||
            action.Category.Contains("JSON", StringComparison.OrdinalIgnoreCase) ||
            action.Id.Contains("json", StringComparison.OrdinalIgnoreCase)));
    }

    private static QuickActionCenterViewModel CreateViewModel(
        IAssistantActionExecutor? executor = null,
        ISettingsService? settings = null)
    {
        return new QuickActionCenterViewModel(
            new BuiltInAssistantActionCatalog(),
            executor ?? new RecordingExecutor(),
            new FakeClipboardTextReader("  sample  "),
            settings);
    }

    private sealed class RecordingExecutor : IAssistantActionExecutor
    {
        public AssistantActionRequest? LastRequest { get; private set; }
        public string ResultMessage { get; private set; } = "完成";

        public Task<AssistantActionResult> ExecuteAsync(AssistantActionRequest request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new AssistantActionResult(true, PreviewText: "sample", Message: ResultMessage));
        }
    }

    private sealed class BlockingExecutor : IAssistantActionExecutor
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AssistantActionResult> ExecuteAsync(
            AssistantActionRequest request, CancellationToken cancellationToken)
        {
            Started.SetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return new AssistantActionResult(true, PreviewText: "done", Message: "完成");
        }
    }

    private sealed class FakeClipboardTextReader(string? text) : IClipboardTextReader
    {
        public string? TryReadText() => text;
        public string? TryReadImagePngBase64() => null;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
        Assert.True(condition());
    }
}
