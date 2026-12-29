using GestureClip.Core.Abstractions;
using GestureClip.Core.Hotkeys;
using GestureClip.Core.Settings;
using GestureClip.Infrastructure.Hotkeys;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Hotkeys;

public sealed class GlobalHotkeyServiceTests
{
    [Fact]
    public void Start_and_Stop_are_idempotent()
    {
        var registrar = new FakeHotkeyRegistrar();
        var service = CreateService(registrar);

        service.Start();
        service.Start();
        service.Stop();
        service.Stop();

        Assert.Equal(1, registrar.RegisterCount);
        Assert.Equal(1, registrar.QuickActionRegisterCount);
        Assert.Equal(1, registrar.PastePlainRegisterCount);
        Assert.Equal(1, registrar.RegionScreenshotRegisterCount);
        Assert.Equal(1, registrar.UnregisterCount);
        Assert.Equal(1, registrar.QuickActionUnregisterCount);
        Assert.Equal(1, registrar.PastePlainUnregisterCount);
        Assert.Equal(1, registrar.RegionScreenshotUnregisterCount);
    }

    [Fact]
    public void Start_registers_default_ctrl_backtick_hotkey()
    {
        var registrar = new FakeHotkeyRegistrar();
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal("Ctrl + `", registrar.LastHotkeyText);
        Assert.Equal("Ctrl + ` 已注册", service.Status.DisplayText);
    }

    [Fact]
    public void Start_registers_default_quick_action_hotkey()
    {
        var registrar = new FakeHotkeyRegistrar();
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal("Ctrl + Shift + Q", registrar.LastQuickActionHotkeyText);
    }

    [Fact]
    public void Start_registers_default_plain_text_paste_hotkey()
    {
        var registrar = new FakeHotkeyRegistrar();
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal("Ctrl + Shift + V", registrar.LastPastePlainHotkeyText);
    }

    [Fact]
    public void Start_registers_default_region_screenshot_hotkey()
    {
        var registrar = new FakeHotkeyRegistrar();
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal("Ctrl + Shift + PrintScreen", registrar.LastRegionScreenshotHotkeyText);
    }

    [Fact]
    public void Start_falls_back_when_region_screenshot_hotkey_is_occupied()
    {
        var registrar = new FakeHotkeyRegistrar { FailedRegionScreenshotHotkeys = { "Ctrl + Shift + PrintScreen" } };
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal("Ctrl + Alt + PrintScreen", registrar.LastRegionScreenshotHotkeyText);
    }

    [Fact]
    public void Region_screenshot_hotkey_is_skipped_when_disabled()
    {
        var registrar = new FakeHotkeyRegistrar();
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.HotkeyRegionScreenshotEnabled] = false;
        var service = CreateService(registrar, settings: settings);

        service.Start();

        Assert.Equal(0, registrar.RegionScreenshotRegisterCount);
        Assert.Null(registrar.LastRegionScreenshotHotkeyText);
    }

    [Fact]
    public void Start_registers_custom_hotkey_from_settings()
    {
        var registrar = new FakeHotkeyRegistrar();
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.HotkeyOpenClipboardOverlayKey] = "Ctrl+Alt+V";
        var service = CreateService(registrar, settings: settings);

        service.Start();

        Assert.Equal("Ctrl + Alt + V", registrar.LastHotkeyText);
        Assert.Equal("Ctrl + Alt + V 已注册", service.Status.DisplayText);
    }

    [Fact]
    public void Restart_after_setting_change_registers_new_hotkey()
    {
        var registrar = new FakeHotkeyRegistrar();
        var settings = new FakeSettingsService();
        var service = CreateService(registrar, settings: settings);

        service.Start();
        settings.Values[SettingKeys.HotkeyOpenClipboardOverlayKey] = "Ctrl+Alt+V";
        service.Stop();
        service.Start();

        Assert.Equal("Ctrl + Alt + V", registrar.LastHotkeyText);
        Assert.Equal(2, registrar.RegisterCount);
        Assert.Equal(1, registrar.UnregisterCount);
    }

    [Fact]
    public void Register_failure_sets_failed_status()
    {
        var registrar = new FakeHotkeyRegistrar { RegisterResult = false, LastError = 1409 };
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal(HotkeyRegistrationState.Failed, service.Status.State);
        Assert.Equal(1409, service.Status.Win32Error);
    }

    [Fact]
    public void Start_falls_back_when_default_hotkey_is_already_registered()
    {
        var registrar = new FakeHotkeyRegistrar { FailedHotkeys = { "Ctrl + `" } };
        var service = CreateService(registrar);

        service.Start();

        Assert.Equal(HotkeyRegistrationState.Registered, service.Status.State);
        Assert.Equal("Ctrl + ` 被占用，已改用 Ctrl + Alt + V", service.Status.DisplayText);
        Assert.Equal(["Ctrl + `", "Ctrl + Alt + V"], registrar.RegisteredHotkeys);
    }

    [Fact]
    public async Task Hotkey_trigger_toggles_clipboard_overlay()
    {
        var registrar = new FakeHotkeyRegistrar();
        var overlay = new FakeClipboardOverlayService();
        var service = CreateService(registrar, overlay);
        service.Start();

        registrar.RaiseHotkeyPressed();
        await WaitForAsync(() => overlay.ToggleCount == 1);
        registrar.RaiseHotkeyPressed();
        await WaitForAsync(() => overlay.ToggleCount == 2);

        Assert.Equal(2, overlay.ToggleCount);
        Assert.Equal(0, overlay.ShowCount);
    }

    [Fact]
    public async Task Quick_action_hotkey_trigger_toggles_quick_action_center()
    {
        var registrar = new FakeHotkeyRegistrar();
        var quickAction = new FakeQuickActionCenterService();
        var service = CreateService(registrar, quickAction: quickAction);
        service.Start();

        registrar.RaiseQuickActionHotkeyPressed();
        await WaitForAsync(() => quickAction.ToggleCount == 1);
        registrar.RaiseQuickActionHotkeyPressed();
        await WaitForAsync(() => quickAction.ToggleCount == 2);

        Assert.Equal(2, quickAction.ToggleCount);
    }

    [Fact]
    public async Task Plain_text_paste_hotkey_triggers_service()
    {
        var registrar = new FakeHotkeyRegistrar();
        var plainPaste = new FakePlainTextPasteService();
        var service = CreateService(registrar, plainPaste: plainPaste);
        service.Start();

        registrar.RaisePastePlainTextHotkeyPressed();
        await WaitForAsync(() => plainPaste.CallCount == 1);

        Assert.Equal(1, plainPaste.CallCount);
    }

    [Fact]
    public async Task Region_screenshot_hotkey_triggers_capture_service()
    {
        var registrar = new FakeHotkeyRegistrar();
        var screenshot = new FakeScreenshotService();
        var service = CreateService(registrar, screenshot: screenshot);
        service.Start();

        registrar.RaiseRegionScreenshotHotkeyPressed();
        await WaitForAsync(() => screenshot.RegionCount == 1);

        Assert.Equal(1, screenshot.RegionCount);
        Assert.Equal(0, screenshot.WindowCount);
    }

    private static GlobalHotkeyService CreateService(
        FakeHotkeyRegistrar registrar,
        FakeClipboardOverlayService? overlay = null,
        FakeSettingsService? settings = null,
        FakeQuickActionCenterService? quickAction = null,
        FakePlainTextPasteService? plainPaste = null,
        FakeScreenshotService? screenshot = null)
    {
        return new GlobalHotkeyService(
            registrar,
            overlay ?? new FakeClipboardOverlayService(),
            quickAction ?? new FakeQuickActionCenterService(),
            plainPaste ?? new FakePlainTextPasteService(),
            screenshot ?? new FakeScreenshotService(),
            settings ?? new FakeSettingsService(),
            NullLogger<GlobalHotkeyService>.Instance);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(2);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    private sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
    {
        public event EventHandler? HotkeyPressed;
        public event EventHandler? QuickActionHotkeyPressed;
        public event EventHandler? PastePlainTextHotkeyPressed;
        public event EventHandler? RegionScreenshotHotkeyPressed;
        public bool RegisterResult { get; set; } = true;
        public int LastError { get; set; }
        public int RegisterCount { get; private set; }
        public int UnregisterCount { get; private set; }
        public int QuickActionRegisterCount { get; private set; }
        public int QuickActionUnregisterCount { get; private set; }
        public int PastePlainRegisterCount { get; private set; }
        public int PastePlainUnregisterCount { get; private set; }
        public int RegionScreenshotRegisterCount { get; private set; }
        public int RegionScreenshotUnregisterCount { get; private set; }
        public List<string> FailedRegionScreenshotHotkeys { get; } = [];
        public string? LastRegionScreenshotHotkeyText { get; private set; }
        public string? LastHotkeyText { get; private set; }
        public string? LastQuickActionHotkeyText { get; private set; }
        public string? LastPastePlainHotkeyText { get; private set; }
        public List<string> FailedHotkeys { get; } = [];
        public List<string> RegisteredHotkeys { get; } = [];

        public bool RegisterOpenClipboardHotkey(HotkeyDefinition hotkey)
        {
            RegisterCount++;
            LastHotkeyText = hotkey.DisplayText;
            RegisteredHotkeys.Add(hotkey.DisplayText);
            if (FailedHotkeys.Contains(hotkey.DisplayText, StringComparer.Ordinal))
            {
                LastError = 1409;
                return false;
            }

            return RegisterResult;
        }

        public void UnregisterOpenClipboardHotkey()
        {
            UnregisterCount++;
        }

        public bool RegisterOpenQuickActionHotkey(HotkeyDefinition hotkey)
        {
            QuickActionRegisterCount++;
            LastQuickActionHotkeyText = hotkey.DisplayText;
            return true;
        }

        public void UnregisterOpenQuickActionHotkey()
        {
            QuickActionUnregisterCount++;
        }

        public bool RegisterPastePlainTextHotkey(HotkeyDefinition hotkey)
        {
            PastePlainRegisterCount++;
            LastPastePlainHotkeyText = hotkey.DisplayText;
            return true;
        }

        public void UnregisterPastePlainTextHotkey()
        {
            PastePlainUnregisterCount++;
        }

        public bool RegisterRegionScreenshotHotkey(HotkeyDefinition hotkey)
        {
            RegionScreenshotRegisterCount++;
            LastRegionScreenshotHotkeyText = hotkey.DisplayText;
            if (FailedRegionScreenshotHotkeys.Contains(hotkey.DisplayText, StringComparer.Ordinal))
            {
                LastError = 1409;
                return false;
            }

            return true;
        }

        public void UnregisterRegionScreenshotHotkey()
        {
            RegionScreenshotUnregisterCount++;
        }

        public event EventHandler? PasteQueueHotkeyPressed;
        public int PasteQueueRegisterCount { get; private set; }
        public int PasteQueueUnregisterCount { get; private set; }

        public bool RegisterPasteQueueHotkey(HotkeyDefinition hotkey)
        {
            PasteQueueRegisterCount++;
            return true;
        }

        public void UnregisterPasteQueueHotkey()
        {
            PasteQueueUnregisterCount++;
        }

        public void RaisePasteQueueHotkeyPressed() => PasteQueueHotkeyPressed?.Invoke(this, EventArgs.Empty);

        public int GetLastError() => LastError;

        public void RaiseHotkeyPressed() => HotkeyPressed?.Invoke(this, EventArgs.Empty);

        public void RaiseQuickActionHotkeyPressed() => QuickActionHotkeyPressed?.Invoke(this, EventArgs.Empty);

        public void RaisePastePlainTextHotkeyPressed() => PastePlainTextHotkeyPressed?.Invoke(this, EventArgs.Empty);

        public void RaiseRegionScreenshotHotkeyPressed() => RegionScreenshotHotkeyPressed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class FakeSettingsService : ISettingsService
    {
        public Dictionary<string, object?> Values { get; } = new();

        public T Get<T>(string key, T defaultValue) => Values.TryGetValue(key, out var value) ? (T)value! : defaultValue;

        public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClipboardOverlayService : IClipboardOverlayService
    {
        public int ShowCount { get; private set; }
        public int ToggleCount { get; private set; }
        public int RefreshCount { get; private set; }

        public Task ShowAsync()
        {
            ShowCount++;
            return Task.CompletedTask;
        }

        public Task ToggleAsync()
        {
            ToggleCount++;
            return Task.CompletedTask;
        }

        public Task RefreshAsync()
        {
            RefreshCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeQuickActionCenterService : IQuickActionCenterService
    {
        public int ToggleCount { get; private set; }
        public int ShowCount { get; private set; }
        public int HideCount { get; private set; }

        public Task ShowAsync()
        {
            ShowCount++;
            return Task.CompletedTask;
        }

        public Task ToggleAsync()
        {
            ToggleCount++;
            return Task.CompletedTask;
        }

        public Task HideAsync()
        {
            HideCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePlainTextPasteService : IPlainTextPasteService
    {
        public int CallCount { get; private set; }

        public Task PastePlainTextAsync(CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeScreenshotService : IScreenshotService
    {
        public int RegionCount { get; private set; }
        public int WindowCount { get; private set; }
        public int LongCount { get; private set; }

        public Task<bool> CaptureRegionAsync(CancellationToken cancellationToken = default)
        {
            RegionCount++;
            return Task.FromResult(true);
        }

        public Task<bool> CaptureWindowAtCursorAsync(CancellationToken cancellationToken = default)
        {
            WindowCount++;
            return Task.FromResult(true);
        }

        public Task<GestureClip.Core.Screenshot.LongScreenshotResult> CaptureLongAsync(
            CancellationToken cancellationToken = default)
        {
            LongCount++;
            return Task.FromResult(new GestureClip.Core.Screenshot.LongScreenshotResult(
                GestureClip.Core.Screenshot.LongScreenshotEndReason.Completed,
                null,
                0,
                0,
                0));
        }
    }
}
