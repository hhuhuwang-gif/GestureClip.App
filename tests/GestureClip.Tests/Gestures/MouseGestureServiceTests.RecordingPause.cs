using GestureClip.Core.Abstractions;
using GestureClip.Core.Gestures;
using Xunit;

namespace GestureClip.Tests.Gestures;

public sealed partial class MouseGestureServiceTests
{
    [Fact]
    public async Task Normal_gestures_are_skipped_while_macro_recording_and_resume_afterwards()
    {
        var hook = new FakeLowLevelMouseHook();
        var executor = new FakeMouseGestureActionExecutor();
        var macro = new FakeMacroGestureController { IsRecording = true };
        var service = CreateService(hook, executor, showOverlay: false, macroGestureController: macro);
        await service.StartAsync(CancellationToken.None);
        try
        {
            var start = DateTimeOffset.UtcNow;
            RaiseUpGesture(hook, start);

            await WaitForAsync(() => service.Diagnostics.LastPattern == "U");
            await Task.Delay(50);
            Assert.Empty(executor.Actions);

            macro.IsRecording = false;
            RaiseUpGesture(hook, start.AddMilliseconds(700));

            await WaitForAsync(() => !executor.Actions.IsEmpty);
            Assert.Equal(BuiltInGestureAction.Copy, Assert.Single(executor.Actions));
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    private static void RaiseUpGesture(FakeLowLevelMouseHook hook, DateTimeOffset start)
    {
        hook.Raise(MouseHookEventType.RightButtonDown, 0, 100, time: start);
        for (var step = 1; step <= 4; step++)
        {
            hook.Raise(MouseHookEventType.Move, 0, 100 - step * 25, time: start.AddMilliseconds(step * 12));
        }

        hook.Raise(MouseHookEventType.RightButtonUp, 0, 0, time: start.AddMilliseconds(60));
    }

    private sealed class FakeMacroGestureController : IMacroGestureController
    {
        public bool IsRecording { get; set; }

        public Task ExecuteGestureAsync(BuiltInGestureAction action, GestureExecutionContext context, CancellationToken token) =>
            Task.CompletedTask;
    }
}
