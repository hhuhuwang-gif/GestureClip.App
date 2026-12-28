using System.IO.Compression;
using System.Text.Json;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Settings;
using GestureClip.Features.Clipboard;
using GestureClip.Infrastructure.Paths;
using GestureClip.Tests.Support;
using GestureClip.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed class ClipboardBackupServiceTests
{
    [Fact]
    public async Task Export_then_import_roundtrips_history_items()
    {
        var root = CreateTempRoot();
        try
        {
            var source = new FakeClipboardService();
            source.Items.Add(CreateItem("hello backup"));
            source.Items.Add(CreateItem("second backup"));
            var exporter = CreateService(root, source, new FakeSettingsService());
            var path = Path.Combine(root, "export", "history.gcbak");

            await exporter.ExportAsync(path, CancellationToken.None);
            Assert.True(File.Exists(path));

            var target = new FakeClipboardService();
            var importer = CreateService(root, target, new FakeSettingsService());
            var result = await importer.ImportAsync(path, CancellationToken.None);

            Assert.Equal(new ClipboardImportResult(2, 0, 2), result);
            Assert.Equal(["hello backup", "second backup"], target.Items.Select(item => item.TextContent ?? "").ToArray());

            var again = await importer.ImportAsync(path, CancellationToken.None);
            Assert.Equal(0, again.Imported);
            Assert.Equal(2, again.Skipped);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Import_rejects_corrupted_backup_file()
    {
        var root = CreateTempRoot();
        try
        {
            var path = Path.Combine(root, "broken.gcbak");
            await File.WriteAllTextAsync(path, "not a gzip backup");
            var service = CreateService(root, new FakeClipboardService(), new FakeSettingsService());

            var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
                service.ImportAsync(path, CancellationToken.None));
            Assert.Contains("损坏", error.Message);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Import_assigns_ids_to_items_missing_one_and_skips_invalid_hashes()
    {
        var root = CreateTempRoot();
        try
        {
            var path = Path.Combine(root, "manual.gcbak");
            var document = new ClipboardBackupDocument
            {
                Items =
                [
                    CreateItem("no id") with { Id = Guid.Empty },
                    CreateItem("no hash") with { Hash = "" }
                ]
            };
            await using (var file = File.Create(path))
            await using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
            {
                await JsonSerializer.SerializeAsync(gzip, document);
            }

            var target = new FakeClipboardService();
            var service = CreateService(root, target, new FakeSettingsService());

            var result = await service.ImportAsync(path, CancellationToken.None);

            Assert.Equal(1, result.Imported);
            Assert.Equal(1, result.Skipped);
            Assert.Equal(2, result.Total);
            Assert.NotEqual(Guid.Empty, Assert.Single(target.Items).Id);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Auto_backup_reads_history_once_and_respects_interval()
    {
        var root = CreateTempRoot();
        try
        {
            var clipboard = new FakeClipboardService();
            clipboard.Items.Add(CreateItem("auto one"));
            clipboard.Items.Add(CreateItem("auto two"));
            var service = CreateService(root, clipboard, new FakeSettingsService());

            var first = await service.RunAutoBackupIfDueAsync(CancellationToken.None);

            Assert.True(first.Ran);
            Assert.NotNull(first.Path);
            Assert.True(File.Exists(first.Path));
            Assert.Equal(2, first.Exported);
            Assert.Equal(1, clipboard.GetAllCalls);
            Assert.Single(service.ListBackups());

            var second = await service.RunAutoBackupIfDueAsync(CancellationToken.None);
            Assert.False(second.Ran);
            Assert.Equal(1, clipboard.GetAllCalls);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Auto_backup_skips_when_disabled_or_history_empty()
    {
        var root = CreateTempRoot();
        try
        {
            var clipboard = new FakeClipboardService();
            var disabledSettings = new FakeSettingsService();
            disabledSettings.Values[SettingKeys.ClipboardAutoBackupEnabled] = false;
            var disabled = CreateService(root, clipboard, disabledSettings);

            var skipped = await disabled.RunAutoBackupIfDueAsync(CancellationToken.None);
            Assert.False(skipped.Ran);
            Assert.Equal(0, clipboard.GetAllCalls);

            var enabled = CreateService(root, clipboard, new FakeSettingsService());
            var empty = await enabled.RunAutoBackupIfDueAsync(CancellationToken.None);
            Assert.False(empty.Ran);
            Assert.Equal(1, clipboard.GetAllCalls);
            Assert.Empty(enabled.ListBackups());
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task Auto_backup_removes_old_backups_beyond_keep_count()
    {
        var root = CreateTempRoot();
        try
        {
            var clipboard = new FakeClipboardService();
            clipboard.Items.Add(CreateItem("cleanup"));
            var settings = new FakeSettingsService();
            settings.Values[SettingKeys.ClipboardAutoBackupIntervalHours] = 1;
            settings.Values[SettingKeys.ClipboardAutoBackupKeepCount] = 2;
            var service = CreateService(root, clipboard, settings);
            Directory.CreateDirectory(service.BackupDirectory);
            var oldTime = DateTime.UtcNow.AddHours(-3);
            foreach (var name in new[] { "clipboard-auto-20260101-000001.gcbak", "clipboard-auto-20260101-000002.gcbak", "clipboard-auto-20260101-000003.gcbak" })
            {
                var path = Path.Combine(service.BackupDirectory, name);
                await File.WriteAllTextAsync(path, "old");
                File.SetLastWriteTimeUtc(path, oldTime.AddMinutes(oldTime.Minute));
                oldTime = oldTime.AddMinutes(1);
            }

            var result = await service.RunAutoBackupIfDueAsync(CancellationToken.None);

            Assert.True(result.Ran);
            Assert.Equal(2, result.RemovedOld);
            Assert.Equal(2, service.ListBackups().Count);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    private static ClipboardBackupService CreateService(
        string root,
        FakeClipboardService clipboard,
        ISettingsService settings)
    {
        return new ClipboardBackupService(
            clipboard,
            settings,
            new AppPathProvider(root),
            NullLogger<ClipboardBackupService>.Instance);
    }

    private static ClipboardItem CreateItem(string text)
    {
        var now = DateTimeOffset.UtcNow;
        return new ClipboardItem(
            Guid.NewGuid(),
            "text",
            text,
            text,
            "hash-" + Guid.NewGuid().ToString("N"),
            "plain-" + Guid.NewGuid().ToString("N"),
            "test.exe",
            "test.exe",
            false,
            true,
            false,
            0,
            now,
            now,
            null);
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestureclip-backup-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteDirectory(string root)
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private sealed class FakeClipboardService : UnsupportedClipboardSearchIndex, IClipboardService
    {
        public List<ClipboardItem> Items { get; } = [];
        public int GetAllCalls { get; private set; }

        public bool IsCaptureEnabled => true;
        public DateTimeOffset? SuppressCaptureUntil => null;

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetCaptureEnabledAsync(bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;
        public void SuppressCaptureFor(TimeSpan duration) { }
        public Task CaptureTextAsync(ClipboardCapture capture, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClipboardItem>>(Items.Take(limit).ToArray());
        public Task<ClipboardItem?> GetLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ClipboardItem?>(Items.FirstOrDefault());
        public Task PasteAsync(ClipboardItem item, PasteOptions options, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task CopyItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<int> DeleteItemsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ClipboardItem>> GetAllAsync(CancellationToken cancellationToken)
        {
            GetAllCalls++;
            return Task.FromResult<IReadOnlyList<ClipboardItem>>(Items.ToArray());
        }

        public Task<int> ImportItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken)
        {
            var imported = 0;
            foreach (var item in items)
            {
                if (Items.Any(existing => existing.Id == item.Id || existing.Hash == item.Hash))
                {
                    continue;
                }

                Items.Add(item);
                imported++;
            }

            return Task.FromResult(imported);
        }
    }
}
