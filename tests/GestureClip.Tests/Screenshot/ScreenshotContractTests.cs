using GestureClip.App.ViewModels;
using GestureClip.Core.Gestures;
using Xunit;

namespace GestureClip.Tests.Screenshot;

public sealed class ScreenshotContractTests
{
    [Fact]
    public void Screenshot_actions_are_exposed_in_gesture_action_catalog()
    {
        Assert.Contains(GestureActionCatalog.DefaultOptions, item => item.Action == BuiltInGestureAction.RegionScreenshot);
        Assert.Contains(GestureActionCatalog.DefaultOptions, item => item.Action == BuiltInGestureAction.WindowScreenshot);
        Assert.Contains(GestureActionCatalog.DefaultOptions, item => item.Action == BuiltInGestureAction.LongScreenshot);
        Assert.Equal("区域截图", GestureActionText.Name(BuiltInGestureAction.RegionScreenshot));
        Assert.Equal("窗口截图", GestureActionText.Name(BuiltInGestureAction.WindowScreenshot));
        Assert.Equal("滚动长截图", GestureActionText.Name(BuiltInGestureAction.LongScreenshot));
    }

    [Fact]
    public void Screenshot_services_and_overlay_cancel_paths_are_wired()
    {
        var appDi = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "DependencyInjection", "AppServiceCollectionExtensions.cs"));
        var featureDi = File.ReadAllText(FindRepositoryFile("src", "GestureClip.Features", "DependencyInjection", "FeaturesServiceCollectionExtensions.cs"));
        var infrastructureDi = File.ReadAllText(FindRepositoryFile("src", "GestureClip.Infrastructure", "DependencyInjection", "InfrastructureServiceCollectionExtensions.cs"));
        var overlayCode = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ScreenshotOverlayWindow.xaml.cs"));
        var selectorCode = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "Services", "Screenshot", "ScreenshotOverlaySelector.cs"));
        var promptCode = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ScrollScreenshotPromptWindow.xaml"));
        var promptWindowCode = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ScrollScreenshotPromptWindow.xaml.cs"));
        var serviceCode = File.ReadAllText(FindRepositoryFile("src", "GestureClip.Features", "Screenshots", "ScreenshotCaptureService.cs"));

        Assert.Contains("IScreenshotRegionSelector, ScreenshotOverlaySelector", appDi);
        Assert.Contains("IScrollScreenshotPrompt, ScrollScreenshotPrompt", appDi);
        Assert.Contains("IScreenshotService, ScreenshotCaptureService", featureDi);
        Assert.Contains("IScreenCaptureSource, WindowsScreenCaptureSource", infrastructureDi);
        Assert.Contains("Key.Escape", overlayCode);
        Assert.Contains("OnPreviewMouseRightButtonDown", overlayCode);
        Assert.Contains("FindWindowAtCursor", selectorCode);
        Assert.Contains("继续截图", promptCode);
        Assert.Contains("完成保存", promptCode);
        Assert.Contains("DRM", promptCode);
        Assert.Contains("Win + Shift + S", promptCode);
        Assert.Contains("手动分段截图", promptCode);
        Assert.Contains("ManualScrollDecision", promptWindowCode);
        Assert.Contains("SynthesizeWheel", serviceCode);
        Assert.Contains("ManualScrollDecision", serviceCode);
        Assert.Contains("LongScreenshotStitcher", serviceCode);
    }

    [Fact]
    public void Screenshot_settings_tray_and_docs_are_wired()
    {
        var settingsXaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml"));
        var settingsHotkeys = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "SettingsWindow.Hotkeys.cs"));
        var settingsScreenshots = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "SettingsWindow.Screenshots.cs"));
        var settingsVm = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ViewModels", "SettingsViewModel.cs"));
        var screenshotVm = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ViewModels", "SettingsViewModel.Screenshots.cs"));
        var tray = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "Services", "TrayIconService.cs"));
        var readme = File.ReadAllText(FindRepositoryFile("README.md"));
        var help = File.ReadAllText(FindRepositoryFile("HELP.md"));
        var knownIssues = File.ReadAllText(FindRepositoryFile("KNOWN_ISSUES.md"));

        Assert.Contains("RegionScreenshotHotkeyText", settingsXaml);
        Assert.Contains("Tag=\"RegionScreenshot\"", settingsXaml);
        Assert.Contains("ScreenshotRegionButton_Click", settingsXaml);
        Assert.Contains("ScreenshotWindowButton_Click", settingsXaml);
        Assert.Contains("ScreenshotLongButton_Click", settingsXaml);
        Assert.Contains("ScreenshotStatusText", settingsXaml);
        Assert.Contains("\"RegionScreenshot\" => \"区域截图\"", settingsHotkeys);
        Assert.Contains("HotkeyDefinition.DefaultRegionScreenshot", settingsHotkeys);
        Assert.Contains("vm.RegionScreenshotHotkeyText", settingsHotkeys);
        Assert.Contains("ScreenshotRegionButton_Click", settingsScreenshots);
        Assert.Contains("ScreenshotWindowButton_Click", settingsScreenshots);
        Assert.Contains("ScreenshotLongButton_Click", settingsScreenshots);
        Assert.Contains("CaptureRegionScreenshotAsync", settingsScreenshots);
        Assert.Contains("CaptureLongScreenshotAsync", settingsScreenshots);
        Assert.Contains("IScreenshotService? screenshotService = null", settingsVm);
        Assert.Contains("HotkeyRegionScreenshotKey", settingsVm);
        Assert.Contains("ScreenshotStatusText", screenshotVm);
        Assert.Contains("HotkeyRegionScreenshotKey", screenshotVm);
        Assert.Contains("IScreenshotService screenshotService", tray);
        Assert.Contains("CaptureLongScreenshotFromTrayAsync", tray);
        Assert.Contains("\"区域截图\"", tray);
        Assert.Contains("\"窗口截图\"", tray);
        Assert.Contains("\"滚动长截图\"", tray);

        foreach (var doc in new[] { readme, help, knownIssues })
        {
            Assert.Contains("滚动长截图", doc);
            Assert.Contains("硬件加速", doc);
            Assert.Contains("DRM", doc);
            Assert.Contains("无限滚动", doc);
            Assert.Contains("动态内容", doc);
        }
    }

    private static string FindRepositoryFile(params string[] segments)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(segments).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate repository file.", Path.Combine(segments));
    }
}
