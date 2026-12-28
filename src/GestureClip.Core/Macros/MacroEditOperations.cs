namespace GestureClip.Core.Macros;

/// <summary>Pure editing operations over recorded macro events. All results remain valid for RecordedMacro.Validate().</summary>
public static class MacroEditOperations
{
    public static IReadOnlyList<MacroEvent> RemoveAt(IReadOnlyList<MacroEvent> events, int index)
    {
        // A saved macro must keep at least one step; recording never saves an empty macro either.
        if (events.Count <= 1 || index < 0 || index >= events.Count) return events;
        var list = events.ToList();
        list.RemoveAt(index);
        return Normalize(list);
    }

    public static IReadOnlyList<MacroEvent> MoveUp(IReadOnlyList<MacroEvent> events, int index)
        => Move(events, index, index - 1);

    public static IReadOnlyList<MacroEvent> MoveDown(IReadOnlyList<MacroEvent> events, int index)
        => Move(events, index, index + 1);

    private static IReadOnlyList<MacroEvent> Move(IReadOnlyList<MacroEvent> events, int from, int to)
    {
        if (from < 0 || from >= events.Count || to < 0 || to >= events.Count || from == to) return events;
        var list = events.ToList();
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        return Normalize(list);
    }

    /// <summary>Changes the delay before an event (relative to the previous event) in milliseconds.</summary>
    public static IReadOnlyList<MacroEvent> SetDelayMs(IReadOnlyList<MacroEvent> events, int index, double delayMs)
    {
        if (index < 0 || index >= events.Count) return events;
        var list = events.ToList();
        var previous = index == 0 ? 0L : list[index - 1].OffsetTicks;
        var delayTicks = (long)Math.Round(Math.Clamp(delayMs, 0, 600000) * TimeSpan.TicksPerMillisecond);
        var newOffset = previous + delayTicks;
        list[index] = list[index] with { OffsetTicks = newOffset };
        var delta = newOffset - events[index].OffsetTicks;
        for (var i = index + 1; i < list.Count; i++)
        {
            var shifted = list[i].OffsetTicks + delta;
            if (shifted < list[i - 1].OffsetTicks) shifted = list[i - 1].OffsetTicks;
            list[i] = list[i] with { OffsetTicks = shifted };
        }

        return list;
    }

    public static double GetDelayMs(IReadOnlyList<MacroEvent> events, int index)
    {
        if (index < 0 || index >= events.Count) return 0;
        var previous = index == 0 ? 0L : events[index - 1].OffsetTicks;
        return Math.Max(0, (events[index].OffsetTicks - previous) / (double)TimeSpan.TicksPerMillisecond);
    }

    private static IReadOnlyList<MacroEvent> Normalize(List<MacroEvent> events)
    {
        long previous = 0;
        for (var i = 0; i < events.Count; i++)
        {
            if (events[i].OffsetTicks < previous) events[i] = events[i] with { OffsetTicks = previous };
            previous = events[i].OffsetTicks;
        }

        return events;
    }
}
