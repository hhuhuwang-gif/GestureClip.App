namespace GestureClip.Core.Gestures;

public readonly record struct GestureResult(string? Pattern, bool IsValid)
{
    public static GestureResult Invalid(string? pattern = null) => new(pattern, false);
}
