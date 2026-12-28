using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Configuration;
using GestureClip.Infrastructure.Macros;
using Microsoft.Extensions.Logging;

namespace GestureClip.Features.Configuration;

public sealed class ConfigMigrationService : IConfigMigrationService
{
    private static readonly JsonSerializerOptions PackageJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions PayloadJsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    private readonly ISettingsService _settingsService;
    private readonly IAppBlacklistService _appBlacklistService;
    private readonly MacroFileStore _macroFileStore;
    private readonly IClipboardRepository _clipboardRepository;
    private readonly IClipboardHashService _clipboardHashService;
    private readonly ILogger<ConfigMigrationService> _logger;

    public ConfigMigrationService(
        ISettingsService settingsService,
        IAppBlacklistService appBlacklistService,
        MacroFileStore macroFileStore,
        IClipboardRepository clipboardRepository,
        IClipboardHashService clipboardHashService,
        ILogger<ConfigMigrationService> logger)
    {
        _settingsService = settingsService;
        _appBlacklistService = appBlacklistService;
        _macroFileStore = macroFileStore;
        _clipboardRepository = clipboardRepository;
        _clipboardHashService = clipboardHashService;
        _logger = logger;
    }

    public async Task<ConfigPackageSummary> ExportAsync(string filePath, CancellationToken cancellationToken)
    {
        var settings = await _settingsService.GetAllRawAsync(cancellationToken);
        var blacklist = await _appBlacklistService.GetAllAsync(cancellationToken);
        var macros = await _macroFileStore.ReadAllAsync(cancellationToken);
        var clipboardItems = await _clipboardRepository.GetAllAsync(cancellationToken);
        var snippets = clipboardItems
            .Where(item => item.IsText && item.IsFavorite && !string.IsNullOrEmpty(item.TextContent))
            .Select(item => new SnippetConfig(item.TextContent!, item.SnippetGroup))
            .ToArray();
        var payload = new ConfigPackagePayload
        {
            Settings = new Dictionary<string, string>(settings, StringComparer.Ordinal),
            Blacklist = blacklist,
            Macros = macros,
            Snippets = snippets
        };
        var document = new ConfigPackageDocument
        {
            Format = ConfigPackageFormat.Identifier,
            Version = ConfigPackageFormat.CurrentVersion,
            ExportedAt = DateTimeOffset.UtcNow,
            AppVersion = GetAppVersion(),
            Payload = payload,
            Sha256 = ComputePayloadHash(payload)
        };

        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(document, PackageJsonOptions);
        var temporary = filePath + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, json, new UTF8Encoding(false), cancellationToken);
            File.Move(temporary, filePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            catch
            {
                // Preserve the original export failure; a leftover temp file is harmless.
            }

            throw;
        }

        _logger.LogInformation(
            "Config package exported. Settings={SettingsCount}, Blacklist={BlacklistCount}, Macros={MacroCount}, Snippets={SnippetCount}",
            payload.Settings.Count, payload.Blacklist.Count, payload.Macros.Count, payload.Snippets.Count);
        return ToSummary(document);
    }

    public async Task<ConfigPackageSummary> InspectAsync(string filePath, CancellationToken cancellationToken)
    {
        var document = await ReadAndValidateAsync(filePath, cancellationToken);
        return ToSummary(document);
    }

    public async Task<ConfigImportResult> ImportAsync(string filePath, CancellationToken cancellationToken)
    {
        var document = await ReadAndValidateAsync(filePath, cancellationToken);
        var payload = document.Payload;
        foreach (var macro in payload.Macros)
        {
            macro.Validate();
        }

        cancellationToken.ThrowIfCancellationRequested();
        await _settingsService.ReplaceAllRawAsync(payload.Settings, cancellationToken);
        await _appBlacklistService.ReplaceAllAsync(payload.Blacklist, cancellationToken);
        var macrosImported = await _macroFileStore.ImportAsync(payload.Macros, cancellationToken);
        var snippetsImported = 0;
        foreach (var snippet in payload.Snippets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = snippet.Text?.Trim();
            if (string.IsNullOrEmpty(text)) continue;
            var group = string.IsNullOrWhiteSpace(snippet.Group) ? null : snippet.Group.Trim();
            var hash = _clipboardHashService.ComputeHash(text);
            var existing = await _clipboardRepository.FindByHashAsync(hash, cancellationToken);
            if (existing is null)
            {
                var now = DateTimeOffset.UtcNow;
                await _clipboardRepository.InsertAsync(new ClipboardItem(
                    Guid.NewGuid(),
                    "text",
                    text,
                    CreatePreview(text),
                    hash,
                    _clipboardHashService.ComputePlainTextHash(text),
                    "GestureClip",
                    "gestureclip.snippet",
                    false,
                    true,
                    false,
                    0,
                    now,
                    now,
                    null,
                    SnippetGroup: group), cancellationToken);
            }
            else
            {
                await _clipboardRepository.SetFavoriteAsync(existing.Id, true, cancellationToken);
                await _clipboardRepository.SetSnippetGroupAsync(existing.Id, group, cancellationToken);
            }

            snippetsImported++;
        }

        _logger.LogInformation(
            "Config package imported. Settings={SettingsCount}, Blacklist={BlacklistCount}, Macros={MacrosImported}, Snippets={SnippetsImported}",
            payload.Settings.Count, payload.Blacklist.Count, macrosImported, snippetsImported);
        return new ConfigImportResult(
            payload.Settings.Count,
            payload.Blacklist.Count,
            macrosImported,
            snippetsImported);
    }

    private async Task<ConfigPackageDocument> ReadAndValidateAsync(string filePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("找不到配置包文件。", filePath);
        }

        ConfigPackageDocument? document;
        try
        {
            var json = await File.ReadAllTextAsync(filePath, cancellationToken);
            document = JsonSerializer.Deserialize<ConfigPackageDocument>(json, PackageJsonOptions);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("配置包不是有效的 JSON 文件。");
        }

        if (document is null ||
            !string.Equals(document.Format, ConfigPackageFormat.Identifier, StringComparison.Ordinal))
        {
            throw new InvalidDataException("不是 GestureClip 配置包文件。");
        }

        if (document.Version < ConfigPackageFormat.MinimumVersion ||
            document.Version > ConfigPackageFormat.CurrentVersion)
        {
            throw new InvalidDataException($"不支持的配置包版本：{document.Version}。");
        }

        if (document.Payload is null ||
            document.Payload.Settings is null ||
            document.Payload.Blacklist is null ||
            document.Payload.Macros is null ||
            document.Payload.Snippets is null)
        {
            throw new InvalidDataException("配置包缺少内容。");
        }

        var expected = ComputePayloadHash(document.Payload);
        if (!string.Equals(expected, document.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("配置包校验失败（SHA-256 不匹配），文件可能已损坏或被修改。");
        }

        if (document.Payload.Macros.Any(macro => macro is null) ||
            document.Payload.Blacklist.Any(entry => entry is null) ||
            document.Payload.Snippets.Any(snippet => snippet is null))
        {
            throw new InvalidDataException("配置包内容包含空条目，文件可能已损坏。");
        }

        return document;
    }

    private static string ComputePayloadHash(ConfigPackagePayload payload)
    {
        var json = JsonSerializer.Serialize(payload, PayloadJsonOptions);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static ConfigPackageSummary ToSummary(ConfigPackageDocument document)
    {
        return new ConfigPackageSummary(
            document.Payload.Settings.Count,
            document.Payload.Blacklist.Count,
            document.Payload.Macros.Count,
            document.Payload.Snippets.Count,
            document.ExportedAt,
            document.AppVersion);
    }

    private static string CreatePreview(string text)
    {
        var singleLine = text.ReplaceLineEndings(" ").Trim();
        return singleLine.Length > 80 ? singleLine[..80] + "…" : singleLine;
    }

    private static string GetAppVersion()
        => typeof(ConfigMigrationService).Assembly
               .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
           ?? typeof(ConfigMigrationService).Assembly.GetName().Version?.ToString()
           ?? "unknown";
}
