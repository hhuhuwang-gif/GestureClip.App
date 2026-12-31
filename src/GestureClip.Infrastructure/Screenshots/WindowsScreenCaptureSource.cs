using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Screenshot;
using Microsoft.Extensions.Logging;

namespace GestureClip.Infrastructure.Screenshots;

public sealed class WindowsScreenCaptureSource : IScreenCaptureSource
{
    private const int BytesPerPixel = 4;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExLayered = 0x00080000L;
    private const uint LwaAlpha = 0x00000002;
    private const int DwmwaCloaked = 14;
    private static readonly string[] ShellWindowClasses =
    [
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "ForegroundStaging",
        "MultitaskingViewFrame"
    ];

    private readonly ILogger<WindowsScreenCaptureSource> _logger;

    public WindowsScreenCaptureSource(ILogger<WindowsScreenCaptureSource> logger)
    {
        _logger = logger;
    }

    public double GetCaptureScaleFactor()
    {
        try
        {
            var dpi = GetDpiForSystem();
            return dpi >= 96 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    public ScreenshotRect GetVirtualScreenBounds()
    {
        var x = GetSystemMetrics(SmXVirtualScreen);
        var y = GetSystemMetrics(SmYVirtualScreen);
        var width = GetSystemMetrics(SmCxVirtualScreen);
        var height = GetSystemMetrics(SmCyVirtualScreen);
        if (width <= 0 || height <= 0)
        {
            return ScreenshotRect.Empty;
        }

        return new ScreenshotRect(x, y, width, height);
    }

    public byte[]? CapturePng(ScreenshotRect bounds)
    {
        if (bounds.IsEmpty)
        {
            return null;
        }

        try
        {
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(
                    bounds.X,
                    bounds.Y,
                    0,
                    0,
                    new Size(bounds.Width, bounds.Height),
                    CopyPixelOperation.SourceCopy);
            }

            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Screen capture failed. X={X} Y={Y} Width={Width} Height={Height}",
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height);
            return null;
        }
    }

    public byte[]? CaptureBgra(ScreenshotRect bounds, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bounds.IsEmpty)
        {
            return null;
        }

        try
        {
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(
                    bounds.X,
                    bounds.Y,
                    0,
                    0,
                    new Size(bounds.Width, bounds.Height),
                    CopyPixelOperation.SourceCopy);
            }

            var stride = bounds.Width * BytesPerPixel;
            var data = bitmap.LockBits(
                new Rectangle(0, 0, bounds.Width, bounds.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new byte[stride * bounds.Height];
                if (data.Stride == stride)
                {
                    Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                }
                else
                {
                    for (var y = 0; y < bounds.Height; y++)
                    {
                        Marshal.Copy(
                            IntPtr.Add(data.Scan0, y * data.Stride),
                            pixels,
                            y * stride,
                            stride);
                    }
                }

                width = bounds.Width;
                height = bounds.Height;
                return pixels;
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Raw screen capture failed. X={X} Y={Y} Width={Width} Height={Height}",
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height);
            return null;
        }
    }

    public ScreenshotRect? FindWindowAtCursor()
    {
        if (!GetCursorPos(out var cursor))
        {
            return null;
        }

        var selfProcessId = Environment.ProcessId;
        ScreenshotRect? found = null;
        EnumWindows((hwnd, _) =>
        {
            if (!IsCandidateWindow(hwnd, selfProcessId))
            {
                return true;
            }

            if (!GetWindowRect(hwnd, out var rect))
            {
                return true;
            }

            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            if (width <= 1 || height <= 1 ||
                cursor.X < rect.Left || cursor.X >= rect.Right ||
                cursor.Y < rect.Top || cursor.Y >= rect.Bottom)
            {
                return true;
            }

            found = new ScreenshotRect(rect.Left, rect.Top, width, height);
            return false;
        }, IntPtr.Zero);

        return found;
    }

    public bool ActivateWindowAt(int x, int y)
    {
        try
        {
            var point = new Point { X = x, Y = y };
            var hwnd = WindowFromPoint(point);
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            var root = GetAncestor(hwnd, GaRoot);
            if (root != IntPtr.Zero)
            {
                hwnd = root;
            }

            GetWindowThreadProcessId(hwnd, out var processId);
            if (processId == Environment.ProcessId)
            {
                _logger.LogDebug("Wheel target belongs to GestureClip; skipping foreground activation. X={X} Y={Y}", x, y);
                return false;
            }

            if (GetForegroundWindow() == hwnd)
            {
                return true;
            }

            if (SetForegroundWindow(hwnd))
            {
                return true;
            }

            // Windows blocks SetForegroundWindow from a background process. Attach to
            // the current foreground thread's input queue and retry so the wheel input
            // below goes to the window under the selection instead of our own window.
            var foreground = GetForegroundWindow();
            var foregroundThread = foreground == IntPtr.Zero
                ? 0
                : GetWindowThreadProcessId(foreground, out _);
            var currentThread = GetCurrentThreadId();
            var attached = foregroundThread != 0 &&
                           foregroundThread != currentThread &&
                           AttachThreadInput(currentThread, foregroundThread, true);
            try
            {
                BringWindowToTop(hwnd);
                if (SetForegroundWindow(hwnd))
                {
                    return true;
                }
            }
            finally
            {
                if (attached)
                {
                    AttachThreadInput(currentThread, foregroundThread, false);
                }
            }

            _logger.LogDebug(
                "Could not bring the window under the selection to the foreground. X={X} Y={Y}",
                x,
                y);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Activating window at point failed. X={X} Y={Y}", x, y);
            return false;
        }
    }

    private static bool IsCandidateWindow(IntPtr hwnd, int selfProcessId)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return false;
        }

        GetWindowThreadProcessId(hwnd, out var processId);
        if (processId == selfProcessId)
        {
            return false;
        }

        var className = GetWindowClassName(hwnd);
        if (ShellWindowClasses.Contains(className, StringComparer.Ordinal))
        {
            return false;
        }

        var exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        if ((exStyle & WsExToolWindow) != 0 || (exStyle & WsExTransparent) != 0)
        {
            return false;
        }

        if ((exStyle & WsExLayered) != 0 &&
            GetLayeredWindowAttributes(hwnd, out _, out var alpha, out var flags) &&
            (flags & LwaAlpha) != 0 &&
            alpha == 0)
        {
            return false;
        }

        if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, Marshal.SizeOf<int>()) == 0 &&
            cloaked != 0)
        {
            return false;
        }

        return true;
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var builder = new StringBuilder(256);
        return GetClassName(hwnd, builder, builder.Capacity) > 0 ? builder.ToString() : "";
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private const uint GaRoot = 2;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hwnd);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint colorKey, out byte alpha, out uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
