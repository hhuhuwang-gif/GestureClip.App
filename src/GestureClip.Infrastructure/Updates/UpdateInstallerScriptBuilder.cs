namespace GestureClip.Infrastructure.Updates;

public static class UpdateInstallerScriptBuilder
{
    private const int ParentExitTimeoutSeconds = 60;

    public static string Build(UpdateInstallerScriptOptions options)
    {
        Validate(options);
        return string.Join(
            Environment.NewLine,
            BuildHeader(options),
            WaitForParentScript,
            InstallAndRestartScript);
    }

    private static string BuildHeader(UpdateInstallerScriptOptions options)
    {
        var source = Quote(options.SourceDirectory);
        var destination = Quote(options.InstallDirectory);
        var executable = Quote(options.ExecutableName);
        return $$"""
$ErrorActionPreference = 'Stop'
$ParentProcessId = {{options.ParentProcessId}}
$Source = '{{source}}'
$Destination = '{{destination}}'
$ExecutableName = '{{executable}}'
$ParentExitTimeoutSeconds = {{ParentExitTimeoutSeconds}}
$BackupRoot = Join-Path $env:TEMP "GestureClip\update-backup"
""";
    }

    private const string WaitForParentScript = """
function Wait-ForParentProcess {
    $parent = Get-Process -Id $ParentProcessId -ErrorAction SilentlyContinue
    if ($null -eq $parent) {
        return
    }
    try {
        if (-not $parent.WaitForExit($ParentExitTimeoutSeconds * 1000)) {
            throw "等待 GestureClip 退出超时，未修改任何程序文件。"
        }
    }
    finally {
        $parent.Dispose()
    }
}
""";

    private const string InstallAndRestartScript = """
try {
    Write-Host "Waiting for GestureClip to exit..."
    Wait-ForParentProcess
    $sourceExe = Join-Path $Source $ExecutableName
    if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {
        throw "更新包缺少 $ExecutableName。"
    }

    if (Test-Path -LiteralPath $BackupRoot) {
        Remove-Item -LiteralPath $BackupRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $Destination) {
        $backupArgs = @(
            $Destination, $BackupRoot, "/E", "/R:3", "/W:1",
            "/NFL", "/NDL", "/NJH", "/NJS", "/NP",
            "/XF", "gestureclip.db", "gestureclip.db-shm", "gestureclip.db-wal",
            "/XD", "logs"
        )
        & robocopy @backupArgs | Out-Null
        if ($LASTEXITCODE -ge 8) {
            throw "备份旧版本失败，Robocopy exit code: $LASTEXITCODE"
        }
    }

    Write-Host "Installing update..."
    try {
        $roboArgs = @(
            $Source, $Destination, "/E", "/R:5", "/W:1",
            "/NFL", "/NDL", "/NJH", "/NJS", "/NP",
            "/XF", "gestureclip.db", "gestureclip.db-shm", "gestureclip.db-wal",
            "/XD", "logs"
        )
        & robocopy @roboArgs | Out-Null
        if ($LASTEXITCODE -ge 8) {
            throw "覆盖更新失败，Robocopy exit code: $LASTEXITCODE"
        }
    }
    catch {
        if (Test-Path -LiteralPath $BackupRoot) {
            Write-Host "Update failed, rolling back previous version..."
            $rollbackArgs = @(
                $BackupRoot, $Destination, "/E", "/R:3", "/W:1",
                "/NFL", "/NDL", "/NJH", "/NJS", "/NP",
                "/XF", "gestureclip.db", "gestureclip.db-shm", "gestureclip.db-wal",
                "/XD", "logs"
            )
            & robocopy @rollbackArgs | Out-Null
        }
        throw
    }

    $targetExe = Join-Path $Destination $ExecutableName
    if (-not (Test-Path -LiteralPath $targetExe -PathType Leaf)) {
        throw "更新后找不到 $targetExe。"
    }

    Write-Host "Restarting GestureClip..."
    Start-Process -FilePath $targetExe -WorkingDirectory $Destination
    Start-Sleep -Milliseconds 500
    Remove-Item -LiteralPath $Source -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
    exit 0
}
catch {
    $message = $_.Exception.Message
    try {
        $logDirectory = Join-Path $env:TEMP "GestureClip"
        New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
        Add-Content -LiteralPath (Join-Path $logDirectory "update-error.log") -Value "[$(Get-Date -Format o)] $message"
    }
    catch {}
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.MessageBox]::Show($message, "GestureClip 更新失败") | Out-Null
    }
    catch {}
    exit 1
}
""";

    private static void Validate(UpdateInstallerScriptOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.SourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.InstallDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ExecutableName);
        if (options.ParentProcessId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "ParentProcessId must be positive.");
        }
    }

    private static string Quote(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}

public sealed record UpdateInstallerScriptOptions(
    string SourceDirectory,
    string InstallDirectory,
    string ExecutableName,
    int ParentProcessId);
