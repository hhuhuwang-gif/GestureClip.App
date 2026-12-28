using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Macros;
using GestureClip.Core.Settings;
using GestureClip.Features.Macros;
using GestureClip.Infrastructure.Macros;

namespace GestureClip.App.Services;

public sealed partial class MacroRecorderService(IMacroCapture capture, MacroPlayback playback, MacroFileStore store, ISettingsService? settings = null) : INotifyPropertyChanged, IDisposable, IMacroGestureController
{
    private MacroRecorderWindow? _window;
    private CancellationTokenSource? _playCancellation;
    private Task _operation = Task.CompletedTask;
    private bool _transition;
    private bool _recording;
    private bool _playing;
    private string _status = "按 F8 或按住右键画 < 开始录制，再操作一次停止并保存。";
    private string? _selectedPath;
    private string _selectedName = "";
    private double _playbackSpeed = NormalizeSpeed(settings?.Get(SettingKeys.MacroPlaybackSpeed, 1d) ?? 1d);
    private int _playbackRepeatCount = NormalizeRepeat(settings?.Get(SettingKeys.MacroPlaybackRepeatCount, 1) ?? 1);
    private RecordedMacro? _pendingRecording;
    private int _invalidCount;
    private readonly Stopwatch _watch = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<MacroLibraryEntry> Files { get; } = [];
    public string RecordName { get; set; } = "";
    public string DirectoryPath => store.DirectoryPath;
    public bool IsRecording => _recording;
    public bool IsPlaying => _playing;
    public bool CanRecord => !_transition && !_playing;
    public bool CanPlay => CanRecord && !_recording && SelectedPath is not null;
    public bool CanChoose => !_recording && !_playing && !_transition;
    public bool CanManageSelection => CanChoose && SelectedPath is not null;
    public bool CanStop => _recording || _playing;
    public bool CanSaveRecording => _pendingRecording is not null && !_transition;
    public string ToggleText => _recording ? "停止并保存  F8" : "开始录制  F8";
    public string Status => _status;
    public string ElapsedText => _recording ? $"正在录制  {_watch.Elapsed:hh\\:mm\\:ss}" : _playing ? "正在回放" : _idleHeading;
    public string LibrarySummary => Files.Count == 0
        ? _invalidCount > 0 ? $"没有可用的操作宏，已跳过 {_invalidCount} 个无法读取的文件。" : "还没有操作宏。按 F8 开始第一次录制。"
        : _invalidCount > 0 ? $"已保存 {Files.Count} 个操作宏，已跳过 {_invalidCount} 个无法读取的文件。" : $"已保存 {Files.Count} 个操作宏，选择后可回放。";

    public string? SelectedPath
    {
        get => _selectedPath;
        set
        {
            var changed = _selectedPath != value;
            _selectedPath = value;
            _selectedName = Files.FirstOrDefault(entry => entry.Path == value)?.Name ?? "";
            Notify();
            Notify(nameof(SelectedName));
            Notify(nameof(CanPlay));
            Notify(nameof(CanManageSelection));
            if (changed && settings is not null) _ = PersistLastSelectedPathAsync(settings, value);
            if (changed && !_transition) RequestLoadEditingMacro();
        }
    }

    public string SelectedName
    {
        get => _selectedName;
        set
        {
            if (_selectedName == value) return;
            _selectedName = value;
            Notify();
        }
    }

    // Speed multiplier applied to recorded event timing during playback.
    public IReadOnlyList<double> PlaybackSpeedOptions { get; } = [0.5, 1, 1.5, 2];

    public double PlaybackSpeed
    {
        get => _playbackSpeed;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0 || _playbackSpeed.Equals(value))
            {
                return;
            }

            _playbackSpeed = value;
            Notify();
            if (settings is not null) _ = PersistPlaybackSpeedAsync(settings, value);
        }
    }

    // Number of times a macro is replayed back-to-back.
    public IReadOnlyList<int> PlaybackRepeatOptions { get; } = [1, 2, 3, 5];

    public int PlaybackRepeatCount
    {
        get => _playbackRepeatCount;
        set
        {
            if (value < 1 || _playbackRepeatCount == value)
            {
                return;
            }

            _playbackRepeatCount = value;
            Notify();
            if (settings is not null) _ = PersistPlaybackRepeatCountAsync(settings, value);
        }
    }

    private static double NormalizeSpeed(double value) =>
        double.IsFinite(value) && value > 0 ? value : 1d;

    private static int NormalizeRepeat(int value) => value >= 1 ? value : 1;

    private static async Task PersistLastSelectedPathAsync(ISettingsService settings, string? path)
    {
        try
        {
            await settings.SetAsync(SettingKeys.MacroLastSelectedPath, path ?? "", CancellationToken.None);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Macro selection not saved: {0}", error.Message);
        }
    }

    private static async Task PersistPlaybackRepeatCountAsync(ISettingsService settings, int count)
    {
        try
        {
            await settings.SetAsync(SettingKeys.MacroPlaybackRepeatCount, NormalizeRepeat(count), CancellationToken.None);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Macro playback repeat count not saved: {0}", error.Message);
        }
    }

    private static async Task PersistPlaybackSpeedAsync(ISettingsService settings, double speed)
    {
        try
        {
            await settings.SetAsync(SettingKeys.MacroPlaybackSpeed, NormalizeSpeed(speed), CancellationToken.None);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Macro playback speed not saved: {0}", error.Message);
        }
    }

    public void ShowWindow()
    {
        if (_window is null)
        {
            _window = new MacroRecorderWindow(this);
            _window.Closed += (_, _) => _window = null;
        }
        _window.ShowInTaskbar = true;
        _window.Show();
        AttachHost(_window);
        if (_window.WindowState == System.Windows.WindowState.Minimized) _window.WindowState = System.Windows.WindowState.Normal;
        _window.Activate();
    }

    public Task ToggleRecordingAsync() => ExecuteAsync(async () =>
    {
        if (_recording) await StopRecordingAsync();
        else
        {
            if (_pendingRecording is not null) await SaveRecordingCoreAsync();
            _idleHeading = "正在启动录制";
            SetStatus("正在连接鼠标和键盘…");
            await capture.StartAsync(_hostHandle);
            _recording = true;
            _watch.Restart();
            // Tuck the floating recorder away so it does not cover the target app while recording.
            if (_window is { IsVisible: true, WindowState: not System.Windows.WindowState.Minimized })
                _window.WindowState = System.Windows.WindowState.Minimized;
            SetStatus("正在记录鼠标、键盘和滚轮。按 F8 或按住右键画 < 停止并保存。");
        }
    });

    public Task PlayAsync() => ExecuteAsync(PlayCoreAsync);

    public void StopPlayback() => _playCancellation?.Cancel();

    public async Task StopAndSaveAsync()
    {
        StopPlayback();
        await _operation;
        if (_recording) await ExecuteAsync(StopRecordingAsync);
    }

    private async Task StopRecordingAsync()
    {
        var events = await capture.StopAsync();
        _recording = false;
        _watch.Stop();
        if (events.Count == 0)
        {
            _pendingRecording = null;
            _idleHeading = "没有录到操作";
            SetStatus("没有录制到鼠标或键盘操作，未保存。再按 F8 重新开始录制。");
            return;
        }

        _idleHeading = "正在保存录制";
        SetStatus("正在保存…");
        _pendingRecording = new RecordedMacro { Name = RecordName.Trim(), Events = events };
        await SaveRecordingCoreAsync();
    }

    public Task SaveRecordingAsync() => ExecuteAsync(SaveRecordingCoreAsync);

    public Task RenameSelectedAsync() => ExecuteAsync(RenameSelectedCoreAsync);

    private async Task RenameSelectedCoreAsync()
    {
        var path = SelectedPath ?? throw new InvalidOperationException("请先选择已保存的操作宏。");
        var name = SelectedName.Trim();
        if (name.Length == 0) throw new InvalidOperationException("请输入新的录制名称。");
        await store.RenameAsync(path, name);
        await RefreshFilesAsync();
        _idleHeading = "已重命名";
        SetStatus("已重命名所选操作宏。");
    }

    public Task DeleteSelectedAsync() => ExecuteAsync(DeleteSelectedCoreAsync);

    private async Task DeleteSelectedCoreAsync()
    {
        var path = SelectedPath ?? throw new InvalidOperationException("请先选择已保存的操作宏。");
        store.Delete(path);
        await RefreshFilesAsync();
        _idleHeading = "已删除";
        SetStatus("已删除所选操作宏。");
    }

    private async Task SaveRecordingCoreAsync()
    {
        var macro = _pendingRecording ?? throw new InvalidOperationException("没有待保存的录制。");
        var path = await store.SaveAsync(macro);
        _pendingRecording = null;
        await RefreshFilesAsync();
        SelectedPath = path;
        _idleHeading = "录制已保存";
        SetStatus($"已保存 {macro.Events.Count} 个事件 · {TimeSpan.FromTicks(macro.Events.LastOrDefault().OffsetTicks).TotalSeconds:F1} 秒。切换到目标应用后按 F9 回放。");
    }

    private async Task PlayCoreAsync()
    {
        if (_recording || SelectedPath is null) throw new InvalidOperationException("请先停止录制并选择已保存的操作宏。");
        var macro = await store.LoadAsync(SelectedPath);
        using var cancellation = new CancellationTokenSource();
        await capture.StartPlaybackStopAsync(cancellation.Cancel);
        _playCancellation = cancellation;
        _playing = true;
        _playDuration = TimeSpan.FromTicks((long)Math.Round(macro.Events.LastOrDefault().OffsetTicks * (double)PlaybackRepeatCount / PlaybackSpeed));
        _playEventCount = macro.Events.Count * PlaybackRepeatCount;
        _playProgress = new MacroPlaybackProgress();
        _watch.Reset();
        SetStatus("回放准备中，松开 F9 后开始。Esc 中止回放。");
        UpdateState();
        try
        {
            await WindowsMacroInputSink.WaitForReplayKeyReleaseAsync(cancellation.Token);
            _watch.Restart();
            SetStatus(PlaybackRepeatCount > 1 ? $"正在按原录制时序循环回放 {PlaybackRepeatCount} 次。Esc 中止。" : "正在按原录制时序回放。Esc 中止。");
            ShowPlaybackFeedback();
            await playback.RunAsync(macro, cancellation.Token, _playProgress, PlaybackSpeed, PlaybackRepeatCount);
            _idleHeading = "回放完成";
            SetStatus("回放完成。");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            _idleHeading = "回放已中止";
            SetStatus("回放已中止，已释放回放按下的键与鼠标按钮。");
        }
        finally
        {
            _playing = false;
            _watch.Stop();
            _playCancellation = null;
            ClosePlaybackFeedback();
            await capture.StopAsync();
        }
    }

    private Task ExecuteAsync(Func<Task> action)
    {
        if (_transition) return _operation;
        _operation = ExecuteCoreAsync(action);
        return _operation;
    }

    private async Task ExecuteCoreAsync(Func<Task> action)
    {
        _transition = true;
        UpdateState();
        try { await action(); }
        catch (Exception error) { ReportError(error); }
        finally { _transition = false; UpdateState(); }
    }

    public void ReportError(Exception error)
    {
        Trace.TraceError("Macro recorder: {0}", error);
        _idleHeading = "操作失败";
        SetStatus($"失败：{error.Message}");
    }

    public void Tick()
    {
        if (_recording) Notify(nameof(ElapsedText));
        if (!_playing) return;
        Notify(nameof(PlaybackTime));
        Notify(nameof(PlaybackPercent));
    }

    public void UpdateState()
    {
        UpdateTimer();
        foreach (var property in new[] { nameof(CanSaveRecording), nameof(IsRecording), nameof(IsPlaying), nameof(CanRecord), nameof(CanPlay), nameof(CanChoose), nameof(CanManageSelection), nameof(CanStop), nameof(ToggleText), nameof(ElapsedText) }) Notify(property);
        NotifyStepEditingState();
    }

    public async Task RefreshFilesAsync()
    {
        var selected = SelectedPath ?? settings?.Get(SettingKeys.MacroLastSelectedPath, "") ?? "";
        var (entries, invalidPaths) = await store.ListLibraryAsync();
        Files.Clear();
        foreach (var entry in entries) Files.Add(entry);
        _invalidCount = invalidPaths.Count;
        _suppressEditingLoad = true;
        try
        {
            SelectedPath = entries.Any(entry => entry.Path == selected) ? selected : entries.FirstOrDefault()?.Path;
        }
        finally
        {
            _suppressEditingLoad = false;
        }
        Notify(nameof(LibrarySummary));
        await LoadEditingMacroAsync();
        if (_invalidCount > 0) SetStatus($"已跳过 {_invalidCount} 个无法读取的宏文件，可打开宏文件夹检查。");
    }

    private void SetStatus(string text) { _status = text; Notify(nameof(Status)); Notify(nameof(ElapsedText)); }
    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public void Dispose()
    {
        StopPlayback();
        ReleaseHost();
        ClosePlaybackFeedback();
        if (_recording)
        {
            Task.Run(async () =>
            {
                var events = await capture.StopAsync();
                if (events.Count > 0)
                    await store.SaveAsync(new RecordedMacro { Name = RecordName.Trim(), Events = events });
            }).GetAwaiter().GetResult();
            _recording = false;
        }
    }
}
