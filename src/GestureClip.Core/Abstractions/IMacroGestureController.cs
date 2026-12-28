using GestureClip.Core.Gestures;

namespace GestureClip.Core.Abstractions;

public interface IMacroGestureController
{
    /// <summary>True while a macro recording is in progress; normal gestures are paused.</summary>
    bool IsRecording => false;

    Task ExecuteGestureAsync(BuiltInGestureAction action, GestureExecutionContext context, CancellationToken token);
}
