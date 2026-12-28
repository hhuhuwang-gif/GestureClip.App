using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Settings;
using GestureClip.Infrastructure.Paths;
using Microsoft.Extensions.Logging;

namespace GestureClip.Features.Clipboard;

public sealed class ClipboardBackupService : IClipboardBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private const string AutoBackupPrefix = "clipboard-auto-";
    private const string BackupExtension = ".gcbak";

    private readonly IClipboardService _clipboardService;
    private readonly ISettingsService _settingsService;
    private readonly AppPathProvider _paths;
    private readonly ILogger<ClipboardBackupService> _logger;
    private readonly SemaphoreSlim _autoBackupGate = new(1, 1);

    public ClipboardBackupService(
        IClipboardService clipboardService,
        ISettingsService settingsService,
        AppPathProvider paths,
        ILogger<ClipboardBackupService> logger)
    {
        _clipboardService = clipboardService;
        _settingsService = settingsService;
        _paths = paths;
        _logger = logger;
    }

    public string BackupDirectory => Path.Combine(_paths.RootDirectory, "backups");

    public async Task<string> ExportAsync(string filePath, CancellationToken cancellationToken)
    {
        var items = await _clipboardService.GetAllAsync(cancellationToken);
        await WriteDocumentAsync(filePath, items, cancellationToken);
        _logger.LogInformation("Clipboard history backup exported. Items={ClipboardItemCount}, Path={Path}", items.Count, filePath);
        return filePath;
    }

    private async Task WriteDocumentAsync(
        string filePath,
        IReadOnlyList<ClipboardItem> items,
        CancellationToken cancellationToken)
    {
        var document = new ClipboardBackupDocument
        {
            FormatVersion = 1,
            ExportedAt = DateTimeOffset.UtcNow,
            AppVersion = GetAppVersion(),
            Items = items
        };
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = filePath + ".tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None,
                             bufferSize: 16384, useAsync: true))
            await using (var gzip = new GZipStream(file, CompressionLevel.Fastest, leaveOpen: false))
            {
                await JsonSerializer.SerializeAsync(gzip, document, JsonOptions, cancellationToken);
            }

            File.Move(temporary, filePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(temporary))
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to delete temporary clipboard backup file.");
                }
            }

            throw;
        }
    }

    public async Task<ClipboardImportResult> ImportAsync(string filePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("找不到剪贴板备份文件。", filePath);
        }

        ClipboardBackupDocument? document;
        try
        {
            await using var file = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 16384, useAsync: true);
            await using var gzip = new GZipStream(file, CompressionMode.Decompress);
            document = await JsonSerializer.DeserializeAsync<ClipboardBackupDocument>(gzip, JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("剪贴板备份文件损坏或不是有效的 GestureClip 备份。");
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("剪贴板备份文件损坏或不是有效的 GestureClip 备份。");
        }

        if (document is null || document.FormatVersion != 1 || document.Items is null)
        {
            throw new InvalidDataException("不支持或已损坏的剪贴板备份文件版本。");
        }

        var items = new List<ClipboardItem>(document.Items.Count);
        var invalid = 0;
        foreach (var item in document.Items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Hash))
            {
                invalid++;
                continue;
            }

            items.Add(item.Id == Guid.Empty ? item with { Id = Guid.NewGuid() } : item);
        }

        var imported = await _clipboardService.ImportItemsAsync(items, cancellationToken);
        var skipped = invalid + Math.Max(0, items.Count - imported);
        _logger.LogInformation(
            "Clipboard history backup imported. Imported={Imported}, Skipped={Skipped}", imported, skipped);
        return new ClipboardImportResult(imported, skipped, document.Items.Count);
    }

    public async Task<ClipboardAutoBackupResult> RunAutoBackupIfDueAsync(CancellationToken cancellationToken)
    {
        await _autoBackupGate.WaitAsync(cancellationToken);
        try
        {
            return await RunAutoBackupIfDueCoreAsync(cancellationToken);
        }
        finally
        {
            _autoBackupGate.Release();
        }
    }

    private async Task<ClipboardAutoBackupResult> RunAutoBackupIfDueCoreAsync(CancellationToken cancellationToken)
    {
        if (!_settingsService.Get(SettingKeys.ClipboardAutoBackupEnabled, true))
        {
            return new ClipboardAutoBackupResult(false, null, 0, 0);
        }

        Directory.CreateDirectory(BackupDirectory);
        var intervalHours = Math.Clamp(
            _settingsService.Get(SettingKeys.ClipboardAutoBackupIntervalHours, 24), 1, 168);
        var latest = ListBackups().FirstOrDefault();
        if (latest is not null &&
            DateTimeOffset.UtcNow - latest.CreatedAt < TimeSpan.FromHours(intervalHours))
        {
            return new ClipboardAutoBackupResult(false, null, 0, 0);
        }

        var items = await _clipboardService.GetAllAsync(cancellationToken);
        if (items.Count == 0)
        {
            return new ClipboardAutoBackupResult(false, null, 0, 0);
        }

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var path = Path.Combine(BackupDirectory, $"{AutoBackupPrefix}{stamp}{BackupExtension}");
        var unique = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(BackupDirectory, $"{AutoBackupPrefix}{stamp}-{unique++}{BackupExtension}");
        }

        await WriteDocumentAsync(path, items, cancellationToken);
        var removed = CleanupOldBackups(Math.Clamp(
            _settingsService.Get(SettingKeys.ClipboardAutoBackupKeepCount, 10), 1, 100));
        _logger.LogInformation(
            "Clipboard auto backup completed. Items={ClipboardItemCount}, RemovedOld={RemovedOld}", items.Count, removed);
        return new ClipboardAutoBackupResult(true, path, items.Count, removed);
    }

    public IReadOnlyList<ClipboardBackupFileInfo> ListBackups()
    {
        if (!Directory.Exists(BackupDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(BackupDirectory, AutoBackupPrefix + "*" + BackupExtension)
            .Select(path => new FileInfo(path))
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .Select(info => new ClipboardBackupFileInfo(
                info.FullName,
                info.Name,
                new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                info.Length))
            .ToArray();
    }

    private int CleanupOldBackups(int keepCount)
    {
        var backups = ListBackups();
        var removed = 0;
        foreach (var backup in backups.Skip(keepCount))
        {
            try
            {
                File.Delete(backup.Path);
                removed++;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to delete old clipboard backup.");
            }
        }

        return removed;
    }

    private static string GetAppVersion()
        => typeof(ClipboardBackupService).Assembly
               .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
           ?? typeof(ClipboardBackupService).Assembly.GetName().Version?.ToString()
           ?? "unknown";
}
