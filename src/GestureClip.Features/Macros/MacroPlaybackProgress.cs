namespace GestureClip.Features.Macros;

// Shared by the playback worker and UI timer; input events never enqueue UI work.
public sealed class MacroPlaybackProgress
{
    private int _completedEvents;
    private int _completedRepetitions;
    public int CompletedEvents => Volatile.Read(ref _completedEvents);
    public int CompletedRepetitions => Volatile.Read(ref _completedRepetitions);
    internal void Advance() => Interlocked.Increment(ref _completedEvents);
    internal void CompleteRepetition() => Interlocked.Increment(ref _completedRepetitions);
}
