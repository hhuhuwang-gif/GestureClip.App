using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Configuration;
using GestureClip.Core.Macros;
using GestureClip.Core.Privacy;
using GestureClip.Features.Clipboard;
using GestureClip.Features.Configuration;
using GestureClip.Infrastructure.Macros;
using GestureClip.Infrastructure.Paths;
using GestureClip.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed class ConfigMigrationServiceTests
{
    [Fact]
    public async Task Export_then_import_restores_settings_blacklist_macros_and_snippets()
    {
        var root = CreateTempRoot();
        try
        {
            var file = Path.Combine(root, "package.gccfg");
            var sourceSettings = new FakeRawSettings
            {
                Raw = new Dictionary<string, string> { ["Hotkey"] = "\"Ctrl+V\"", ["Count"] = "3" }
            };
            var sourceBlacklist = new FakeBlacklist
            {
                Items = [new AppBlacklistItem(Guid.NewGuid(), "bank.exe", true, false, "隐私")]
            };
            var sourceMacros = new MacroFileStore(new AppPathProvider(Path.Combine(root, "src")));
            var macro = new RecordedMacro
            {
                Name = "登录",
                Events = [new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 65, OffsetTicks = 0 }]
            };
            await sourceMacros.SaveAsync(macro);
            var sourceRepository = new FakeClipboardRepository();
            sourceRepository.AddText("历史记录", favorite: false, group: null);
            sourceRepository.AddText("您好 {date}", favorite: true, group: "客服");
            sourceRepository.AddText("报表 {date}", favorite: true, group: "工作");
            var source = CreateService(root, sourceSettings, sourceBlacklist, sourceMacros, sourceRepository);

            var exported = await source.ExportAsync(file, CancellationToken.None);

            Assert.Equal(new ConfigPackageSummary(2, 1, 1, 2, exported.ExportedAt, exported.AppVersion), exported);
            var inspected = await source.InspectAsync(file, CancellationToken.None);
            Assert.Equal(exported with { ExportedAt = inspected.ExportedAt }, inspected);

            var targetSettings = new FakeRawSettings
            {
                Raw = new Dictionary<string, string> { ["Old"] = "1" }
            };
            var targetBlacklist = new FakeBlacklist();
            var targetMacros = new MacroFileStore(new AppPathProvider(Path.Combine(root, "dst")));
            var targetRepository = new FakeClipboardRepository();
            targetRepository.AddText("您好 {date}", favorite: false, group: null);
            var target = CreateService(root, targetSettings, targetBlacklist, targetMacros, targetRepository);

            var result = await target.ImportAsync(file, CancellationToken.None);

            Assert.Equal(new ConfigImportResult(2, 1, 1, 2), result);
            Assert.Equal(["Count", "Hotkey"], targetSettings.Raw.Keys.OrderBy(key => key).ToArray());
            Assert.Equal("3", targetSettings.Raw["Count"]);
            Assert.Equal("bank.exe", Assert.Single(targetBlacklist.Items).ProcessName);
            Assert.Equal("登录", Assert.Single(await targetMacros.ReadAllAsync()).Name);
            var existing = targetRepository.Items.Single(item => item.TextContent == "您好 {date}");
            Assert.True(existing.IsFavorite);
            Assert.Equal("客服", existing.SnippetGroup);
            var added = targetRepository.Items.Single(item => item.TextContent == "报表 {date}");
            Assert.True(added.IsFavorite);
            Assert.Equal("工作", added.SnippetGroup);
            Assert.Equal(2, targetRepository.Items.Count);

            var second = await target.ImportAsync(file, CancellationToken.None);
            Assert.Equal(0, second.MacrosImported);
            Assert.Equal(2, second.SnippetsImported);
            Assert.Equal(2, targetRepository.Items.Count);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Inspect_rejects_package_with_tampered_payload()
    {
        var root = CreateTempRoot();
        try
        {
            var file = Path.Combine(root, "tampered.gccfg");
            var settings = new FakeRawSettings
            {
                Raw = new Dictionary<string, string> { ["Count"] = "3" }
            };
            var source = CreateService(
                root,
                settings,
                new FakeBlacklist(),
                new MacroFileStore(new AppPathProvider(Path.Combine(root, "src"))),
                new FakeClipboardRepository());
            await source.ExportAsync(file, CancellationToken.None);
            var text = await File.ReadAllTextAsync(file);
            var tampered = text.Replace("\"Count\": \"3\"", "\"Count\": \"4\"");
            Assert.NotEqual(text, tampered);
            await File.WriteAllTextAsync(file, tampered);

            var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
                source.InspectAsync(file, CancellationToken.None));
            Assert.Contains("校验失败", error.Message);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Inspect_rejects_unsupported_version_missing_payload_and_null_collections()
    {
        var root = CreateTempRoot();
        try
        {
            var service = CreateService(
                root,
                new FakeRawSettings(),
                new FakeBlacklist(),
                new MacroFileStore(new AppPathProvider(Path.Combine(root, "macros"))),
                new FakeClipboardRepository());

            var wrongFormat = Path.Combine(root, "wrong-format.gccfg");
            await File.WriteAllTextAsync(wrongFormat, "{\"Format\":\"Other\",\"Version\":1,\"Payload\":{}}");
            await Assert.ThrowsAsync<InvalidDataException>(() => service.InspectAsync(wrongFormat, CancellationToken.None));

            var badVersion = Path.Combine(root, "bad-version.gccfg");
            await File.WriteAllTextAsync(badVersion, "{\"Format\":\"GestureClip.ConfigPackage\",\"Version\":99,\"Payload\":{}}");
            var versionError = await Assert.ThrowsAsync<InvalidDataException>(() => service.InspectAsync(badVersion, CancellationToken.None));
            Assert.Contains("不支持的配置包版本", versionError.Message);

            var options = new JsonSerializerOptions { WriteIndented = false, PropertyNameCaseInsensitive = true };
            var nullPayload = new ConfigPackagePayload { Settings = null! };
            var payloadJson = JsonSerializer.Serialize(nullPayload, options);
            var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson))).ToLowerInvariant();
            var document = new ConfigPackageDocument
            {
                Payload = nullPayload,
                Sha256 = sha
            };
            var nullCollectionsPath = Path.Combine(root, "null-collections.gccfg");
            await File.WriteAllTextAsync(nullCollectionsPath, JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
            var nullError = await Assert.ThrowsAsync<InvalidDataException>(() =>
                service.InspectAsync(nullCollectionsPath, CancellationToken.None));
            Assert.Contains("缺少内容", nullError.Message);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Export_cleans_temporary_file_when_destination_is_a_directory()
    {
        var root = CreateTempRoot();
        try
        {
            var destinationDirectory = Path.Combine(root, "package.gccfg");
            Directory.CreateDirectory(destinationDirectory);
            var service = CreateService(
                root,
                new FakeRawSettings(),
                new FakeBlacklist(),
                new MacroFileStore(new AppPathProvider(Path.Combine(root, "src"))),
                new FakeClipboardRepository());

            var error = await Record.ExceptionAsync(() => service.ExportAsync(destinationDirectory, CancellationToken.None));

            Assert.NotNull(error);
            Assert.True(error is IOException or UnauthorizedAccessException, $"Unexpected exception type: {error.GetType().Name}");
            Assert.True(Directory.Exists(destinationDirectory));
            Assert.False(File.Exists(destinationDirectory + ".tmp"));
            Assert.Empty(Directory.EnumerateFiles(root, "*.tmp"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Import_with_cancelled_token_leaves_target_unchanged()
    {
        var root = CreateTempRoot();
        try
        {
            var file = Path.Combine(root, "package.gccfg");
            var sourceSettings = new FakeRawSettings
            {
                Raw = new Dictionary<string, string> { ["Count"] = "3" }
            };
            var source = CreateService(
                root,
                sourceSettings,
                new FakeBlacklist { Items = [new AppBlacklistItem(Guid.NewGuid(), "bank.exe", true, false, "隐私")] },
                new MacroFileStore(new AppPathProvider(Path.Combine(root, "src"))),
                new FakeClipboardRepository());
            await source.ExportAsync(file, CancellationToken.None);

            var targetSettings = new FakeRawSettings
            {
                Raw = new Dictionary<string, string> { ["Old"] = "1" }
            };
            var targetBlacklist = new FakeBlacklist();
            var targetMacros = new MacroFileStore(new AppPathProvider(Path.Combine(root, "dst")));
            var targetRepository = new FakeClipboardRepository();
            var target = CreateService(root, targetSettings, targetBlacklist, targetMacros, targetRepository);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => target.ImportAsync(file, cts.Token));

            Assert.Equal(["Old"], targetSettings.Raw.Keys.ToArray());
            Assert.Empty(targetBlacklist.Items);
            Assert.Empty(await targetMacros.ReadAllAsync());
            Assert.Empty(targetRepository.Items);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    private static ConfigMigrationService CreateService(
        string root,
        FakeRawSettings settings,
        FakeBlacklist blacklist,
        MacroFileStore macros,
        FakeClipboardRepository repository)
    {
        return new ConfigMigrationService(
            settings,
            blacklist,
            macros,
            repository,
            new ClipboardHashService(),
            NullLogger<ConfigMigrationService>.Instance);
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestureclip-config-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteDirectory(string root)
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private sealed class FakeRawSettings : ISettingsService
    {
        public Dictionary<string, string> Raw { get; set; } = new(StringComparer.Ordinal);

        public T Get<T>(string key, T defaultValue) => defaultValue;
        public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyDictionary<string, string>> GetAllRawAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Raw, StringComparer.Ordinal));

        public Task ReplaceAllRawAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
        {
            Raw = new Dictionary<string, string>(values, StringComparer.Ordinal);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBlacklist : IAppBlacklistService
    {
        public List<AppBlacklistItem> Items { get; set; } = [];

        public Task<IReadOnlyList<AppBlacklistItem>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AppBlacklistItem>>(Items.ToArray());
        public Task AddAsync(string processName, bool blockClipboard, bool blockGesture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task UpdateAsync(Guid id, bool blockClipboard, bool blockGesture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsClipboardBlockedAsync(string? processName, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsGestureBlockedAsync(string? processName, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public bool IsGestureBlockedCached(string? processName) => false;

        public Task ReplaceAllAsync(IReadOnlyList<AppBlacklistItem> items, CancellationToken cancellationToken)
        {
            Items = items.ToList();
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClipboardRepository : UnsupportedClipboardSearchIndex, IClipboardRepository
    {
        private readonly ClipboardHashService _hash = new();
        public List<ClipboardItem> Items { get; } = [];

        public ClipboardItem AddText(string text, bool favorite, string? group)
        {
            var now = DateTimeOffset.UtcNow;
            var item = new ClipboardItem(
                Guid.NewGuid(),
                "text",
                text,
                text,
                _hash.ComputeHash(text),
                _hash.ComputePlainTextHash(text),
                "GestureClip",
                "gestureclip.snippet",
                false,
                favorite,
                false,
                0,
                now,
                now,
                null,
                SnippetGroup: group);
            Items.Add(item);
            return item;
        }

        public Task<ClipboardItem?> FindByHashAsync(string hash, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(item => item.Hash == hash));
        public Task InsertAsync(ClipboardItem item, CancellationToken cancellationToken)
        {
            Items.Add(item);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClipboardItem>>(Items.Take(limit).ToArray());
        public Task<ClipboardItem?> GetLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ClipboardItem?>(Items.FirstOrDefault());
        public Task IncrementUseCountAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken)
        {
            var index = Items.FindIndex(item => item.Id == id);
            if (index >= 0) Items[index] = Items[index] with { IsFavorite = isFavorite };
            return Task.CompletedTask;
        }

        public Task SetSnippetGroupAsync(Guid id, string? group, CancellationToken cancellationToken)
        {
            var index = Items.FindIndex(item => item.Id == id);
            var normalized = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
            if (index >= 0) Items[index] = Items[index] with { SnippetGroup = normalized };
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ClipboardItem>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClipboardItem>>(Items.ToArray());
        public Task<bool> IsProcessBlockedAsync(string? processName, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<int> GetCountAsync(CancellationToken cancellationToken) => Task.FromResult(Items.Count);
        public Task<int> ClearAllAsync(CancellationToken cancellationToken)
        {
            var count = Items.Count;
            Items.Clear();
            return Task.FromResult(count);
        }

        public Task<int> ClearUnpinnedAsync(CancellationToken cancellationToken) => Task.FromResult(0);
        public Task<int> CleanupAsync(int maxItems, int retentionDays, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
