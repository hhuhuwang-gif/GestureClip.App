using GestureClip.Core.Abstractions;
using GestureClip.Features.Assistant;
using GestureClip.Features.Clipboard;
using GestureClip.Features.Diagnostics;
using GestureClip.Features.Gestures;
using GestureClip.Features.Onboarding;
using GestureClip.Features.Privacy;
using GestureClip.Features.Runtime;
using GestureClip.Features.Screenshots;
using GestureClip.Features.Startup;
using GestureClip.Features.WorkerLevel;
using GestureClip.Features.Workstation;
using Microsoft.Extensions.DependencyInjection;

namespace GestureClip.Features.DependencyInjection;

public static class FeaturesServiceCollectionExtensions
{
    public static IServiceCollection AddGestureClipFeatures(this IServiceCollection services)
    {
        services.AddSingleton<DefaultDataSeeder>();
        services.AddSingleton<IClipboardHashService, ClipboardHashService>();
        services.AddSingleton<ISensitiveContentDetector, SensitiveContentDetector>();
        services.AddSingleton<IClipboardRepository, ClipboardRepository>();
        services.AddSingleton<PlainTextPasteDependencies>();
        services.AddSingleton<IPlainTextPasteService, PlainTextPasteService>();
        services.AddSingleton<PasteQueueDependencies>();
        services.AddSingleton<IPasteQueueService, PasteQueueService>();
        services.AddSingleton<IPasteTargetService, PasteTargetService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IClipboardBackupService, ClipboardBackupService>();
        services.AddSingleton<IScreenshotService, ScreenshotCaptureService>();
        services.AddSingleton<GestureClip.Core.Abstractions.IConfigMigrationService, GestureClip.Features.Configuration.ConfigMigrationService>();
        services.AddSingleton<IAppBlacklistService, AppBlacklistService>();
        services.AddSingleton<IAppSmartPasteRuleService, AppSmartPasteRuleService>();
        services.AddSingleton<IAppWorkspaceRuleService, AppWorkspaceRuleService>();
        AddGestureServices(services);
        services.AddSingleton<IFeatureToggleService, FeatureToggleService>();
        services.AddSingleton<IFirstRunOnboardingService, FirstRunOnboardingService>();
        services.AddSingleton<IDiagnosticsService, DiagnosticsService>();
        services.AddSingleton<IAssistantActionCatalog, BuiltInAssistantActionCatalog>();
        services.AddSingleton<IAssistantActionExecutor, AssistantActionExecutor>();
        services.AddSingleton<IWorkstationStatsRepository, WorkstationStatsRepository>();
        services.AddSingleton<IContinuousWorkTracker, ContinuousWorkTracker>();
        services.AddSingleton<IWorkstationDashboardService, WorkstationDashboardService>();
        services.AddSingleton<IWorkTimeStageService, WorkTimeStageService>();
        services.AddSingleton<IWorkerLevelService, WorkerLevelService>();
        services.AddSingleton<IWorkstationHudService, WorkstationHudService>();
        services.AddSingleton<IOverworkReminderService, OverworkReminderService>();
        services.AddSingleton<IWellnessReminderService, WellnessReminderService>();
        return services;
    }

    private static void AddGestureServices(IServiceCollection services)
    {
        services.AddSingleton<IMouseGestureRecognizer, DirectionGestureRecognizer>();
        services.AddSingleton<IGestureSettingsProvider, GestureSettingsProvider>();
        services.AddSingleton<IGestureAppProfileService, GestureAppProfileService>();
        services.AddSingleton<IGesturePresetProvider, GesturePresetProvider>();
        services.AddSingleton<IGestureConfigTransferService, GestureConfigTransferService>();
        services.AddSingleton<IGestureHudInfoProvider, GestureHudInfoProvider>();
        services.AddSingleton<IMouseGestureActionExecutor, GestureBuiltInActionExecutor>();
        services.AddSingleton(CreateMouseGestureDependencies);
        services.AddSingleton<IMouseGestureService, MouseGestureService>();
        services.AddSingleton<IEdgeTriggerService, EdgeTriggerService>();
    }

    private static MouseGestureDependencies CreateMouseGestureDependencies(IServiceProvider provider) => new()
    {
        MouseHook = provider.GetRequiredService<ILowLevelMouseHook>(),
        Recognizer = provider.GetRequiredService<IMouseGestureRecognizer>(),
        ActionExecutor = provider.GetRequiredService<IMouseGestureActionExecutor>(),
        RightClickSynthesizer = provider.GetRequiredService<IRightClickSynthesizer>(),
        MouseButtonStateProvider = provider.GetRequiredService<IMouseButtonStateProvider>(),
        SettingsProvider = provider.GetRequiredService<IGestureSettingsProvider>(),
        PresetProvider = provider.GetRequiredService<IGesturePresetProvider>(),
        HudInfoProvider = provider.GetRequiredService<IGestureHudInfoProvider>(),
        GestureOverlayService = provider.GetRequiredService<IGestureOverlayService>(),
        ForegroundAppService = provider.GetRequiredService<IForegroundAppService>(),
        AppBlacklistService = provider.GetRequiredService<IAppBlacklistService>(),
        WorkstationDashboardService = provider.GetRequiredService<IWorkstationDashboardService>(),
        WorkerLevelService = provider.GetRequiredService<IWorkerLevelService>(),
        WorkerLevelUpService = provider.GetRequiredService<IWorkerLevelUpService>(),
        MacroGestureController = provider.GetService<IMacroGestureController>()
    };
}
