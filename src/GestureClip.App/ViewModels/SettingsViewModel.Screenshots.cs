using System.Threading;
using System.Threading.Tasks;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Hotkeys;
using GestureClip.Core.Screenshot;
using GestureClip.Core.Settings;

namespace GestureClip.App.ViewModels;

public sealed partial class SettingsViewModel
{
    private readonly IScreenshotService? _screenshotService;
    private string _regionScreenshotHotkeyText = HotkeyDefinition.DefaultRegionScreenshot;
    private string _screenshotStatusText = "支持区域/窗口截图与滚动长截图；结果会写入剪贴板历史。";

    public string RegionScreenshotHotkeyText
    {
        get => _regionScreenshotHotkeyText;
        set
        {
            var hotkey = HotkeyDefinition.TryParse(value, out var parsed)
                ? parsed
                : new HotkeyDefinition(
                    HotkeyModifier.Control | HotkeyModifier.Shift,
                    0x2C,
                    HotkeyDefinition.DefaultRegionScreenshot);

            if (_regionScreenshotHotkeyText == hotkey.DisplayText)
            {
                return;
            }

            _regionScreenshotHotkeyText = hotkey.DisplayText;
            OnPropertyChanged();
            _ = ApplyRegionScreenshotHotkeyAsync(hotkey.DisplayText);
        }
    }

    public string ScreenshotStatusText
    {
        get => _screenshotStatusText;
        set
        {
            if (_screenshotStatusText == value)
            {
                return;
            }

            _screenshotStatusText = value;
            OnPropertyChanged();
        }
    }

    private async Task ApplyRegionScreenshotHotkeyAsync(string hotkeyText)
    {
        await _settingsService.SetAsync(SettingKeys.HotkeyRegionScreenshotKey, hotkeyText, CancellationToken.None);
        RestartGlobalHotkeys();
        HotkeyCaptureStatusText = $"已保存「区域截图」：{hotkeyText}（{HotkeyStatusText}）";
    }

    public Task CaptureRegionScreenshotAsync() => RunScreenshotAsync(async service =>
    {
        var ok = await service.CaptureRegionAsync(CancellationToken.None);
        ScreenshotStatusText = ok
            ? "区域截图已复制到剪贴板。"
            : "未完成区域截图：已取消、正忙碌或捕获失败。";
    });

    public Task CaptureWindowScreenshotAsync() => RunScreenshotAsync(async service =>
    {
        var ok = await service.CaptureWindowAtCursorAsync(CancellationToken.None);
        ScreenshotStatusText = ok
            ? "窗口截图已复制到剪贴板。"
            : "未完成窗口截图：已取消、正忙碌或捕获失败。";
    });

    public Task CaptureLongScreenshotAsync() => RunScreenshotAsync(async service =>
    {
        var result = await service.CaptureLongAsync(CancellationToken.None);
        ScreenshotStatusText = DescribeLongScreenshotResult(result);
    });

    private async Task RunScreenshotAsync(Func<IScreenshotService, Task> action)
    {
        if (_screenshotService is null)
        {
            ScreenshotStatusText = "截图服务不可用，请重启 GestureClip 后再试。";
            return;
        }

        try
        {
            await action(_screenshotService);
        }
        catch (Exception ex)
        {
            ScreenshotStatusText = $"截图失败：{ex.Message}";
        }
    }

    private static string DescribeLongScreenshotResult(LongScreenshotResult result) => result.Reason switch
    {
        LongScreenshotEndReason.Completed =>
            $"滚动长截图已保存到剪贴板：{result.Width}×{result.Height}，共 {result.FrameCount} 帧。",
        LongScreenshotEndReason.NoNewContent =>
            $"滚动长截图已保存到剪贴板（已到底）：{result.Width}×{result.Height}，共 {result.FrameCount} 帧。",
        LongScreenshotEndReason.MaxHeightReached =>
            $"滚动长截图已保存到剪贴板（达到最大高度）：{result.Width}×{result.Height}，共 {result.FrameCount} 帧。",
        LongScreenshotEndReason.Cancelled => "已取消滚动长截图。",
        _ => "滚动长截图失败，请重试、改用手动分段截图或 Win + Shift + S 系统截图。"
    };
}
