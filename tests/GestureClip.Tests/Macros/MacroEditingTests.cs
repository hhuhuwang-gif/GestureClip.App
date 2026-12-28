using GestureClip.Core.Macros;
using GestureClip.Infrastructure.Macros;
using GestureClip.Infrastructure.Paths;
using Xunit;

namespace GestureClip.Tests.Macros;

public sealed class MacroEditingTests
{
    private const long Ms = TimeSpan.TicksPerMillisecond;

    [Fact]
    public void RemoveAt_drops_the_event_and_keeps_offsets_valid()
    {
        var events = Events(0, 100, 300);

        var result = MacroEditOperations.RemoveAt(events, 1);

        Assert.Equal(2, result.Count);
        Assert.Equal([1, 3], result.Select(item => item.Code).ToArray());
        Assert.Equal([0, 300 * Ms], result.Select(item => item.OffsetTicks).ToArray());
        Assert.True(events.Count == 3);
        new RecordedMacro { Events = result }.Validate();
    }

    [Fact]
    public void RemoveAt_refuses_to_remove_the_only_remaining_step()
    {
        var events = Events(0);

        var result = MacroEditOperations.RemoveAt(events, 0);

        Assert.Same(events, result);
        Assert.Single(result);
        new RecordedMacro { Events = result }.Validate();
    }

    [Fact]
    public void RemoveAt_with_invalid_index_returns_the_same_instance()
    {
        var events = Events(0, 100);

        Assert.Same(events, MacroEditOperations.RemoveAt(events, -1));
        Assert.Same(events, MacroEditOperations.RemoveAt(events, 2));
    }

    [Fact]
    public void MoveUp_and_MoveDown_reorder_events_and_normalize_offsets()
    {
        var events = Events(0, 100, 300);

        var up = MacroEditOperations.MoveUp(events, 1);
        Assert.Equal([2, 1, 3], up.Select(item => item.Code).ToArray());
        AssertOffsetsNonDecreasing(up);
        new RecordedMacro { Events = up }.Validate();

        var down = MacroEditOperations.MoveDown(events, 0);
        Assert.Equal([2, 1, 3], down.Select(item => item.Code).ToArray());
        AssertOffsetsNonDecreasing(down);
        new RecordedMacro { Events = down }.Validate();
    }

    [Fact]
    public void SetDelayMs_changes_delay_before_event_and_shifts_later_events()
    {
        var events = Events(0, 100, 300);

        var updated = MacroEditOperations.SetDelayMs(events, 1, 150);

        Assert.Equal(150 * Ms, updated[1].OffsetTicks);
        Assert.Equal(350 * Ms, updated[2].OffsetTicks);
        Assert.Equal(150, MacroEditOperations.GetDelayMs(updated, 1), 3);
        Assert.Equal(200, MacroEditOperations.GetDelayMs(updated, 2), 3);
        new RecordedMacro { Events = updated }.Validate();
    }

    [Fact]
    public void SetDelayMs_clamps_negative_delays_and_keeps_order_for_later_events()
    {
        var events = Events(0, 100, 200);

        var updated = MacroEditOperations.SetDelayMs(events, 2, -50);

        Assert.Equal(100 * Ms, updated[2].OffsetTicks);
        Assert.Equal(0, MacroEditOperations.GetDelayMs(updated, 2), 3);
        new RecordedMacro { Events = updated }.Validate();
    }

    [Fact]
    public async Task MacroFileStore_updates_existing_macro_and_imports_without_duplicates()
    {
        var targetRoot = Path.Combine(Path.GetTempPath(), "gestureclip-macro-edit-tests", Guid.NewGuid().ToString("N"));
        var otherRoot = Path.Combine(Path.GetTempPath(), "gestureclip-macro-edit-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new MacroFileStore(new AppPathProvider(targetRoot));
            var path = await store.SaveAsync(new RecordedMacro { Name = "原始", Events = Events(0, 100) });

            var edited = new RecordedMacro
            {
                Name = "已编辑",
                Events = MacroEditOperations.MoveUp(Events(0, 100, 300), 2)
            };
            await store.SaveExistingAsync(path, edited);

            var loaded = await store.LoadAsync(path);
            Assert.Equal("已编辑", loaded.Name);
            Assert.Equal([1, 3, 2], loaded.Events.Select(item => item.Code).ToArray());

            var imported = await store.ImportAsync([edited, new RecordedMacro { Name = "新增", Events = Events(0, 50) }]);
            Assert.Equal(1, imported);
            Assert.Equal(2, (await store.ReadAllAsync()).Count);
            Assert.Equal(0, await store.ImportAsync([edited]));
        }
        finally
        {
            foreach (var root in new[] { targetRoot, otherRoot })
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }
    }

    private static IReadOnlyList<MacroEvent> Events(params long[] offsetsMs)
    {
        var events = new List<MacroEvent>();
        for (var index = 0; index < offsetsMs.Length; index++)
        {
            events.Add(new MacroEvent
            {
                Kind = MacroEventKind.KeyDown,
                Code = (uint)(index + 1),
                OffsetTicks = offsetsMs[index] * Ms
            });
        }

        return events;
    }

    private static void AssertOffsetsNonDecreasing(IReadOnlyList<MacroEvent> events)
    {
        for (var index = 1; index < events.Count; index++)
        {
            Assert.True(events[index].OffsetTicks >= events[index - 1].OffsetTicks);
        }
    }
}
