using GestureClip.App.Services;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Macros;
using GestureClip.Core.Settings;
using GestureClip.Features.Macros;
using GestureClip.Infrastructure.Macros;
using GestureClip.Infrastructure.Paths;
using Xunit;

namespace GestureClip.Tests.Macros;

public sealed class MacroPlaybackSpeedPersistenceTests
{
    [Fact]
    public void Playback_speed_is_loaded_from_settings_and_saved_on_change()
    {
        var settings = new FakeSettings();
        settings.Values[SettingKeys.MacroPlaybackSpeed] = 2d;
        var input = new UnusedInput();
        var store = new MacroFileStore(new AppPathProvider(Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"))));

        using var service = new MacroRecorderService(input, new MacroPlayback(input), store, settings);
        Assert.Equal(2d, service.PlaybackSpeed);

        service.PlaybackSpeed = 0.5;
        Assert.Equal(0.5d, settings.Values[SettingKeys.MacroPlaybackSpeed]);
    }

    [Fact]
    public void Invalid_saved_playback_speed_falls_back_to_normal_speed()
    {
        var settings = new FakeSettings();
        settings.Values[SettingKeys.MacroPlaybackSpeed] = 0d;
        var input = new UnusedInput();
        var store = new MacroFileStore(new AppPathProvider(Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"))));

        using var service = new MacroRecorderService(input, new MacroPlayback(input), store, settings);
        Assert.Equal(1d, service.PlaybackSpeed);
    }

    [Fact]
    public void Playback_repeat_count_is_loaded_saved_and_invalid_values_fall_back()
    {
        var settings = new FakeSettings();
        settings.Values[SettingKeys.MacroPlaybackRepeatCount] = 3;
        var input = new UnusedInput();
        var store = new MacroFileStore(new AppPathProvider(Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"))));

        using (var service = new MacroRecorderService(input, new MacroPlayback(input), store, settings))
        {
            Assert.Equal(3, service.PlaybackRepeatCount);
            service.PlaybackRepeatCount = 5;
            Assert.Equal(5, settings.Values[SettingKeys.MacroPlaybackRepeatCount]);
        }

        settings.Values[SettingKeys.MacroPlaybackRepeatCount] = 0;
        using (var service = new MacroRecorderService(input, new MacroPlayback(input), store, settings))
        {
            Assert.Equal(1, service.PlaybackRepeatCount);
        }
    }

    [Fact]
    public async Task Selected_macro_path_is_saved_and_restored_across_restarts()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        var first = await store.SaveAsync(new RecordedMacro { Name = "一", Events = [new MacroEvent { Kind = MacroEventKind.Move }] });
        var second = await store.SaveAsync(new RecordedMacro { Name = "二", Events = [new MacroEvent { Kind = MacroEventKind.Move }] });
        var settings = new FakeSettings();
        var input = new UnusedInput();

        using (var service = new MacroRecorderService(input, new MacroPlayback(input), store, settings))
        {
            await service.RefreshFilesAsync();
            if (service.SelectedPath == first) service.SelectedPath = second;
            service.SelectedPath = first;
            Assert.Equal(first, settings.Values[SettingKeys.MacroLastSelectedPath]);
        }

        using (var service = new MacroRecorderService(input, new MacroPlayback(input), store, settings))
        {
            await service.RefreshFilesAsync();
            Assert.Equal(first, service.SelectedPath);
            Assert.Equal("一", service.SelectedName);
        }
    }

    [Fact]
    public async Task Buttons_stay_available_when_global_hotkeys_are_not_registered()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        var saved = await store.SaveAsync(new RecordedMacro
        {
            Name = "可用",
            Events = [new MacroEvent { Kind = MacroEventKind.Move }]
        });
        using var capture = new EmptyCapture();
        using var service = new MacroRecorderService(capture, new MacroPlayback(capture), store);

        Assert.True(service.CanRecord);
        await service.RefreshFilesAsync();
        Assert.Equal(saved, service.SelectedPath);
        Assert.True(service.CanPlay);
    }

    [Fact]
    public async Task Dispose_discards_an_empty_recording()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        using var capture = new EmptyCapture();
        var service = new MacroRecorderService(capture, new MacroPlayback(capture), store);

        await service.ToggleRecordingAsync();
        Assert.True(service.IsRecording);
        service.Dispose();

        Assert.False(service.IsRecording);
        Assert.True(!Directory.Exists(store.DirectoryPath) || Directory.GetFiles(store.DirectoryPath).Length == 0);
    }

    [Fact]
    public async Task Dispose_saves_events_recorded_before_exit()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        using var capture = new EmptyCapture
        {
            EventsToReturn = [new MacroEvent { Kind = MacroEventKind.Move, X = 3, Y = 4, OffsetTicks = 5 }]
        };
        var service = new MacroRecorderService(capture, new MacroPlayback(capture), store);

        await service.ToggleRecordingAsync();
        service.Dispose();

        var entry = Assert.Single(await store.ListEntriesAsync());
        var loaded = await store.LoadAsync(entry.Path);
        Assert.Equal(3, Assert.Single(loaded.Events).X);
    }

    [Fact]
    public async Task Recording_with_no_events_is_not_saved()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        using var capture = new EmptyCapture();
        using var service = new MacroRecorderService(capture, new MacroPlayback(capture), store);

        await service.ToggleRecordingAsync();
        Assert.True(service.IsRecording);
        await service.ToggleRecordingAsync();

        Assert.False(service.IsRecording);
        Assert.False(service.CanSaveRecording);
        Assert.Empty(service.Files);
        Assert.Contains("未保存", service.Status);
        Assert.Contains("没有录制到", service.Status);
        Assert.True(!Directory.Exists(store.DirectoryPath) || Directory.GetFiles(store.DirectoryPath).Length == 0);
    }

    [Fact]
    public async Task Corrupt_macro_file_does_not_hide_valid_macros_in_library()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacroSpeedTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        var valid = await store.SaveAsync(new RecordedMacro { Name = "可用", Events = [new MacroEvent { Kind = MacroEventKind.Move }] });
        Directory.CreateDirectory(store.DirectoryPath);
        await File.WriteAllTextAsync(Path.Combine(store.DirectoryPath, "macro-broken.json"), "not json");
        var input = new UnusedInput();

        using var service = new MacroRecorderService(input, new MacroPlayback(input), store);
        await service.RefreshFilesAsync();

        Assert.Equal(valid, Assert.Single(service.Files).Path);
        Assert.Contains("跳过 1", service.LibrarySummary);
        Assert.Contains("无法读取的宏文件", service.Status);
    }

    private sealed class FakeSettings : ISettingsService
    {
        public Dictionary<string, object?> Values { get; } = [];
        public T Get<T>(string key, T defaultValue) =>
            Values.TryGetValue(key, out var value) && value is T typed ? typed : defaultValue;
        public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }

    private sealed class EmptyCapture : IMacroCapture, IMacroInputSink
    {
        public IReadOnlyList<MacroEvent> EventsToReturn { get; set; } = [];

        public Task StartAsync(nint excludedWindow) => Task.CompletedTask;
        public Task StartPlaybackStopAsync(Action stop) => Task.CompletedTask;
        public Task ExcludeGestureAsync(MacroGestureInterval gesture) => Task.CompletedTask;
        public Task<IReadOnlyList<MacroEvent>> StopAsync() => Task.FromResult(EventsToReturn);
        public void Send(MacroEvent input) { }
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class UnusedInput : IMacroCapture, IMacroInputSink
    {
        public Task StartAsync(nint excludedWindow) => throw new NotSupportedException();
        public Task StartPlaybackStopAsync(Action stop) => throw new NotSupportedException();
        public Task ExcludeGestureAsync(MacroGestureInterval gesture) => throw new NotSupportedException();
        public Task<IReadOnlyList<MacroEvent>> StopAsync() => throw new NotSupportedException();
        public void Send(MacroEvent input) => throw new NotSupportedException();
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
