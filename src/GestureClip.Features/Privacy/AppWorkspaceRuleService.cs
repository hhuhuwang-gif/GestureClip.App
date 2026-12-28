using System.Text.Json;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Privacy;
using GestureClip.Core.Settings;
using Microsoft.Extensions.Logging;

namespace GestureClip.Features.Privacy;

public sealed class AppWorkspaceRuleService : IAppWorkspaceRuleService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    private static readonly string[] ValidFilters =
    [
        "All", "Pinned", "Favorites", "Text", "Images", "Links"
    ];

    private readonly ISettingsService _settingsService;
    private readonly ILogger<AppWorkspaceRuleService> _logger;
    private readonly object _sync = new();
    private Dictionary<string, AppWorkspaceRule> _rules = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public AppWorkspaceRuleService(ISettingsService settingsService, ILogger<AppWorkspaceRuleService> logger)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AppWorkspaceRule>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await RefreshAsync(cancellationToken);
        lock (_sync)
        {
            return _rules.Values
                .OrderBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public async Task SetAsync(
        string processName,
        string filter,
        string? keyword = null,
        string? note = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeProcessName(processName);
        if (normalized is null)
        {
            throw new ArgumentException("Process name cannot be empty.", nameof(processName));
        }

        var normalizedFilter = NormalizeFilter(filter);
        var normalizedKeyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        await RefreshAsync(cancellationToken);
        lock (_sync)
        {
            _rules[normalized] = new AppWorkspaceRule(normalized, normalizedFilter, normalizedKeyword, note);
        }

        await PersistAsync(cancellationToken);
    }

    public async Task DeleteAsync(string processName, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeProcessName(processName);
        if (normalized is null)
        {
            return;
        }

        await RefreshAsync(cancellationToken);
        lock (_sync)
        {
            _rules.Remove(normalized);
        }

        await PersistAsync(cancellationToken);
    }

    public AppWorkspaceRule? TryGetRule(string? processName)
    {
        EnsureLoadedSync();
        var normalized = NormalizeProcessName(processName);
        if (normalized is null)
        {
            return null;
        }

        lock (_sync)
        {
            return _rules.TryGetValue(normalized, out var rule) ? rule : null;
        }
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var json = _settingsService.Get(SettingKeys.AppClipboardWorkspaceRulesJson, "[]");
            var map = new Dictionary<string, AppWorkspaceRule>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(json))
            {
                var list = JsonSerializer.Deserialize<List<AppWorkspaceRuleDto>>(json, JsonOptions);
                if (list is not null)
                {
                    foreach (var dto in list)
                    {
                        var name = NormalizeProcessName(dto.ProcessName);
                        if (name is null)
                        {
                            continue;
                        }

                        var keyword = string.IsNullOrWhiteSpace(dto.Keyword) ? null : dto.Keyword.Trim();
                        map[name] = new AppWorkspaceRule(
                            name, NormalizeFilter(dto.Filter), keyword, dto.Note);
                    }
                }
            }

            lock (_sync)
            {
                _rules = map;
                _loaded = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load app workspace rules.");
            lock (_sync)
            {
                _rules = new Dictionary<string, AppWorkspaceRule>(StringComparer.OrdinalIgnoreCase);
                _loaded = true;
            }
        }

        return Task.CompletedTask;
    }

    private void EnsureLoadedSync()
    {
        if (_loaded)
        {
            return;
        }

        RefreshAsync().GetAwaiter().GetResult();
    }

    private async Task PersistAsync(CancellationToken cancellationToken)
    {
        List<AppWorkspaceRuleDto> list;
        lock (_sync)
        {
            list = _rules.Values
                .Select(r => new AppWorkspaceRuleDto
                {
                    ProcessName = r.ProcessName,
                    Filter = r.Filter,
                    Keyword = r.Keyword,
                    Note = r.Note
                })
                .OrderBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        var json = JsonSerializer.Serialize(list, JsonOptions);
        await _settingsService.SetAsync(SettingKeys.AppClipboardWorkspaceRulesJson, json, cancellationToken);
    }

    private static string? NormalizeProcessName(string? processName)
    {
        var normalized = processName?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        if (!normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            normalized += ".exe";
        }

        return normalized;
    }

    private static string NormalizeFilter(string? filter)
    {
        var trimmed = filter?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return "All";
        }

        foreach (var valid in ValidFilters)
        {
            if (valid.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return valid;
            }
        }

        return "All";
    }

    private sealed class AppWorkspaceRuleDto
    {
        public string ProcessName { get; set; } = "";
        public string Filter { get; set; } = "All";
        public string? Keyword { get; set; }
        public string? Note { get; set; }
    }
}
