using System.Windows;
using GestureClip.App.ViewModels;

namespace GestureClip.App;

public partial class SettingsWindow
{
    private async void ScreenshotRegionButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel)
        {
            await viewModel.CaptureRegionScreenshotAsync();
        }
    }

    private async void ScreenshotWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel)
        {
            await viewModel.CaptureWindowScreenshotAsync();
        }
    }

    private async void ScreenshotLongButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel)
        {
            await viewModel.CaptureLongScreenshotAsync();
        }
    }
}
