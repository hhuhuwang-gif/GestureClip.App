using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using GestureClip.App.Diagnostics;
using GestureClip.Core.Abstractions;
using GestureClip.App.ViewModels;
using GestureClip.Core.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GestureClip.App.Services;

public sealed class ClipboardOverlayService : IClipboardOverlayService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ISettingsService _settingsService;
    private readonly IForegroundAppService _foregroundAppService;
    private readonly IAppWorkspaceRuleService _workspaceRuleService;
    private readonly IWorkstationDashboardService _workstationDashboardService;
    private readonly ILogger<ClipboardOverlayService> _logger;
    private readonly bool _perfLogEnabled;
    private readonly object _warmUpSync = new();
    private ClipboardOverlayWindow? _window;
    private Task? _warmUpTask;
    private string? _appliedWorkspaceProcess;

    public ClipboardOverlayService(
        IServiceProvider serviceProvider,
        ISettingsService settingsService,
        IForegroundAppService foregroundAppService,
        IAppWorkspaceRuleService workspaceRuleService,
        IWorkstationDashboardService workstationDashboardService,
        ILogger<ClipboardOverlayService> logger)
    {
        _serviceProvider = serviceProvider;
        _settingsService = settingsService;
        _foregroundAppService = foregroundAppService;
        _workspaceRuleService = workspaceRuleService;
        _workstationDashboardService = workstationDashboardService;
        _logger = logger;
        _perfLogEnabled = settingsService.Get(SettingKeys.ClipboardPerfLogEnabled, false) ||
            settingsService.Get(SettingKeys.GestureDebugEnabled, false);
    }

    public async Task ShowAsync()
    {
        DebugPerf("CLIPBOARD_HOTKEY");
        var watch = Stopwatch.StartNew();
        var foregroundProcess = _foregroundAppService.GetCurrent().ProcessName;
        await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var window = EnsureWindow();
            var wasVisible = window.IsVisible;
            if (!wasVisible) window.CapturePasteTarget();
            window.Show();
            window.Activate();
            window.FocusSearchBox();
            RecordOpenInBackground();
            var workspaceChanged = !wasVisible && ApplyForegroundWorkspace(window, foregroundProcess);
            _ = LoadHistoryWithPerfAsync(window, workspaceChanged);
        });
        UiTrace.Report($"Clipboard overlay shown in {watch.ElapsedMilliseconds} ms");
    }

    public async Task ToggleAsync()
    {
        DebugPerf("CLIPBOARD_HOTKEY");
        var foregroundProcess = _foregroundAppService.GetCurrent().ProcessName;
        await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var window = EnsureWindow();
            if (window.IsVisible)
            {
                window.Hide();
                return;
            }

            window.CapturePasteTarget();
            window.Show();
            window.Activate();
            window.FocusSearchBox();
            RecordOpenInBackground();
            var workspaceChanged = ApplyForegroundWorkspace(window, foregroundProcess);
            _ = LoadHistoryWithPerfAsync(window, workspaceChanged);
        });
    }

    private bool ApplyForegroundWorkspace(ClipboardOverlayWindow window, string? foregroundProcess)
    {
        var enabled = _settingsService.Get(SettingKeys.ClipboardForegroundWorkspaceEnabled, true);
        if (enabled)
        {
            var rule = _workspaceRuleService.TryGetRule(foregroundProcess);
            if (rule is not null)
            {
                var filter = Enum.TryParse<ClipboardOverlayFilter>(rule.Filter, ignoreCase: true, out var parsed)
                    ? parsed
                    : ClipboardOverlayFilter.All;
                _appliedWorkspaceProcess = rule.ProcessName;
                return window.ApplyWorkspace(filter, rule.Keyword ?? "");
            }
        }

        if (_appliedWorkspaceProcess is not null)
        {
            _appliedWorkspaceProcess = null;
            return window.ApplyWorkspace(ClipboardOverlayFilter.All, "");
        }

        return false;
    }

    public Task WarmUpAsync()
    {
        lock (_warmUpSync)
        {
            return _warmUpTask ??= WarmUpCoreAsync();
        }
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private static void DebugPerf(string eventName)
    {
        System.Diagnostics.Trace.WriteLine($"ClipboardPerf {eventName}");
    }

    private void RecordOpenInBackground()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _workstationDashboardService.RecordClipboardOpenAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            }
            catch
            {
                // optional local stat; overlay must stay fast.
            }
        });
    }

    public async Task RefreshAsync()
    {
        Task<bool>? refreshTask = null;
        await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            if (_window is not null)
            {
                refreshTask = _window.LoadHistoryAsync(force: true);
            }
        });

        if (refreshTask is not null)
        {
            await refreshTask;
        }
    }

    private async Task WarmUpCoreAsync()
    {
        var watch = Stopwatch.StartNew();
        try
        {
            Task<bool>? loadTask = null;
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                loadTask = EnsureWindow().LoadHistoryAsync();
            }, DispatcherPriority.ApplicationIdle);

            if (loadTask is not null)
            {
                await loadTask;
            }
        }
        catch (Exception ex)
        {
            // Warm-up is optional. A failed warm-up must not affect hotkeys or startup.
            _logger.LogDebug(ex, "Clipboard overlay warm-up failed.");
        }
        finally
        {
            watch.Stop();
            UiTrace.Report($"Clipboard overlay warm-up {watch.ElapsedMilliseconds} ms");
            if (_perfLogEnabled)
            {
                _logger.LogInformation("ClipboardPerf OverlayWarmUpMs ElapsedMs={ElapsedMs}", watch.ElapsedMilliseconds);
            }
        }
    }

    private ClipboardOverlayWindow EnsureWindow()
    {
        if (_window is not null)
        {
            return _window;
        }

        _window = _serviceProvider.GetRequiredService<ClipboardOverlayWindow>();
        _window.Closed += (_, _) => _window = null;
        return _window;
    }

    private async Task LoadHistoryWithPerfAsync(ClipboardOverlayWindow window, bool force = false)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            await window.LoadHistoryAsync(force);
        }
        finally
        {
            watch.Stop();
            if (_perfLogEnabled)
            {
                _logger.LogInformation("ClipboardPerf OverlayLoadMs ElapsedMs={ElapsedMs}", watch.ElapsedMilliseconds);
            }
        }
    }
}
