using GestureClip.App.ViewModels;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Assistant;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Gestures;
using GestureClip.Core.Privacy;
using GestureClip.Core.Settings;
using GestureClip.Core.SystemInfo;
using GestureClip.Features.Gestures;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Gestures;

public sealed class SmartPasteTests
{
    [Fact]
    public void SmartPaste_is_listed_with_chinese_name_and_context_description()
    {
        var option = GestureActionCatalog.DefaultOptions.Single(item => item.Action == BuiltInGestureAction.SmartPaste);

        Assert.Equal("智能粘贴", option.Name);
        Assert.Contains("保留原格式", option.Description, StringComparison.Ordinal);
        Assert.Contains("智能粘贴", option.DisplayName, StringComparison.Ordinal);
        Assert.Contains(GestureActionCatalog.DefaultOptions, item => item.Action == BuiltInGestureAction.Paste);
    }

    [Theory]
    [InlineData("WeChat.exe", "聊天")]
    [InlineData("Feishu.exe", "聊天")]
    [InlineData("Teams.exe", "聊天")]
    [InlineData("chrome.exe", "网页")]
    [InlineData("msedge.exe", "网页")]
    [InlineData("unknown.exe", "ChatGPT")]
    [InlineData("WINWORD.EXE", "文档")]
    [InlineData("EXCEL.EXE", "表格")]
    [InlineData("POWERPNT.EXE", "演示")]
    [InlineData("Code.exe", "Program.cs")]
    [InlineData("devenv.exe", "Solution")]
    [InlineData("idea64.exe", "Project")]
    [InlineData("unknown.exe", "普通窗口")]
    [InlineData("wechat.EXE", "大小写")]
    [InlineData("", "空进程名")]
    public void SmartPaste_policy_defaults_to_normal_paste_without_explicit_rule(string processName, string title)
    {
        var strategy = SmartPastePolicy.Select(new ForegroundAppInfo(processName, title));

        Assert.Equal(SmartPasteStrategy.NormalPaste, strategy);
    }

    [Theory]
    [InlineData("WeChat.exe")]
    [InlineData("Feishu.exe")]
    [InlineData("Teams.exe")]
    public async Task SmartPaste_chat_apps_keep_original_clipboard_without_explicit_rule_and_send_paste(string processName)
    {
        var clipboard = new FakeClipboardService();
        var keyboard = new FakeKeyboardInputSender();
        var writer = new FakeClipboardWriter();
        // Default policy is NormalPaste: never rewrite the clipboard unless an explicit app rule exists.
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader { Text = "<b>hello</b><br>world" },
            writer,
            new FakeForegroundAppService(processName, "聊天窗口"));

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        // Injection always uses the same Ctrl+V path as smart-paste-off.
        Assert.False(clipboard.SuppressCalled);
        Assert.Null(writer.Text);
        Assert.False(writer.PasteHotkeySent);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
        Assert.Null(writer.ImagePngBase64);
    }

    [Fact]
    public async Task SmartPaste_plain_clipboard_skips_noop_rewrite_but_still_pastes()
    {
        var clipboard = new FakeClipboardService();
        var keyboard = new FakeKeyboardInputSender();
        var writer = new FakeClipboardWriter();
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader { Text = "hello\r\nworld" },
            writer,
            new FakeForegroundAppService("WeChat.exe", "聊天"));

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        Assert.False(clipboard.SuppressCalled);
        Assert.Null(writer.Text);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
    }

    [Fact]
    public async Task SmartPaste_disabled_uses_normal_paste_without_policy_or_clipboard_rewrite()
    {
        var keyboard = new FakeKeyboardInputSender();
        var clipboard = new FakeClipboardService();
        var writer = new FakeClipboardWriter();
        var settings = new FakeSettingsService();
        settings.Values[SettingKeys.SmartPasteEnabled] = false;
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader
            {
                Text = "第一行\r\n\r\n\r\n第二行"
            },
            writer,
            new FakeForegroundAppService("chrome.exe", "ChatGPT"),
            settings);

        await executor.ExecuteAsync(
            BuiltInGestureAction.SmartPaste,
            new GestureExecutionContext("D", true),
            CancellationToken.None);

        Assert.Equal(["Ctrl+V"], keyboard.Sent);
        Assert.False(clipboard.SuppressCalled);
        Assert.Null(writer.Text);
        Assert.False(writer.PasteHotkeySent);
    }

    [Theory]
    [InlineData("chrome.exe", "ChatGPT - Google Chrome")]
    [InlineData("msedge.exe", "Docs - Microsoft Edge")]
    [InlineData("unknown.exe", "ChatGPT")]
    public async Task SmartPaste_browser_or_chatgpt_keep_original_clipboard_without_explicit_rule(string processName, string title)
    {
        var clipboard = new FakeClipboardService();
        var keyboard = new FakeKeyboardInputSender();
        var writer = new FakeClipboardWriter();
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader
            {
                Text = "第一行\r\n\r\n\r\n\r\n    缩进行  \r\n第二行",
                ImagePngBase64 = "<b>html</b>"
            },
            writer,
            new FakeForegroundAppService(processName, title));

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        Assert.False(clipboard.SuppressCalled);
        Assert.Null(writer.Text);
        Assert.Null(writer.ImagePngBase64);
        Assert.False(writer.PasteHotkeySent);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
    }

    [Theory]
    [InlineData("WINWORD.EXE")]
    [InlineData("EXCEL.EXE")]
    [InlineData("POWERPNT.EXE")]
    [InlineData("unknown.exe")]
    public async Task SmartPaste_office_and_unknown_apps_use_normal_paste_without_changing_clipboard(string processName)
    {
        var keyboard = new FakeKeyboardInputSender();
        var clipboard = new FakeClipboardService();
        var writer = new FakeClipboardWriter();
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader { Text = "rich text" },
            writer,
            new FakeForegroundAppService(processName, "normal"));

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        Assert.Equal(["Ctrl+V"], keyboard.Sent);
        Assert.False(clipboard.SuppressCalled);
        Assert.Null(writer.Text);
        Assert.False(writer.PasteHotkeySent);
    }

    [Fact]
    public async Task SmartPaste_with_left_button_modifier_forces_clean_text_even_in_office_apps()
    {
        var keyboard = new FakeKeyboardInputSender();
        var clipboard = new FakeClipboardService();
        var writer = new FakeClipboardWriter();
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader { Text = "  标题  \r\n\r\n\r\n正文  " },
            writer,
            new FakeForegroundAppService("WINWORD.EXE", "文档"));

        await executor.ExecuteAsync(
            BuiltInGestureAction.SmartPaste,
            new GestureExecutionContext("D", true),
            CancellationToken.None);

        Assert.True(clipboard.SuppressCalled);
        Assert.Equal("  标题\r\n\r\n正文", writer.Text);
        Assert.False(writer.PasteHotkeySent);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
    }

    [Theory]
    [InlineData("Code.exe")]
    [InlineData("devenv.exe")]
    [InlineData("idea64.exe")]
    public async Task SmartPaste_code_editors_keep_original_clipboard_without_explicit_rule(string processName)
    {
        var clipboard = new FakeClipboardService();
        var keyboard = new FakeKeyboardInputSender();
        var writer = new FakeClipboardWriter();
        var code = "public void M()\r\n{\r\n    Console.WriteLine(\"x\");\r\n}";
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader { Text = code },
            writer,
            new FakeForegroundAppService(processName, "Program.cs"));

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        Assert.Null(writer.Text);
        Assert.False(clipboard.SuppressCalled);
        Assert.False(writer.PasteHotkeySent);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
        Assert.Contains("\r\n    Console", code, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SmartPaste_without_text_falls_back_to_normal_ctrl_v()
    {
        var keyboard = new FakeKeyboardInputSender();
        var writer = new FakeClipboardWriter();
        var executor = CreateExecutor(
            keyboard,
            new FakeClipboardService(),
            new FakeClipboardTextReader { Text = null },
            writer,
            new FakeForegroundAppService("WeChat.exe", "Chat"));

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        Assert.Null(writer.Text);
        Assert.False(writer.PasteHotkeySent);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
    }


    [Theory]
    [InlineData("WeChat.exe", "PlainTextPaste", "<b>hello</b> <i>world</i>", "hello world")]
    [InlineData("chrome.exe", "CleanTextPaste", "  标题  \r\n\r\n\r\n正文  ", "  标题\r\n\r\n正文")]
    [InlineData("WINWORD.EXE", "NormalPaste", "<b>hello</b><br>world", null)]
    public async Task SmartPaste_explicit_app_rule_rewrites_clipboard_before_paste(
        string processName,
        string strategy,
        string clipboardText,
        string? expectedRewrite)
    {
        var clipboard = new FakeClipboardService();
        var keyboard = new FakeKeyboardInputSender();
        var writer = new FakeClipboardWriter();
        var rules = new FakeAppSmartPasteRuleService();
        rules.SetStrategy(processName, strategy);
        var executor = CreateExecutor(
            keyboard,
            clipboard,
            new FakeClipboardTextReader { Text = clipboardText },
            writer,
            new FakeForegroundAppService(processName, "窗口"),
            appSmartPasteRuleService: rules);

        await executor.ExecuteAsync(BuiltInGestureAction.SmartPaste, CancellationToken.None);

        Assert.Equal(expectedRewrite, writer.Text);
        Assert.Equal(expectedRewrite is not null, clipboard.SuppressCalled);
        Assert.False(writer.PasteHotkeySent);
        Assert.Equal(["Ctrl+V"], keyboard.Sent);
    }

    [Fact]
    public async Task SmartPaste_forwards_target_window_to_paste_injector()
    {
        var keyboard = new FakeKeyboardInputSender();
        var executor = CreateExecutor(
            keyboard,
            new FakeClipboardService(),
            new FakeClipboardTextReader { Text = "hello" },
            new FakeClipboardWriter(),
            new FakeForegroundAppService("WINWORD.EXE", "文档"));

        await executor.ExecuteAsync(
            BuiltInGestureAction.SmartPaste,
            new GestureExecutionContext("D", false, TargetWindowHandle: 0x1234),
            CancellationToken.None);

        Assert.Equal(["Ctrl+V"], keyboard.Sent);
        Assert.Equal((nint)0x1234, Assert.Single(keyboard.PasteTargets));
    }
    private static GestureBuiltInActionExecutor CreateExecutor(
        FakeKeyboardInputSender keyboard,
        FakeClipboardService clipboardService,
        FakeClipboardTextReader clipboardTextReader,
        FakeClipboardWriter clipboardWriter,
        FakeForegroundAppService foreground,
        FakeSettingsService? settings = null,
        IAppSmartPasteRuleService? appSmartPasteRuleService = null)
    {
        return new GestureBuiltInActionExecutor(
            new FakeClipboardOverlayService(),
            clipboardService,
            settings ?? new FakeSettingsService(),
            keyboard,
            new FakeRightClickSynthesizer(),
            new FakeCursorPositionProvider(),
            clipboardTextReader,
            clipboardWriter,
            foreground,
            new FakeUrlLauncher(),
            new FakeWorkstationDashboardService(),
            new FakeAssistantActionExecutor(),
            new FakeQuickActionCenterService(),
            new FakePlainTextPasteService(),
            new FakeScreenshotService(),
            appSmartPasteRuleService ?? new FakeAppSmartPasteRuleService(),
            NullLogger<GestureBuiltInActionExecutor>.Instance);
    }


    private sealed class FakeScreenshotService : IScreenshotService
    {
        public Task<bool> CaptureRegionAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> CaptureWindowAtCursorAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<GestureClip.Core.Screenshot.LongScreenshotResult> CaptureLongAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GestureClip.Core.Screenshot.LongScreenshotResult(
                GestureClip.Core.Screenshot.LongScreenshotEndReason.Failed,
                null,
                0,
                0,
                0));
    }

    private sealed class FakeAppSmartPasteRuleService : IAppSmartPasteRuleService
    {
        private readonly Dictionary<string, string> _strategies = new(StringComparer.OrdinalIgnoreCase);

        public void SetStrategy(string processName, string strategy) => _strategies[processName] = strategy;

        public Task<IReadOnlyList<AppSmartPasteRule>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AppSmartPasteRule>>([]);

        public Task SetAsync(string processName, string strategy, string? note = null, CancellationToken cancellationToken = default)
        {
            _strategies[processName] = strategy;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string processName, CancellationToken cancellationToken = default)
        {
            _strategies.Remove(processName);
            return Task.CompletedTask;
        }

        public string? TryGetStrategy(string? processName) =>
            processName is not null && _strategies.TryGetValue(processName, out var strategy) ? strategy : null;

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakePlainTextPasteService : IPlainTextPasteService
    {
        public Task PastePlainTextAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeKeyboardInputSender : IKeyboardInputSender
    {
        public List<string> Sent { get; } = [];
        public List<nint> PasteTargets { get; } = [];
        public string? LastStatus => Sent.LastOrDefault();
        public void SendShortcut(params ushort[] keys) => Sent.Add(KeyName(keys));
        public void SendKey(ushort key) => Sent.Add(KeyName([key]));
        public Task<bool> SendPasteAsync(nint preferredTargetWindow = 0, CancellationToken cancellationToken = default)
        {
            PasteTargets.Add(preferredTargetWindow);
            Sent.Add("Ctrl+V");
            return Task.FromResult(true);
        }

        private static string KeyName(IReadOnlyList<ushort> keys)
        {
            return string.Join("+", keys.Select(key => key switch
            {
                0x11 => "Ctrl",
                0x56 => "V",
                _ => key.ToString()
            }));
        }
    }

    private sealed class FakeClipboardOverlayService : IClipboardOverlayService
    {
        public Task ShowAsync() => Task.CompletedTask;
        public Task ToggleAsync() => Task.CompletedTask;
        public Task RefreshAsync() => Task.CompletedTask;
    }

    private sealed class FakeClipboardService : Support.UnsupportedClipboardSearchIndex, IClipboardService
    {
        public bool IsCaptureEnabled => true;
        public DateTimeOffset? SuppressCaptureUntil => null;
        public bool SuppressCalled { get; private set; }
        public void SuppressCaptureFor(TimeSpan duration) => SuppressCalled = true;
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetCaptureEnabledAsync(bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task CaptureTextAsync(ClipboardCapture capture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
        public Task<ClipboardItem?> GetLatestAsync(CancellationToken cancellationToken) => Task.FromResult<ClipboardItem?>(null);
        public Task PasteAsync(ClipboardItem item, PasteOptions options, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task CopyItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> DeleteItemsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => Task.FromResult(ids.Count);
        public Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeClipboardTextReader : IClipboardTextReader
    {
        public string? Text { get; init; }
        public string? ImagePngBase64 { get; init; }
        public string? TryReadText() => Text;
        public string? TryReadImagePngBase64() => ImagePngBase64;
    }

    private sealed class FakeClipboardWriter : IClipboardWriter
    {
        public string? Text { get; private set; }
        public string? ImagePngBase64 { get; private set; }
        public bool PasteHotkeySent { get; private set; }
        public Task SetTextAsync(string text, CancellationToken cancellationToken)
        {
            Text = text;
            return Task.CompletedTask;
        }

        public Task SetImagePngBase64Async(string pngBase64, CancellationToken cancellationToken)
        {
            ImagePngBase64 = pngBase64;
            return Task.CompletedTask;
        }

        public Task SendPasteHotkeyAsync(CancellationToken cancellationToken)
        {
            PasteHotkeySent = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeForegroundAppService(string? processName, string? windowTitle) : IForegroundAppService
    {
        public ForegroundAppInfo GetCurrent() => new(processName, windowTitle);
    }

    private sealed class FakeRightClickSynthesizer : IRightClickSynthesizer
    {
        public void SynthesizeRightClick(int x, int y) { }
        public void SynthesizeClick(GestureTriggerButton button, int x, int y) { }
        public void SynthesizeWheel(int delta, int x, int y) { }
    }

    private sealed class FakeCursorPositionProvider : ICursorPositionProvider
    {
        public CursorPosition GetCurrentPosition() => new(0, 0, DateTimeOffset.UtcNow);
        public ScreenBounds GetVirtualScreenBounds() => new(0, 0, 1920, 1080);
    }

    private sealed class FakeUrlLauncher : IUrlLauncher
    {
        public void OpenUrl(string url) { }
    }

    private sealed class FakeWorkstationDashboardService : IWorkstationDashboardService
    {
        public Task<Core.Workstation.WorkstationDashboardSnapshot> GetSnapshotAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task StartFishingAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task EndFishingAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task ResetTodayAsync(DateOnly date, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RecordCopyAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RecordPasteAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RecordGestureAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeSettingsService : ISettingsService
    {
        public Dictionary<string, object?> Values { get; } = [];
        public T Get<T>(string key, T defaultValue) => Values.TryGetValue(key, out var value) && value is T typed ? typed : defaultValue;
        public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAssistantActionExecutor : IAssistantActionExecutor
    {
        public Task<AssistantActionResult> ExecuteAsync(AssistantActionRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new AssistantActionResult(true));
    }

    private sealed class FakeQuickActionCenterService : IQuickActionCenterService
    {
        public Task ShowAsync() => Task.CompletedTask;
        public Task ToggleAsync() => Task.CompletedTask;
        public Task HideAsync() => Task.CompletedTask;
    }
}
