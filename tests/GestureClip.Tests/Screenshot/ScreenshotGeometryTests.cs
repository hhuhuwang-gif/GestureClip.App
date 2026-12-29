using GestureClip.Core.Screenshot;
using Xunit;

namespace GestureClip.Tests.Screenshot;

public sealed class ScreenshotGeometryTests
{
    [Fact]
    public void Normalize_flips_reverse_drag_and_rejects_tiny_selection()
    {
        var rect = ScreenshotGeometry.Normalize(30, 40, 10, 20);

        Assert.Equal(new ScreenshotRect(10, 20, 20, 20), rect);
        Assert.True(ScreenshotGeometry.Normalize(10, 10, 11, 11).IsEmpty);
    }

    [Fact]
    public void MapSelection_maps_overlay_dips_to_bitmap_pixels()
    {
        var rect = ScreenshotGeometry.MapSelection(
            10, 10, 20, 20,
            overlayWidth: 50,
            overlayHeight: 40,
            bitmapWidth: 200,
            bitmapHeight: 160);

        Assert.Equal(new ScreenshotRect(40, 40, 40, 40), rect);
    }

    [Fact]
    public void MapSelection_clamps_to_capture_bounds()
    {
        var rect = ScreenshotGeometry.MapSelection(
            -5, -5, 100, 100,
            overlayWidth: 50,
            overlayHeight: 40,
            bitmapWidth: 200,
            bitmapHeight: 160);

        Assert.Equal(new ScreenshotRect(0, 0, 200, 160), rect);
    }

    [Fact]
    public void MapScreenRectToBitmap_handles_negative_virtual_screen_origin_and_scale()
    {
        var virtualScreen = new ScreenshotRect(-1920, 0, 3840, 1080);
        var window = new ScreenshotRect(-1920, 100, 960, 800);

        var unscaled = ScreenshotGeometry.MapScreenRectToBitmap(window, virtualScreen, 3840, 1080);
        var scaled = ScreenshotGeometry.MapScreenRectToBitmap(window, virtualScreen, 7680, 2160);

        Assert.Equal(new ScreenshotRect(0, 100, 960, 800), unscaled);
        Assert.Equal(new ScreenshotRect(0, 200, 1920, 1600), scaled);
    }

    [Fact]
    public void ToCaptureBounds_translates_and_clamps_screen_rectangle()
    {
        var bounds = new ScreenshotRect(-100, 50, 400, 300);
        var screenRect = new ScreenshotRect(-150, 250, 200, 200);

        var relative = ScreenshotGeometry.ToCaptureBounds(screenRect, bounds);

        Assert.Equal(new ScreenshotRect(0, 200, 150, 100), relative);
    }
}
