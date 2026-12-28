using System.Diagnostics;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Macros;
using GestureClip.Features.Macros;
using GestureClip.Infrastructure.Macros;
using GestureClip.Infrastructure.Paths;
using Xunit;

namespace GestureClip.Tests.Macros;

public sealed class MacroPlaybackTests
{
    [Fact]
    public async Task Replays_in_order_and_releases_an_unfinished_press()
    {
        var sink = new RecordingSink();
        var down = new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65, ScanCode = 30 };
        await new MacroPlayback(sink).RunAsync(new RecordedMacro { Events = [down] }, CancellationToken.None);
        Assert.Equal(new[] { MacroEventKind.KeyDown, MacroEventKind.KeyUp }, sink.Events.Select(item => item.Kind));
        Assert.Equal(down.ScanCode, sink.Events[1].ScanCode);
    }

    [Fact]
    public async Task Cancellation_releases_keys_and_mouse_without_moving_the_cursor()
    {
        using var cancellation = new CancellationTokenSource();
        var sink = new RecordingSink { OnSend = input => { if (input.Kind == MacroEventKind.LeftDown) cancellation.Cancel(); } };
        var macro = new RecordedMacro { Events =
        [
            new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65 },
            new MacroEvent { Kind = MacroEventKind.LeftDown, X = 10, Y = 20 },
            new MacroEvent { Kind = MacroEventKind.Move, X = 50, Y = 60, OffsetTicks = TimeSpan.TicksPerSecond }
        ] };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MacroPlayback(sink).RunAsync(macro, cancellation.Token));
        Assert.Contains(sink.Events, item => item.Kind == MacroEventKind.KeyUp);
        Assert.Contains(sink.Events, item => item.Kind == MacroEventKind.LeftUp && item.KeepCursorPosition);
        Assert.DoesNotContain(sink.Events, item => item.Kind == MacroEventKind.Move);
    }

    [Fact]
    public async Task Input_failure_is_visible_and_prior_keys_are_released()
    {
        var sink = new RecordingSink { OnSend = input =>
        {
            if (input.Kind == MacroEventKind.Move) throw new IOException("injection failed");
        } };
        var macro = new RecordedMacro { Events =
        [new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65 }, new MacroEvent { Kind = MacroEventKind.Move }] };
        var error = await Assert.ThrowsAsync<IOException>(() => new MacroPlayback(sink).RunAsync(macro, CancellationToken.None));
        Assert.Equal("injection failed", error.Message);
        Assert.Equal(MacroEventKind.KeyUp, sink.Events.Last().Kind);
    }

    [Fact]
    public async Task Balanced_input_does_not_generate_extra_releases()
    {
        var sink = new RecordingSink();
        var macro = new RecordedMacro { Events =
        [new MacroEvent { Kind = MacroEventKind.XDown, Code = 2 }, new MacroEvent { Kind = MacroEventKind.XUp, Code = 2 }] };
        await new MacroPlayback(sink).RunAsync(macro, CancellationToken.None);
        Assert.Equal(2, sink.Events.Count);
    }

    [Fact]
    public async Task Invalid_file_is_rejected_before_any_input_is_sent()
    {
        var sink = new RecordingSink();
        var macro = new RecordedMacro { Events =
        [new MacroEvent { OffsetTicks = 100 }, new MacroEvent { OffsetTicks = 1 }] };
        await Assert.ThrowsAsync<InvalidDataException>(() => new MacroPlayback(sink).RunAsync(macro, CancellationToken.None));
        Assert.Empty(sink.Events);
    }

    [Fact]
    public async Task Save_round_trip_preserves_events_and_does_not_overwrite_previous_recordings()
    {
        var root = Path.Combine(Path.GetTempPath(), "GestureClipMacroTests", Guid.NewGuid().ToString("N"));
        var store = new MacroFileStore(new AppPathProvider(root));
        var macro = new RecordedMacro { Name = "测试宏", Events =
        [new MacroEvent { Kind = MacroEventKind.Move, X = -400, Y = 500, OffsetTicks = 123 }] };
        var first = await store.SaveAsync(macro);
        var second = await store.SaveAsync(macro);
        Assert.NotEqual(first, second);
        var loaded = await store.LoadAsync(first);
        Assert.Equal(macro.Name, loaded.Name);
        Assert.Equal(macro.Events, loaded.Events);
        Assert.Equal(2, store.ListFiles().Count);
        Assert.Empty(Directory.GetFiles(store.DirectoryPath, "*.tmp"));
    }

    [Fact]
    public async Task Progress_counts_successful_events_and_excludes_cleanup_and_cancelled_events()
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new MacroPlaybackProgress();
        var sink = new RecordingSink { OnSend = input =>
        {
            if (input.Kind == MacroEventKind.KeyDown) cancellation.Cancel();
        } };
        var macro = new RecordedMacro { Events =
        [new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65 }, new MacroEvent { Kind = MacroEventKind.KeyUp, Code = 65 }] };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MacroPlayback(sink).RunAsync(macro, cancellation.Token, progress));
        Assert.Equal(1, progress.CompletedEvents);
        Assert.Equal(2, sink.Events.Count); // The final release is cleanup, not a replayed event.
    }

    [Fact]
    public async Task Playback_and_cleanup_failures_are_both_preserved()
    {
        var progress = new MacroPlaybackProgress();
        var sink = new RecordingSink { OnSend = input =>
        {
            if (input.Kind == MacroEventKind.Move) throw new IOException("original injection failure");
            if (input.Kind == MacroEventKind.KeyUp) throw new InvalidOperationException("release failure");
        } };
        var macro = new RecordedMacro { Events =
        [new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65 }, new MacroEvent { Kind = MacroEventKind.Move }] };
        var error = await Assert.ThrowsAsync<AggregateException>(() => new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, progress));
        Assert.Contains(error.Flatten().InnerExceptions, item => item.Message == "original injection failure");
        Assert.Contains(error.Flatten().InnerExceptions, item => item.Message == "release failure");
        Assert.Equal(1, progress.CompletedEvents);
    }

    [Fact]
    public async Task Playback_speed_scales_recorded_event_delays()
    {
        var sink = new RecordingSink();
        var macro = new RecordedMacro { Events =
        [
            new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65 },
            new MacroEvent { Kind = MacroEventKind.KeyUp, Code = 65, OffsetTicks = TimeSpan.TicksPerMillisecond * 400 }
        ] };
        var watch = Stopwatch.StartNew();
        await new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, speed: 4d);
        watch.Stop();
        Assert.Equal(2, sink.Events.Count);
        Assert.True(watch.ElapsedMilliseconds < 320, $"4x playback took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Invalid_playback_speed_is_rejected_before_any_input_is_sent()
    {
        var sink = new RecordingSink();
        var macro = new RecordedMacro { Events = [new MacroEvent { Kind = MacroEventKind.Move }] };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, speed: 0d));
        Assert.Empty(sink.Events);
    }

    [Fact]
    public async Task Repeat_replays_events_multiple_times_and_counts_progress()
    {
        var sink = new RecordingSink();
        var progress = new MacroPlaybackProgress();
        var macro = new RecordedMacro { Events =
        [
            new MacroEvent { Kind = MacroEventKind.XDown, Code = 1 },
            new MacroEvent { Kind = MacroEventKind.XUp, Code = 1 }
        ] };
        await new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, progress, repeat: 3);
        Assert.Equal(6, sink.Events.Count);
        Assert.Equal(6, progress.CompletedEvents);
        Assert.Equal(
            new uint[] { 1, 1, 1 },
            sink.Events.Where(item => item.Kind == MacroEventKind.XDown).Select(item => item.Code).ToArray());
    }

    [Fact]
    public async Task Repeat_reports_completed_repetitions_and_ignores_cancelled_ones()
    {
        var sink = new RecordingSink();
        var progress = new MacroPlaybackProgress();
        var macro = new RecordedMacro { Events = [new MacroEvent { Kind = MacroEventKind.Move }, new MacroEvent { Kind = MacroEventKind.Move }] };
        await new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, progress, repeat: 3);
        Assert.Equal(3, progress.CompletedRepetitions);
        Assert.Equal(6, progress.CompletedEvents);

        using var cancellation = new CancellationTokenSource();
        var cancelledProgress = new MacroPlaybackProgress();
        var sent = 0;
        var cancellingSink = new RecordingSink { OnSend = _ => { if (++sent == 2) cancellation.Cancel(); } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new MacroPlayback(cancellingSink).RunAsync(macro, cancellation.Token, cancelledProgress, repeat: 3));
        Assert.Equal(1, cancelledProgress.CompletedRepetitions);
        Assert.Equal(2, cancelledProgress.CompletedEvents);
    }

    [Fact]
    public async Task Repeat_releases_unfinished_press_between_repetitions()
    {
        var sink = new RecordingSink();
        var macro = new RecordedMacro { Events = [new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65 }] };
        await new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, repeat: 2);
        Assert.Equal(
            new[] { MacroEventKind.KeyDown, MacroEventKind.KeyUp, MacroEventKind.KeyDown, MacroEventKind.KeyUp },
            sink.Events.Select(item => item.Kind));
    }

    [Fact]
    public async Task Invalid_repeat_count_is_rejected_before_any_input_is_sent()
    {
        var sink = new RecordingSink();
        var macro = new RecordedMacro { Events = [new MacroEvent { Kind = MacroEventKind.Move }] };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => new MacroPlayback(sink).RunAsync(macro, CancellationToken.None, repeat: 0));
        Assert.Empty(sink.Events);
    }

    private sealed class RecordingSink : IMacroInputSink
    {
        public List<MacroEvent> Events { get; } = [];
        public Action<MacroEvent>? OnSend { get; init; }
        public void Send(MacroEvent input) { OnSend?.Invoke(input); Events.Add(input); }
    }
}
