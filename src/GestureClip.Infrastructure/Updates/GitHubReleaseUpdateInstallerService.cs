using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Updates;
using Microsoft.Extensions.Logging;

namespace GestureClip.Infrastructure.Updates;

public sealed class GitHubReleaseUpdateInstallerService : IUpdateInstallerService
{
    private const string PreparedMetadataFileName = "prepared.json";
    private static readonly JsonSerializerOptions MetadataJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<GitHubReleaseUpdateInstallerService> _logger;
    private readonly object _preparedSync = new();
    private PreparedUpdateInfo? _prepared;

    public GitHubReleaseUpdateInstallerService(HttpClient httpClient, ILogger<GitHubReleaseUpdateInstallerService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        GitHubReleaseUpdateCheckService.EnsureUserAgent(_httpClient);
    }

    public bool HasPreparedUpdate
    {
        get
        {
            var prepared = GetPrepared();
            return prepared is not null && File.Exists(prepared.PackagePath);
        }
    }

    public string? PreparedVersion => GetPrepared()?.Version;

    public async Task<bool> PrepareUpdateAsync(CancellationToken cancellationToken = default)
    {
        var checkService = new GitHubReleaseUpdateCheckService(_httpClient);
        var release = await checkService.GetLatestReleaseAsync(cancellationToken);
        var currentVersion = GitHubReleaseUpdateCheckService.GetCurrentVersion();
        if (!UpdateVersionComparer.IsNewerRelease(currentVersion, release.TagName))
        {
            _logger.LogInformation(
                "Update preload skipped; current version {CurrentVersion} is not older than {LatestVersion}.",
                currentVersion,
                release.TagName);
            return false;
        }

        var preferPortable = !IsInstalledLayout();
        var selected = ReleasePackageSelector.Select(release.Assets, preferPortable);
        if (selected is null)
        {
            throw new InvalidOperationException(
                "最新版本没有可用的 Windows 安装包（需要 Setup.exe、Setup zip 或 win-x64 zip）。");
        }

        var expectedSha256 = ReleaseAssetDigest.RequireSha256(selected.Digest, selected.Name);
        var updateRoot = Path.Combine(Path.GetTempPath(), "GestureClip", "update", release.TagName);
        var downloadPath = Path.Combine(updateRoot, selected.Name);
        Directory.CreateDirectory(updateRoot);

        _logger.LogInformation(
            "Downloading verified update package. Kind={Kind} Asset={AssetName} PreferPortable={PreferPortable}",
            selected.Kind,
            selected.Name,
            preferPortable);
        await GitHubUpdateTransport.DownloadToFileAsync(
            selected.BrowserDownloadUrl,
            downloadPath,
            expectedSha256,
            cancellationToken);

        var prepared = new PreparedUpdateInfo(
            release.TagName,
            release.TagName,
            selected.Kind.ToString(),
            selected.Name,
            downloadPath,
            updateRoot,
            expectedSha256,
            DateTimeOffset.UtcNow);
        lock (_preparedSync)
        {
            _prepared = prepared;
        }

        var metadataPath = Path.Combine(updateRoot, PreparedMetadataFileName);
        await File.WriteAllTextAsync(
            metadataPath,
            JsonSerializer.Serialize(prepared, MetadataJsonOptions),
            cancellationToken);
        _logger.LogInformation(
            "Update package prepared. Version={Version} Kind={Kind} Asset={AssetName}",
            prepared.Version,
            prepared.PackageKind,
            prepared.AssetName);
        return true;
    }

    public async Task<bool> ApplyPreparedUpdateAsync(CancellationToken cancellationToken = default)
    {
        var prepared = GetPrepared();
        if (prepared is null || !File.Exists(prepared.PackagePath))
        {
            _logger.LogWarning("No verified update package is prepared for apply.");
            return false;
        }

        if (!Enum.TryParse<ReleasePackageSelector.PackageKind>(prepared.PackageKind, out var kind))
        {
            _logger.LogWarning("Prepared update has unknown package kind {Kind}.", prepared.PackageKind);
            return false;
        }

        switch (kind)
        {
            case ReleasePackageSelector.PackageKind.SetupExe:
                await LaunchSetupExeAsync(prepared.PackagePath, cancellationToken);
                break;
            case ReleasePackageSelector.PackageKind.SetupZip:
                await LaunchSetupZipAsync(prepared.PackagePath, prepared.UpdateRoot, cancellationToken);
                break;
            case ReleasePackageSelector.PackageKind.PortableZip:
                await LaunchPortableZipCoverUpdateAsync(prepared.PackagePath, prepared.UpdateRoot, cancellationToken);
                break;
            default:
                throw new InvalidOperationException("未知的安装包类型。");
        }

        _logger.LogInformation(
            "Prepared update applied. Version={Version} Kind={Kind}",
            prepared.Version,
            prepared.PackageKind);
        return true;
    }

    public async Task StartCoverUpdateAsync(CancellationToken cancellationToken = default)
    {
        var prepared = await PrepareUpdateAsync(cancellationToken);
        if (!prepared)
        {
            throw new InvalidOperationException("当前已是最新版本，无需更新。");
        }

        if (!await ApplyPreparedUpdateAsync(cancellationToken))
        {
            throw new InvalidOperationException("已准备的更新包不可用，请重试。");
        }
    }

    private PreparedUpdateInfo? GetPrepared()
    {
        lock (_preparedSync)
        {
            if (_prepared is not null)
            {
                return _prepared;
            }
        }

        var loaded = TryLoadPreparedFromDisk();
        if (loaded is not null)
        {
            lock (_preparedSync)
            {
                _prepared ??= loaded;
            }
        }

        return loaded;
    }

    private PreparedUpdateInfo? TryLoadPreparedFromDisk()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "GestureClip", "update");
            if (!Directory.Exists(root))
            {
                return null;
            }

            PreparedUpdateInfo? newest = null;
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                var metadataPath = Path.Combine(directory, PreparedMetadataFileName);
                if (!File.Exists(metadataPath))
                {
                    continue;
                }

                try
                {
                    var info = JsonSerializer.Deserialize<PreparedUpdateInfo>(
                        File.ReadAllText(metadataPath), MetadataJsonOptions);
                    if (info is null || !File.Exists(info.PackagePath))
                    {
                        continue;
                    }

                    if (newest is null || info.PreparedAt > newest.PreparedAt)
                    {
                        newest = info;
                    }
                }
                catch
                {
                    // Ignore corrupt metadata from an interrupted preload.
                }
            }

            return newest;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to scan prepared update metadata.");
            return null;
        }
    }

    private static bool IsInstalledLayout()
    {
        var installDirectory = AppContext.BaseDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData))
        {
            return false;
        }

        var installedDirectory = Path.Combine(localAppData, "Programs", "GestureClip")
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(installDirectory, installedDirectory, StringComparison.OrdinalIgnoreCase);
    }

    private Task LaunchSetupExeAsync(string setupExePath, CancellationToken cancellationToken)
    {
        var args = DetectSilentArgs(setupExePath);
        StartRequired(new ProcessStartInfo
        {
            FileName = setupExePath,
            Arguments = args,
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(setupExePath) ?? Environment.CurrentDirectory
        });
        _logger.LogInformation("Setup.exe launched for upgrade. Args={Args}", args);
        return Task.CompletedTask;
    }

    private Task LaunchSetupZipAsync(string zipPath, string updateRoot, CancellationToken cancellationToken)
    {
        var extractPath = Path.Combine(updateRoot, "setup-package");
        if (Directory.Exists(extractPath))
        {
            Directory.Delete(extractPath, recursive: true);
        }

        ZipFile.ExtractToDirectory(zipPath, extractPath, overwriteFiles: true);

        var setupCmd = Directory.EnumerateFiles(extractPath, "Setup.cmd", SearchOption.AllDirectories).FirstOrDefault()
            ?? Directory.EnumerateFiles(extractPath, "install.ps1", SearchOption.AllDirectories).FirstOrDefault();
        if (setupCmd is null)
        {
            throw new InvalidOperationException("Setup 包内找不到 Setup.cmd / install.ps1。");
        }

        if (setupCmd.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            StartRequired(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{setupCmd}\" -Silent",
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(setupCmd)!
            });
        }
        else
        {
            StartRequired(new ProcessStartInfo
            {
                FileName = setupCmd,
                Arguments = "/S",
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(setupCmd)!
            });
        }

        _logger.LogInformation("Setup package installer launched from {SetupPath}.", setupCmd);
        return Task.CompletedTask;
    }

    private async Task LaunchPortableZipCoverUpdateAsync(
        string zipPath,
        string updateRoot,
        CancellationToken cancellationToken)
    {
        var extractPath = Path.Combine(updateRoot, "package");
        if (Directory.Exists(extractPath))
        {
            Directory.Delete(extractPath, recursive: true);
        }

        ZipFile.ExtractToDirectory(zipPath, extractPath, overwriteFiles: true);

        var installDirectory = AppContext.BaseDirectory.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        var executableName = Path.GetFileName(
            Environment.ProcessPath ?? Path.Combine(installDirectory, "GestureClip.exe"));
        var scriptPath = Path.Combine(updateRoot, "install-update.ps1");
        var options = new UpdateInstallerScriptOptions(
            extractPath,
            installDirectory,
            executableName,
            Environment.ProcessId);
        await File.WriteAllTextAsync(
            scriptPath,
            UpdateInstallerScriptBuilder.Build(options),
            cancellationToken);

        StartRequired(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
            UseShellExecute = true,
            WorkingDirectory = updateRoot,
            WindowStyle = ProcessWindowStyle.Normal
        });
        _logger.LogInformation("Legacy portable cover update started from {ScriptPath}.", scriptPath);
    }

    private static string DetectSilentArgs(string setupExePath)
    {
        // Inno Setup common silent flags. Harmless if ignored by unknown setup hosts.
        var name = Path.GetFileName(setupExePath);
        if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
        {
            return "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS";
        }

        return "";
    }

    private static void StartRequired(ProcessStartInfo startInfo)
    {
        if (Process.Start(startInfo) is null)
        {
            throw new InvalidOperationException($"无法启动更新进程：{startInfo.FileName}");
        }
    }
}
