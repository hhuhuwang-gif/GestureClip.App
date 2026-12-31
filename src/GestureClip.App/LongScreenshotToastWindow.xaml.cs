using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GestureClip.App.Services.Screenshot;

namespace GestureClip.App;

public partial class LongScreenshotToastWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer = new();
    private readonly TimeSpan _autoCloseDelay;
    private bool _dismissing;

    public LongScreenshotToastWindow(LongScreenshotToastContent content)
    {
        InitializeComponent();
        TitleText.Text = content.Title;
        DetailText.Text = content.Detail;
        BadgeText.Text = content.Badge;

        var accent = content.IsSuccess
            ? System.Windows.Media.Color.FromRgb(0x16, 0xA3, 0x4A)
            : System.Windows.Media.Color.FromRgb(0xDC, 0x26, 0x26);
        var accentBrush = new SolidColorBrush(accent);
        BadgeText.Foreground = accentBrush;
        ProgressBar.Fill = accentBrush;
        StatusBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(
            content.IsSuccess ? (byte)0x24 : (byte)0x20,
            accent.R,
            accent.G,
            accent.B));

        _autoCloseDelay = content.AutoCloseDelay;
        _autoCloseTimer.Interval = _autoCloseDelay;
        _autoCloseTimer.Tick += (_, _) => BeginDismiss();
        Loaded += OnLoaded;
        Closed += (_, _) => _autoCloseTimer.Stop();
        MouseLeftButtonDown += (_, _) => BeginDismiss();
        Opacity = 0;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left + 8, area.Right - ActualWidth - 8);
        Top = Math.Max(area.Top + 8, area.Bottom - ActualHeight - 8);

        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        ProgressScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1, 0, _autoCloseDelay) { FillBehavior = FillBehavior.HoldEnd });
        _autoCloseTimer.Start();
    }

    private void BeginDismiss()
    {
        if (_dismissing)
        {
            return;
        }

        _dismissing = true;
        _autoCloseTimer.Stop();
        var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160));
        fadeOut.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fadeOut);
    }
}
