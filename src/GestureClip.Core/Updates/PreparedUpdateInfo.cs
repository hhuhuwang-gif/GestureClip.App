namespace GestureClip.Core.Updates;

/// <summary>Metadata for an update package that has been downloaded and verified ahead of time.</summary>
public sealed record PreparedUpdateInfo(
    string TagName,
    string Version,
    string PackageKind,
    string AssetName,
    string PackagePath,
    string UpdateRoot,
    string Sha256,
    DateTimeOffset PreparedAt);
