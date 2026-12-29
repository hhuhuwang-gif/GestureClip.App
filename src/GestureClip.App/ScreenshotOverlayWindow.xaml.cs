using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GestureClip.Core.Screenshot;
using Point = System.Windows.Point;
using GestureClip.Infrastructure.Clipboard;

namespace GestureClip.App;

public partial class ScreenshotOverlayWindow : Window
{
    private static readonly System.Windows.Media.Brush AccentBrush =
        new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E));

    private Point _startPoint;
    private Point _currentPoint;
    private bool _dragging;

    public ScreenshotOverlayWindow(byte[] fullScreenshotPng)
    {
        InitializeComponent();
        var bitmap = ClipboardImageFactory.CreateFrozenBitmapImage(fullScreenshotPng);
        BitmapWidth = bitmap.PixelWidth;
        BitmapHeight = bitmap.PixelHeight;
        PreviewImage.Source = bitmap;
        SelectionBorder.BorderBrush = AccentBrush;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    public int BitmapWidth { get; }

    public int BitmapHeight { get; }

    public bool IsCancelled { get; private set; } = true;

    public bool IsWindowClick { get; private set; }

    public ScreenshotRect? SelectionInBitmapPixels { get; private set; }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelSelection();
            e.Handled = true;
        }
    }

    private void OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        CancelSelection();
        e.Handled = true;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _startPoint = ClampToOverlay(e.GetPosition(RootGrid));
        _currentPoint = _startPoint;
        _dragging = true;
        HintPanel.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelectionVisual();
        e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _currentPoint = ClampToOverlay(e.GetPosition(RootGrid));
        UpdateSelectionVisual();
        e.Handled = true;
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        _dragging = false;
        ReleaseMouseCapture();
        _currentPoint = ClampToOverlay(e.GetPosition(RootGrid));

        var width = Math.Abs(_currentPoint.X - _startPoint.X);
        var height = Math.Abs(_currentPoint.Y - _startPoint.Y);
        if (width < ScreenshotGeometry.MinimumSelectionSize ||
            height < ScreenshotGeometry.MinimumSelectionSize)
        {
            IsWindowClick = true;
            IsCancelled = false;
            SelectionInBitmapPixels = null;
            DialogResult = true;
            Close();
            e.Handled = true;
            return;
        }

        var selection = ScreenshotGeometry.MapSelection(
            _startPoint.X,
            _startPoint.Y,
            _currentPoint.X,
            _currentPoint.Y,
            RootGrid.ActualWidth,
            RootGrid.ActualHeight,
            BitmapWidth,
            BitmapHeight);
        if (selection.IsEmpty)
        {
            CancelSelection();
            e.Handled = true;
            return;
        }

        SelectionInBitmapPixels = selection;
        IsWindowClick = false;
        IsCancelled = false;
        DialogResult = true;
        Close();
        e.Handled = true;
    }

    private void CancelSelection()
    {
        _dragging = false;
        ReleaseMouseCapture();
        IsCancelled = true;
        IsWindowClick = false;
        SelectionInBitmapPixels = null;
        if (IsVisible)
        {
            DialogResult = false;
        }

        Close();
    }

    private Point ClampToOverlay(Point point)
    {
        var width = Math.Max(1, RootGrid.ActualWidth);
        var height = Math.Max(1, RootGrid.ActualHeight);
        return new Point(
            Math.Clamp(point.X, 0, width),
            Math.Clamp(point.Y, 0, height));
    }

    private void UpdateSelectionVisual()
    {
        var left = Math.Min(_startPoint.X, _currentPoint.X);
        var top = Math.Min(_startPoint.Y, _currentPoint.Y);
        var right = Math.Max(_startPoint.X, _currentPoint.X);
        var bottom = Math.Max(_startPoint.Y, _currentPoint.Y);
        var width = Math.Max(0, right - left);
        var height = Math.Max(0, bottom - top);
        var totalWidth = Math.Max(1, RootGrid.ActualWidth);
        var totalHeight = Math.Max(1, RootGrid.ActualHeight);

        PlaceRectangle(ShadeTop, 0, 0, totalWidth, top);
        PlaceRectangle(ShadeBottom, 0, bottom, totalWidth, Math.Max(0, totalHeight - bottom));
        PlaceRectangle(ShadeLeft, 0, top, left, height);
        PlaceRectangle(ShadeRight, right, top, Math.Max(0, totalWidth - right), height);

        Placement(SelectionBorder, left, top, width, height);
        SelectionBorder.Visibility = width > 0 && height > 0 ? Visibility.Visible : Visibility.Collapsed;

        var bitmap = ScreenshotGeometry.MapSelection(
            _startPoint.X,
            _startPoint.Y,
            _currentPoint.X,
            _currentPoint.Y,
            totalWidth,
            totalHeight,
            BitmapWidth,
            BitmapHeight);
        if (!bitmap.IsEmpty)
        {
            SizeText.Text = $"{bitmap.Width} × {bitmap.Height}";
            SizePanel.Visibility = Visibility.Visible;
            SizePanel.Margin = new Thickness(
                Math.Min(left, Math.Max(0, totalWidth - 110)),
                Math.Max(0, top - 34),
                0,
                0);
        }
    }

    private static void PlaceRectangle(System.Windows.Shapes.Rectangle rectangle, double left, double top, double width, double height)
    {
        Placement(rectangle, left, top, width, height);
        rectangle.Visibility = width > 0 && height > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Placement(FrameworkElement element, double left, double top, double width, double height)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        element.Width = Math.Max(0, width);
        element.Height = Math.Max(0, height);
    }
}
