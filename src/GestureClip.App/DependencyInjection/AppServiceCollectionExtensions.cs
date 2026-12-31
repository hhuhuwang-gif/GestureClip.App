using GestureClip.App.Services;
using GestureClip.App.Services.Screenshot;
using GestureClip.App.ViewModels;
using GestureClip.Core.Abstractions;
using GestureClip.Features.DependencyInjection;
using GestureClip.Infrastructure.DependencyInjection;
using GestureClip.Infrastructure.Logging;
using GestureClip.Infrastructure.Paths;
using Microsoft.Extensions.DependencyInjection;

namespace GestureClip.App.DependencyInjection;

public static class AppServiceCollectionExtensions
{
    public static IServiceCollection AddGestureClipApp(this IServiceCollection services, AppPathProvider paths)
    {
        services.AddGestureClipLogging(paths);
        services.AddGestureClipInfrastructure(paths);
        services.AddGestureClipFeatures();

        services.AddSingleton<AppThemeService>();
        services.AddSingleton<IScreenshotRegionSelector, ScreenshotOverlaySelector>();
        services.AddSingleton<IScrollScreenshotPrompt, ScrollScreenshotPrompt>();
        services.AddSingleton<ILongScreenshotFeedback, LongScreenshotFeedbackService>();
        services.AddSingleton<GestureClip.Core.Abstractions.IMacroCapture, GestureClip.Infrastructure.Macros.WindowsMacroCapture>();
        services.AddSingleton<GestureClip.Core.Abstractions.IMacroInputSink, GestureClip.Infrastructure.Macros.WindowsMacroInputSink>();
        services.AddSingleton<GestureClip.Infrastructure.Macros.MacroFileStore>();
        services.AddSingleton<GestureClip.Features.Macros.MacroPlayback>();
        services.AddSingleton<MacroRecorderService>();
        services.AddSingleton<IMacroGestureController>(provider => provider.GetRequiredService<MacroRecorderService>());
        services.AddSingleton<GestureClip.Features.Gestures.GestureBuiltInActionExecutor>();
        services.AddSingleton<IMouseGestureActionExecutor>(provider => new GestureClip.Features.Macros.MacroGestureActionExecutor(
            provider.GetRequiredService<GestureClip.Features.Gestures.GestureBuiltInActionExecutor>(),
            provider.GetRequiredService<IMacroGestureController>()));
        services.AddSingleton<AppLifecycleService>();
        services.AddSingleton<IAppLifecycleService>(provider => provider.GetRequiredService<AppLifecycleService>());
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<WorkBearDailyReportAutoService>();
        services.AddSingleton<IConfirmationService, WpfConfirmationService>();
        services.AddTransient<ClipboardWindowServices>();
        services.AddTransient<GestureProfilesViewModel>();
        services.AddTransient<GestureProfilesWindow>();
        services.AddSingleton<ClipboardOverlayService>();
        services.AddSingleton<IClipboardOverlayService>(provider => provider.GetRequiredService<ClipboardOverlayService>());
        services.AddSingleton<GestureOverlayService>();
        services.AddSingleton<IGestureOverlayService>(provider => provider.GetRequiredService<GestureOverlayService>());
        services.AddSingleton<QuickActionCenterService>();
        services.AddSingleton<IQuickActionCenterService>(provider => provider.GetRequiredService<QuickActionCenterService>());
        services.AddSingleton<IOverworkReminderToastService, OverworkReminderToastService>();
        services.AddSingleton<IWorkerLevelUpService, WorkerLevelUpService>();
        services.AddSingleton<IWorkBearShareCardService, WorkBearShareCardService>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ClipboardOverlayViewModel>();
        services.AddTransient<GestureOverlayViewModel>();
        services.AddTransient<QuickActionCenterViewModel>();
        services.AddTransient<WorkstationDashboardViewModel>();
        services.AddTransient<ClipboardOverlayWindow>();
        services.AddTransient<GestureOverlayWindow>();
        services.AddTransient<QuickActionCenterWindow>();
        services.AddTransient<OverworkReminderToastWindow>();
        services.AddTransient<WorkstationDashboardWindow>();
        services.AddTransient<WorkBearWidgetWindow>();
        services.AddTransient<WorkerLevelUpWindow>();
        services.AddTransient<OnboardingWindow>();
        services.AddTransient<SettingsWindow>();
        services.AddSingleton<MainWindow>();

        return services;
    }
}
