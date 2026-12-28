using System.Collections.ObjectModel;
using System.Diagnostics;
using GestureClip.Core.Macros;

namespace GestureClip.App.Services;

public sealed record MacroStepItem(int Index, MacroEventKind Kind, string Title, string Detail, double DelayMs)
{
    public string DisplayText => $"{Index + 1}. {Title} · 延迟 {DelayMs:F0} ms";
}

public sealed partial class MacroRecorderService
{
    private RecordedMacro? _editingMacro;
    private string? _editingPath;
    private MacroStepItem? _selectedStep;
    private double _selectedStepDelayMs;
    private bool _suppressEditingLoad;

    public ObservableCollection<MacroStepItem> Steps { get; } = [];

    public MacroStepItem? SelectedStep
    {
        get => _selectedStep;
        set
        {
            if (ReferenceEquals(_selectedStep, value)) return;
            _selectedStep = value;
            _selectedStepDelayMs = value?.DelayMs ?? 0;
            Notify();
            Notify(nameof(SelectedStepDelayMs));
            NotifyStepEditingState();
        }
    }

    public double SelectedStepDelayMs
    {
        get => _selectedStepDelayMs;
        set
        {
            var normalized = double.IsFinite(value) ? Math.Clamp(value, 0, 600000) : 0;
            if (Math.Abs(_selectedStepDelayMs - normalized) < 0.001) return;
            _selectedStepDelayMs = normalized;
            Notify();
        }
    }

    public bool CanEditSelectedStep => !_recording && !_playing && !_transition && SelectedStep is not null && _editingMacro is not null;
    public bool CanMoveStepUp => CanEditSelectedStep && SelectedStep!.Index > 0;
    public bool CanMoveStepDown => CanEditSelectedStep && SelectedStep!.Index < Steps.Count - 1;
    public bool CanRemoveSelectedStep => CanEditSelectedStep && Steps.Count > 1;

    public string StepsSummary => _editingMacro is null
        ? "选择已保存的操作宏后，可在这里编辑步骤。"
        : Steps.Count == 0
            ? "这个操作宏没有步骤。"
            : $"共 {Steps.Count} 个步骤：选择一步后可上移、下移、调整延迟或删除，修改会立即保存到该宏。";

    public Task MoveSelectedStepUpAsync() => ExecuteAsync(() =>
    {
        var index = SelectedStep?.Index ?? -1;
        return EditSelectedMacroAsync(
            (events, i) => MacroEditOperations.MoveUp(events, i),
            index < 0 ? 0 : Math.Max(0, index - 1));
    });

    public Task MoveSelectedStepDownAsync() => ExecuteAsync(() =>
    {
        var index = SelectedStep?.Index ?? -1;
        return EditSelectedMacroAsync(
            (events, i) => MacroEditOperations.MoveDown(events, i),
            index < 0 ? 0 : Math.Min(Steps.Count - 1, index + 1));
    });

    public Task RemoveSelectedStepAsync() => ExecuteAsync(() =>
    {
        if (_editingMacro is { Events.Count: <= 1 })
        {
            SetStatus("操作宏至少需要保留 1 个步骤，无法删除最后一步。");
            return Task.CompletedTask;
        }

        var index = SelectedStep?.Index ?? -1;
        return EditSelectedMacroAsync(
            (events, i) => MacroEditOperations.RemoveAt(events, i),
            index < 0 ? 0 : Math.Max(0, index - 1));
    });

    public Task ApplySelectedStepDelayAsync() => ExecuteAsync(() =>
    {
        var index = SelectedStep?.Index ?? -1;
        var delay = SelectedStepDelayMs;
        return EditSelectedMacroAsync(
            (events, i) => MacroEditOperations.SetDelayMs(events, i, delay),
            index < 0 ? 0 : index);
    });

    private async Task EditSelectedMacroAsync(
        Func<IReadOnlyList<MacroEvent>, int, IReadOnlyList<MacroEvent>> edit,
        int preferredIndex)
    {
        var macro = _editingMacro;
        var path = _editingPath;
        var index = SelectedStep?.Index ?? -1;
        if (macro is null || string.IsNullOrEmpty(path)) throw new InvalidOperationException("请先选择已保存的操作宏。");
        if (index < 0 || index >= macro.Events.Count) throw new InvalidOperationException("请先选择要编辑的步骤。");
        var updatedEvents = edit(macro.Events, index);
        var updated = macro with { Events = updatedEvents };
        updated.Validate();
        await store.SaveExistingAsync(path, updated);
        _editingMacro = updated;
        RebuildSteps(preferredIndex);
        _idleHeading = "已编辑宏步骤";
        SetStatus($"已保存操作宏「{updated.Name}」，共 {updated.Events.Count} 个步骤。");
    }

    private void RequestLoadEditingMacro()
    {
        if (_recording || _playing || _suppressEditingLoad) return;
        _ = ExecuteAsync(LoadEditingMacroAsync);
    }

    private async Task LoadEditingMacroAsync()
    {
        var path = SelectedPath;
        RecordedMacro? macro = null;
        if (!string.IsNullOrEmpty(path))
        {
            try
            {
                macro = await store.LoadAsync(path);
            }
            catch (Exception error)
            {
                Trace.TraceWarning("Macro steps not loaded: {0}", error.Message);
                macro = null;
            }
        }

        if (!string.Equals(path, SelectedPath, StringComparison.Ordinal)) return;
        _editingPath = macro is null ? null : path;
        _editingMacro = macro;
        RebuildSteps(0);
    }

    private void RebuildSteps(int preferredIndex)
    {
        var events = _editingMacro?.Events ?? [];
        var items = new List<MacroStepItem>(events.Count);
        for (var index = 0; index < events.Count; index++)
        {
            var item = events[index];
            items.Add(new MacroStepItem(
                index,
                item.Kind,
                DescribeStepTitle(item),
                DescribeStepDetail(item, events.Count),
                MacroEditOperations.GetDelayMs(events, index)));
        }

        Steps.Clear();
        foreach (var item in items) Steps.Add(item);
        _selectedStep = items.Count == 0 ? null : items[Math.Clamp(preferredIndex, 0, items.Count - 1)];
        _selectedStepDelayMs = _selectedStep?.DelayMs ?? 0;
        Notify(nameof(SelectedStep));
        Notify(nameof(SelectedStepDelayMs));
        Notify(nameof(StepsSummary));
        NotifyStepEditingState();
    }

    private void NotifyStepEditingState()
    {
        Notify(nameof(CanEditSelectedStep));
        Notify(nameof(CanMoveStepUp));
        Notify(nameof(CanMoveStepDown));
        Notify(nameof(CanRemoveSelectedStep));
        Notify(nameof(StepsSummary));
    }

    private static string DescribeStepTitle(MacroEvent item) => item.Kind switch
    {
        MacroEventKind.KeyDown => $"按键 {item.Code} 按下",
        MacroEventKind.KeyUp => $"按键 {item.Code} 抬起",
        MacroEventKind.Move => "移动鼠标",
        MacroEventKind.LeftDown => "左键按下",
        MacroEventKind.LeftUp => "左键抬起",
        MacroEventKind.RightDown => "右键按下",
        MacroEventKind.RightUp => "右键抬起",
        MacroEventKind.MiddleDown => "中键按下",
        MacroEventKind.MiddleUp => "中键抬起",
        MacroEventKind.Wheel => "滚轮滚动",
        MacroEventKind.HorizontalWheel => "横向滚轮",
        MacroEventKind.XDown => item.Code == 2 ? "侧键 2 按下" : "侧键 1 按下",
        MacroEventKind.XUp => item.Code == 2 ? "侧键 2 抬起" : "侧键 1 抬起",
        _ => item.Kind.ToString()
    };

    private static string DescribeStepDetail(MacroEvent item, int total) => item.Kind switch
    {
        MacroEventKind.Move => $"({item.X}, {item.Y})",
        MacroEventKind.Wheel or MacroEventKind.HorizontalWheel => $"({item.X}, {item.Y}) · 增量 {item.Code}",
        _ => $"间隔 {Math.Max(0, item.OffsetTicks) / (double)TimeSpan.TicksPerMillisecond:F0} ms"
    };
}
