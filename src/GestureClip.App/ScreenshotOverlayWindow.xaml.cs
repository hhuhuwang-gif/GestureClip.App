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

    private const string DefaultHintText =
        "拖动框选区域，选好后可选完成 / 长截图 / 重选 / 窗口截图；单击直接捕获窗口；Esc / 右键取消";

    private const string WindowPickHintText = "点击要截取的窗口；Esc / 右键取消";

    private const int HoverCheckIntervalMs = 60;

    private readonly ScreenshotRect _virtualScreen;
    private readonly Func<ScreenshotRect?>? _windowAtCursorProvider;
    private Point _startPoint;
    private Point _currentPoint;
    private bool _dragging;
    private bool _windowPickMode;
    private ScreenshotRect? _selection;
    private ScreenshotRect? _hoverWindow;
    private long _lastHoverCheck;

    public ScreenshotOverlayWindow(
        byte[] fullScreenshotPng,
        ScreenshotRect virtualScreen = default,
        Func<ScreenshotRect?>? windowAtCursorProvider = null)
    {
        InitializeComponent();
        var bitmap = ClipboardImageFactory.CreateFrozenBitmapImage(fullScreenshotPng);
        BitmapWidth = bitmap.PixelWidth;
        BitmapHeight = bitmap.PixelHeight;
        PreviewImage.Source = bitmap;
        SelectionBorder.BorderBrush = AccentBrush;
        _virtualScreen = virtualScreen;
        _windowAtCursorProvider = windowAtCursorProvider;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Loaded += (_, _) => UpdateHoverAtCursor();
    }

    public int BitmapWidth { get; }

    public int BitmapHeight { get; }

    public bool IsCancelled { get; private set; } = false;

    public bool IsWindowClick { get; private set; }

    public ScreenshotSelectionAction Action { get; private set; } = ScreenshotSelectionAction.Finish;

    public ScreenshotRect? SelectionInBitmapPixels => _selection;

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelSelection();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && !_windowPickMode)
        {
            if (_selection is { IsEmpty: false })
            {
                FinishSelection();
                e.Handled = true;
            }
            else if (_hoverWindow is { IsEmpty: false })
            {
                AcceptWindowClick();
                e.Handled = true;
            }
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

        if (IsWithinActionToolbar(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (_windowPickMode)
        {
            AcceptWindowClick();
            e.Handled = true;
            return;
        }

        if (_selection is not null)
        {
            ResetSelection();
        }

        _startPoint = ClampToOverlay(e.GetPosition(RootGrid));
        _currentPoint = _startPoint;
        _dragging = true;
        ClearHover();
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
            if (_selection is null && !_windowPickMode)
            {
                var now = Environment.TickCount64;
                if (now - _lastHoverCheck >= HoverCheckIntervalMs)
                {
                    _lastHoverCheck = now;
                    UpdateHoverAtCursor();
                }
            }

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
            AcceptWindowClick();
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
            ResetSelection();
            e.Handled = true;
            return;
        }

        _selection = selection;
        ClearHover();
        UpdateSelectionVisual();
        ShowActionToolbar();
        e.Handled = true;
    }

    private void FinishButton_Click(object sender, RoutedEventArgs e) => FinishSelection();

    private void LongButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selection is not { IsEmpty: false })
        {
            return;
        }

        Accept(ScreenshotSelectionAction.Long, windowClick: false);
    }

    private void ReselectButton_Click(object sender, RoutedEventArgs e)
    {
        ResetSelection();
        HintPanel.Visibility = Visibility.Visible;
        HintText.Text = DefaultHintText;
    }

    private void WindowButton_Click(object sender, RoutedEventArgs e)
    {
        _selection = null;
        _windowPickMode = true;
        ClearHover();
        ClearSelectionVisual();
        HintText.Text = WindowPickHintText;
        HintPanel.Visibility = Visibility.Visible;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => CancelSelection();

    private void FinishSelection()
    {
        if (_selection is not { IsEmpty: false })
        {
            return;
        }

        Accept(ScreenshotSelectionAction.Finish, windowClick: false);
    }

    private void AcceptWindowClick() =>
        Accept(ScreenshotSelectionAction.Finish, windowClick: true);

    private void Accept(ScreenshotSelectionAction action, bool windowClick)
    {
        Action = action;
        IsWindowClick = windowClick;
        IsCancelled = false;
        if (windowClick)
        {
            _selection = null;
        }

        if (IsVisible)
        {
            DialogResult = true;
        }

        Close();
    }

    private void CancelSelection()
    {
        _dragging = false;
        ReleaseMouseCapture();
        IsCancelled = true;
        IsWindowClick = false;
        _selection = null;
        if (IsVisible)
        {
            DialogResult = false;
        }

        Close();
    }

    private void ResetSelection()
    {
        _dragging = false;
        _selection = null;
        ClearHover();
        ActionToolbar.Visibility = Visibility.Collapsed;
        SizePanel.Visibility = Visibility.Collapsed;
        ClearSelectionVisual();
    }

    private void UpdateHoverAtCursor()
    {
        if (_windowAtCursorProvider is null || _virtualScreen.IsEmpty || BitmapWidth <= 0 || BitmapHeight <= 0)
        {
            return;
        }

        var windowRect = _windowAtCursorProvider();
        if (windowRect is null || windowRect.Value.IsEmpty)
        {
            ClearHover();
            return;
        }

        var bitmapRect = ScreenshotGeometry.MapScreenRectToBitmap(
            windowRect.Value,
            _virtualScreen,
            BitmapWidth,
            BitmapHeight);
        if (bitmapRect.IsEmpty)
        {
            ClearHover();
            return;
        }

        _hoverWindow = bitmapRect;
        UpdateHoverVisual();
    }

    private void UpdateHoverVisual()
    {
        if (_hoverWindow is not { IsEmpty: false } bitmapRect)
        {
            return;
        }

        var totalWidth = Math.Max(1, RootGrid.ActualWidth);
        var totalHeight = Math.Max(1, RootGrid.ActualHeight);
        var left = bitmapRect.X * totalWidth / BitmapWidth;
        var top = bitmapRect.Y * totalHeight / BitmapHeight;
        var width = Math.Max(1, bitmapRect.Width * totalWidth / BitmapWidth);
        var height = Math.Max(1, bitmapRect.Height * totalHeight / BitmapHeight);
        Placement(HoverBorder, left, top, width, height);
        HoverBorder.Visibility = Visibility.Visible;

        HoverText.Text = $"点击截取此窗口  {bitmapRect.Width} × {bitmapRect.Height}";
        HoverPanel.Visibility = Visibility.Visible;
        HoverPanel.Margin = new Thickness(
            Math.Clamp(left, 4, Math.Max(4, totalWidth - 220)),
            Math.Clamp(top + 8, 4, Math.Max(4, totalHeight - 40)),
            0,
            0);
    }

    private void ClearHover()
    {
        _hoverWindow = null;
        HoverBorder.Visibility = Visibility.Collapsed;
        HoverPanel.Visibility = Visibility.Collapsed;
    }

    private void ClearSelectionVisual()
    {
        SelectionBorder.Visibility = Visibility.Collapsed;
        ShadeTop.Visibility = Visibility.Collapsed;
        ShadeBottom.Visibility = Visibility.Collapsed;
        ShadeLeft.Visibility = Visibility.Collapsed;
        ShadeRight.Visibility = Visibility.Collapsed;
        ActionToolbar.Visibility = Visibility.Collapsed;
        SizePanel.Visibility = Visibility.Collapsed;
    }

    private void ShowActionToolbar()
    {
        ActionToolbar.Visibility = Visibility.Visible;
        ActionToolbar.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var toolbarSize = ActionToolbar.DesiredSize;
        var totalWidth = Math.Max(1, RootGrid.ActualWidth);
        var totalHeight = Math.Max(1, RootGrid.ActualHeight);

        var left = Math.Min(_startPoint.X, _currentPoint.X);
        var top = Math.Min(_startPoint.Y, _currentPoint.Y);
        var right = Math.Max(_startPoint.X, _currentPoint.X);
        var bottom = Math.Max(_startPoint.Y, _currentPoint.Y);

        var toolbarLeft = Math.Clamp(left, 4, Math.Max(4, totalWidth - toolbarSize.Width - 4));
        var toolbarTop = bottom + 8;
        if (toolbarTop + toolbarSize.Height > totalHeight - 4)
        {
            toolbarTop = top - toolbarSize.Height - 8;
        }

        toolbarTop = Math.Clamp(toolbarTop, 4, Math.Max(4, totalHeight - toolbarSize.Height - 4));
        ActionToolbar.Margin = new Thickness(toolbarLeft, toolbarTop, 0, 0);
    }

    private bool IsWithinActionToolbar(DependencyObject? source)
    {
        while (source is not null)
        {
            if (ReferenceEquals(source, ActionToolbar))
            {
                return true;
            }

            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }

        return false;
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
