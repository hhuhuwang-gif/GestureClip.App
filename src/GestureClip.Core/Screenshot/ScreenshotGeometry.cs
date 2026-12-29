namespace GestureClip.Core.Screenshot;

public static class ScreenshotGeometry
{
    public const double MinimumSelectionSize = 3;

    /// <summary>Normalize a dragged rectangle so width/height are non-negative.</summary>
    public static ScreenshotRect Normalize(double x1, double y1, double x2, double y2)
    {
        var left = Math.Min(x1, x2);
        var top = Math.Min(y1, y2);
        var width = Math.Abs(x2 - x1);
        var height = Math.Abs(y2 - y1);
        if (width < MinimumSelectionSize || height < MinimumSelectionSize)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(
            (int)Math.Round(left, MidpointRounding.AwayFromZero),
            (int)Math.Round(top, MidpointRounding.AwayFromZero),
            (int)Math.Round(width, MidpointRounding.AwayFromZero),
            (int)Math.Round(height, MidpointRounding.AwayFromZero));
    }

    /// <summary>Clamp a rectangle to the intersection with bounds.</summary>
    public static ScreenshotRect Clamp(ScreenshotRect rect, ScreenshotRect bounds)
    {
        if (rect.IsEmpty || bounds.IsEmpty)
        {
            return ScreenshotRect.Empty;
        }

        var left = Math.Max(rect.X, bounds.X);
        var top = Math.Max(rect.Y, bounds.Y);
        var right = Math.Min(rect.Right, bounds.Right);
        var bottom = Math.Min(rect.Bottom, bounds.Bottom);
        if (right <= left || bottom <= top)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Map a selection in overlay coordinates (DIPs) into bitmap pixels.
    /// The overlay displays the full virtual-screen capture stretched to its size,
    /// so this ratio mapping stays correct across DPI scaling.
    /// </summary>
    public static ScreenshotRect MapSelection(
        double x1,
        double y1,
        double x2,
        double y2,
        double overlayWidth,
        double overlayHeight,
        int bitmapWidth,
        int bitmapHeight)
    {
        if (overlayWidth <= 0 || overlayHeight <= 0 || bitmapWidth <= 0 || bitmapHeight <= 0)
        {
            return ScreenshotRect.Empty;
        }

        var leftDip = Math.Clamp(Math.Min(x1, x2), 0, overlayWidth);
        var topDip = Math.Clamp(Math.Min(y1, y2), 0, overlayHeight);
        var rightDip = Math.Clamp(Math.Max(x1, x2), 0, overlayWidth);
        var bottomDip = Math.Clamp(Math.Max(y1, y2), 0, overlayHeight);
        if (rightDip - leftDip < MinimumSelectionSize || bottomDip - topDip < MinimumSelectionSize)
        {
            return ScreenshotRect.Empty;
        }

        var left = (int)Math.Floor(leftDip / overlayWidth * bitmapWidth);
        var top = (int)Math.Floor(topDip / overlayHeight * bitmapHeight);
        var right = (int)Math.Ceiling(rightDip / overlayWidth * bitmapWidth);
        var bottom = (int)Math.Ceiling(bottomDip / overlayHeight * bitmapHeight);
        left = Math.Clamp(left, 0, bitmapWidth);
        top = Math.Clamp(top, 0, bitmapHeight);
        right = Math.Clamp(right, 0, bitmapWidth);
        bottom = Math.Clamp(bottom, 0, bitmapHeight);
        if (right <= left || bottom <= top)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(left, top, right - left, bottom - top);
    }

    /// <summary>Translate an absolute screen rectangle into coordinates relative to the capture bounds.</summary>
    public static ScreenshotRect ToCaptureBounds(ScreenshotRect screenRect, ScreenshotRect captureBounds)
    {
        var clamped = Clamp(screenRect, captureBounds);
        if (clamped.IsEmpty)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(
            clamped.X - captureBounds.X,
            clamped.Y - captureBounds.Y,
            clamped.Width,
            clamped.Height);
    }

    /// <summary>
    /// Inverse of <see cref="MapScreenRectToBitmap"/>: map a bitmap-pixel rectangle
    /// from a full virtual-screen capture back into absolute screen coordinates.
    /// </summary>
    public static ScreenshotRect MapBitmapRectToScreenRect(
        ScreenshotRect bitmapRect,
        ScreenshotRect virtualScreen,
        int bitmapWidth,
        int bitmapHeight)
    {
        if (bitmapRect.IsEmpty || virtualScreen.IsEmpty || bitmapWidth <= 0 || bitmapHeight <= 0)
        {
            return ScreenshotRect.Empty;
        }

        var clamped = Clamp(bitmapRect, new ScreenshotRect(0, 0, bitmapWidth, bitmapHeight));
        if (clamped.IsEmpty)
        {
            return ScreenshotRect.Empty;
        }

        var left = (int)Math.Floor((double)clamped.X / bitmapWidth * virtualScreen.Width);
        var top = (int)Math.Floor((double)clamped.Y / bitmapHeight * virtualScreen.Height);
        var right = (int)Math.Ceiling((double)clamped.Right / bitmapWidth * virtualScreen.Width);
        var bottom = (int)Math.Ceiling((double)clamped.Bottom / bitmapHeight * virtualScreen.Height);
        left = Math.Clamp(left, 0, virtualScreen.Width);
        top = Math.Clamp(top, 0, virtualScreen.Height);
        right = Math.Clamp(right, 0, virtualScreen.Width);
        bottom = Math.Clamp(bottom, 0, virtualScreen.Height);
        if (right <= left || bottom <= top)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(
            virtualScreen.X + left,
            virtualScreen.Y + top,
            right - left,
            bottom - top);
    }

    /// <summary>
    /// Map an absolute screen rectangle (for example a window from FindWindowAtCursor)
    /// into bitmap pixel coordinates of a full virtual-screen capture.
    /// </summary>
    public static ScreenshotRect MapScreenRectToBitmap(
        ScreenshotRect screenRect,
        ScreenshotRect virtualScreen,
        int bitmapWidth,
        int bitmapHeight)
    {
        if (screenRect.IsEmpty || virtualScreen.IsEmpty || bitmapWidth <= 0 || bitmapHeight <= 0)
        {
            return ScreenshotRect.Empty;
        }

        var relative = ToCaptureBounds(screenRect, virtualScreen);
        if (relative.IsEmpty)
        {
            return ScreenshotRect.Empty;
        }

        var left = (int)Math.Floor((double)relative.X / virtualScreen.Width * bitmapWidth);
        var top = (int)Math.Floor((double)relative.Y / virtualScreen.Height * bitmapHeight);
        var right = (int)Math.Ceiling((double)relative.Right / virtualScreen.Width * bitmapWidth);
        var bottom = (int)Math.Ceiling((double)relative.Bottom / virtualScreen.Height * bitmapHeight);
        left = Math.Clamp(left, 0, bitmapWidth);
        top = Math.Clamp(top, 0, bitmapHeight);
        right = Math.Clamp(right, 0, bitmapWidth);
        bottom = Math.Clamp(bottom, 0, bitmapHeight);
        if (right <= left || bottom <= top)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(left, top, right - left, bottom - top);
    }

    /// <summary>Convert a selection relative to the full capture into a cropped bitmap rectangle.</summary>
    public static ScreenshotRect ToBitmapRect(
        ScreenshotRect screenRect,
        ScreenshotRect captureBounds,
        double overlayWidth,
        double overlayHeight)
    {
        var relative = ToCaptureBounds(screenRect, captureBounds);
        if (relative.IsEmpty)
        {
            return ScreenshotRect.Empty;
        }

        return Clamp(relative, new ScreenshotRect(0, 0, captureBounds.Width, captureBounds.Height));
    }
}
