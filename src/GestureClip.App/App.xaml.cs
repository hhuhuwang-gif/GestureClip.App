using System.Windows;
using System.Reflection;
using GestureClip.App.DependencyInjection;
using GestureClip.App.Diagnostics;
using GestureClip.App.Services;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Settings;
using GestureClip.Features.Startup;
using GestureClip.Infrastructure.Database;
using GestureClip.Infrastructure.Paths;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GestureClip.App;

public partial class App : System.Windows.Application
{
    private ServiceProvider? _serviceProvider;
    private SingleInstanceService? _singleInstanceService;
    private TrayIconService? _trayIconService;
    private readonly CancellationTokenSource _autoBackupCancellation = new();
    private Task? _autoBackupLoopTask;

    protected override async void OnStartup(StartupEventArgs e)
    {
        var exitAfterStartup = e.Args.Any(
            arg => string.Equals(arg, "--smoke-exit-after-startup", StringComparison.OrdinalIgnoreCase));
        var openHubOnStartup = e.Args.Any(
            arg => string.Equals(arg, "--open-hub", StringComparison.OrdinalIgnoreCase));
        _singleInstanceService = new SingleInstanceService();
        _singleInstanceService.ActivationRequested += (_, _) =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                _serviceProvider?.GetService<AppLifecycleService>()?.ToggleSettingsWindow();
            });
        };

        if (!_singleInstanceService.TryAcquire())
        {
            _singleInstanceService.SignalExistingInstance();
            System.Windows.Application.Current.Shutdown();
            return;
        }

        base.OnStartup(e);

        var services = new ServiceCollection();
        var paths = new AppPathProvider();
        services.AddGestureClipApp(paths);

        _serviceProvider = services.BuildServiceProvider();
        var logger = _serviceProvider.GetRequiredService<ILogger<App>>();

        // Must run before the settings window is created so cold-start timings are captured.
        UiTrace.Configure(
            e.Args.Contains("--trace-ui", StringComparer.OrdinalIgnoreCase),
            message => logger.LogInformation("UiTiming {Message}", message));

        if (e.Args.Contains("--trace-mem", StringComparer.OrdinalIgnoreCase))
        {
            MemoryTrace.Start(logger, TimeSpan.FromSeconds(15));
        }

        try
        {
            var appVersion = typeof(App).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion ?? "unknown";
            logger.LogInformation("GestureClip v{AppVersion} starting.", appVersion);

            try
            {
                var initializer = _serviceProvider.GetRequiredService<DatabaseInitializer>();
                await initializer.InitializeAsync(CancellationToken.None);

                var connectionFactory = _serviceProvider.GetRequiredService<ISqliteConnectionFactory>();
                await using (var connection = await connectionFactory.OpenConnectionAsync(CancellationToken.None))
                {
                    var seeder = _serviceProvider.GetRequiredService<DefaultDataSeeder>();
                    await seeder.SeedAsync(connection, CancellationToken.None);
                }
            }
            catch (Exception databaseEx)
            {
                logger.LogCritical(databaseEx, "GestureClip failed during database initialization.");
                System.Windows.MessageBox.Show(
                    DatabaseErrorDescriber.Describe(databaseEx, paths.DatabasePath, "启动时数据库初始化/迁移") +
                    $"\n\n请先备份数据目录后重试；日志目录：{paths.LogDirectory}",
                    "GestureClip",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                System.Windows.Application.Current.Shutdown();
                return;
            }

            var blacklistAt = UiTrace.Restart();
            await _serviceProvider.GetRequiredService<IAppBlacklistService>().RefreshAsync(CancellationToken.None);
            var blacklistMs = UiTrace.ElapsedMillisecondsSince(blacklistAt);

            var themeAt = UiTrace.Restart();
            _serviceProvider.GetRequiredService<AppThemeService>().InitializeFromSettings();
            var themeMs = UiTrace.ElapsedMillisecondsSince(themeAt);

            // MainWindow 从不 Show、也没人读 Application.MainWindow，看上去是纯浪费，但 A/B 实测相反：
            // 保留它 startup 759 ms（建窗 155 / 显示 388），去掉后 835 ms（建窗 207 / 显示 514）。
            // 它其实是最便宜的一次 WPF「首次建窗」预热；省掉它，231KB 的设置窗就得自己付这笔钱，更贵。
            // 所以这里继续构造，只是把耗时单独埋点，防止以后又被当成冗余删掉。
            var mainWindowAt = UiTrace.Restart();
            MainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            var mainWindowMs = UiTrace.ElapsedMillisecondsSince(mainWindowAt);
            UiTrace.Report($"Startup blacklist {blacklistMs} ms, theme {themeMs} ms, main window {mainWindowMs} ms");

            _trayIconService = _serviceProvider.GetRequiredService<TrayIconService>();
            _trayIconService.Initialize();

            await _serviceProvider.GetRequiredService<IClipboardService>().StartAsync(CancellationToken.None);
            try
            {
                await _serviceProvider.GetRequiredService<IMouseGestureService>().StartAsync(CancellationToken.None);
            }
            catch (Exception gestureEx)
            {
                logger.LogError(gestureEx, "Mouse gesture service failed to start.");
                System.Windows.MessageBox.Show(
                    "鼠标手势启动失败，应用将继续运行。请查看日志获取详细信息。",
                    "GestureClip",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            // Hotkeys first (user-facing), then secondary services without blocking first paint too long.
            _serviceProvider.GetRequiredService<IGlobalHotkeyService>().Start();
            _ = StartSecondaryServicesAsync(logger);

            var onboarding = _serviceProvider.GetRequiredService<IFirstRunOnboardingService>();
            if (onboarding.ShouldShowOnboarding())
            {
                _serviceProvider.GetRequiredService<OnboardingWindow>().Show();
                logger.LogInformation("First-run onboarding window shown.");
            }
            else
            {
                _serviceProvider.GetRequiredService<AppLifecycleService>().ShowSettingsWindow();
            }

            if (e.Args.Contains("--trace-scroll", StringComparer.OrdinalIgnoreCase))
            {
                foreach (var settingsWindow in Windows.OfType<SettingsWindow>().Where(window => window.IsVisible))
                    settingsWindow.EnableScrollDiagnostics(
                        message => logger.LogInformation("ScrollTrace {Message}", message));
                logger.LogInformation("Scroll tracing enabled explicitly by --trace-scroll.");
            }

            _serviceProvider.GetRequiredService<AppLifecycleService>().ShowWorkBearWidgetIfEnabled();
            if (openHubOnStartup)
            {
                _serviceProvider.GetRequiredService<AppLifecycleService>().ShowWorkstationDashboardWindow();
            }

            if (!exitAfterStartup)
            {
                _ = WarmUpClipboardOverlayAsync(logger);
                _ = PreloadUpdateInBackgroundAsync(logger);
            }

            logger.LogInformation("GestureClip v{AppVersion} started.", appVersion);
            if (exitAfterStartup)
            {
                logger.LogInformation("Smoke exit requested after startup.");
                _serviceProvider.GetRequiredService<AppLifecycleService>().ExitApplication();
            }
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "GestureClip failed during startup.");
            System.Windows.MessageBox.Show(
                "GestureClip 启动失败，请查看日志目录获取详细信息。",
                "GestureClip",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            System.Windows.Application.Current.Shutdown();
        }
    }


    private async Task PreloadUpdateInBackgroundAsync(ILogger logger)
    {
        try
        {
            var serviceProvider = _serviceProvider;
            if (serviceProvider is null ||
                !serviceProvider.GetRequiredService<ISettingsService>()
                    .Get(SettingKeys.UpdateAutoPreloadEnabled, true))
            {
                return;
            }

            var installer = serviceProvider.GetRequiredService<IUpdateInstallerService>();
            var prepared = await installer.PrepareUpdateAsync(CancellationToken.None);
            if (prepared)
            {
                logger.LogInformation(
                    "Update package preloaded in background. Version={Version}", installer.PreparedVersion);
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Background update preload skipped or failed.");
        }
    }

    private async Task WarmUpClipboardOverlayAsync(ILogger logger)
    {
        try
        {
            await _serviceProvider!.GetRequiredService<IClipboardOverlayService>().WarmUpAsync();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Clipboard overlay warm-up failed.");
        }
    }

    private async Task StartSecondaryServicesAsync(ILogger logger)
    {
        try
        {
            await _serviceProvider!.GetRequiredService<IEdgeTriggerService>().StartAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Edge trigger service failed to start.");
        }

        try
        {
            await _serviceProvider!.GetRequiredService<IOverworkReminderService>().StartAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Overwork reminder failed to start.");
        }

        try
        {
            await _serviceProvider!.GetRequiredService<IWellnessReminderService>().StartAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Wellness reminder failed to start.");
        }

        try
        {
            await _serviceProvider!.GetRequiredService<WorkBearDailyReportAutoService>().StartAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WorkBear daily report service failed to start.");
        }

        _autoBackupLoopTask = Task.Run(
            () => RunClipboardAutoBackupLoopAsync(logger, _autoBackupCancellation.Token));
    }

    private async Task RunClipboardAutoBackupLoopAsync(ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            var backupService = _serviceProvider?.GetService<IClipboardBackupService>();
            if (backupService is null)
            {
                return;
            }

            await TryRunClipboardAutoBackupAsync(backupService, logger, cancellationToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await TryRunClipboardAutoBackupAsync(backupService, logger, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("Clipboard auto backup loop canceled.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Clipboard auto backup loop stopped.");
        }
    }

    private static async Task TryRunClipboardAutoBackupAsync(
        IClipboardBackupService backupService,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await backupService.RunAutoBackupIfDueAsync(cancellationToken);
            if (result.Ran)
            {
                logger.LogInformation(
                    "Clipboard auto backup finished. Exported={Exported}, RemovedOld={RemovedOld}",
                    result.Exported,
                    result.RemovedOld);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Clipboard auto backup check failed.");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _autoBackupCancellation.Cancel();
        try
        {
            _autoBackupLoopTask?.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
        }

        var lifecycle = _serviceProvider?.GetService<AppLifecycleService>();
        if (lifecycle?.RuntimeStopped != true)
        {
            try
            {
                lifecycle?.StopRuntimeAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _serviceProvider?.GetService<ILogger<App>>()?.LogError(ex, "Failed while stopping runtime during application exit.");
            }
        }

        _serviceProvider?.GetService<ILogger<App>>()?.LogInformation("GestureClip exiting.");
        _serviceProvider?.Dispose();
        _autoBackupCancellation.Dispose();
        _singleInstanceService?.Dispose();
        base.OnExit(e);
    }
}

