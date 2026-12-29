namespace GestureClip.Core.Screenshot;

public readonly record struct ScreenshotRect(int X, int Y, int Width, int Height)
{
    public static ScreenshotRect Empty => default;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public int Right => X + Width;

    public int Bottom => Y + Height;
}
