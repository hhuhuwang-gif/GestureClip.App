using System.Windows;
using GestureClip.Core.Screenshot;

namespace GestureClip.App;

public partial class ScrollScreenshotPromptWindow : Window
{
    public ScrollScreenshotPromptWindow(int capturedFrames, int currentHeight)
    {
        InitializeComponent();
        StatusText.Text = $"已截取 {capturedFrames} 张画面，当前高度 {currentHeight} px。";
    }

    public ManualScrollDecision Decision { get; private set; } = ManualScrollDecision.Cancel;

    private void OnContinueClick(object sender, RoutedEventArgs e)
    {
        Decision = ManualScrollDecision.Continue;
        DialogResult = true;
        Close();
    }

    private void OnFinishClick(object sender, RoutedEventArgs e)
    {
        Decision = ManualScrollDecision.Finish;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Decision = ManualScrollDecision.Cancel;
        DialogResult = false;
        Close();
    }
}
