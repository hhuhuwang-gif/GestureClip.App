using GestureClip.Core.Macros;
using GestureClip.Core.Privacy;

namespace GestureClip.Core.Configuration;

public sealed record ConfigPackageDocument
{
    public string Format { get; init; } = ConfigPackageFormat.Identifier;
    public int Version { get; init; } = ConfigPackageFormat.CurrentVersion;
    public DateTimeOffset ExportedAt { get; init; } = DateTimeOffset.UtcNow;
    public string AppVersion { get; init; } = "";
    public ConfigPackagePayload Payload { get; init; } = new();
    public string Sha256 { get; init; } = "";
}

public sealed record ConfigPackagePayload
{
    public Dictionary<string, string> Settings { get; init; } = new(StringComparer.Ordinal);
    public IReadOnlyList<AppBlacklistItem> Blacklist { get; init; } = [];
    public IReadOnlyList<RecordedMacro> Macros { get; init; } = [];
    public IReadOnlyList<SnippetConfig> Snippets { get; init; } = [];
}

public sealed record SnippetConfig(string Text, string? Group);

public sealed record ConfigPackageSummary(
    int SettingsCount,
    int BlacklistCount,
    int MacroCount,
    int SnippetCount,
    DateTimeOffset ExportedAt,
    string AppVersion);

public sealed record ConfigImportResult(
    int SettingsRestored,
    int BlacklistRestored,
    int MacrosImported,
    int SnippetsImported);

public static class ConfigPackageFormat
{
    public const string Identifier = "GestureClip.ConfigPackage";
    public const int CurrentVersion = 1;
    public const int MinimumVersion = 1;
}
