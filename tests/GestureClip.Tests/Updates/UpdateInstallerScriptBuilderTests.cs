using GestureClip.Infrastructure.Updates;
using Xunit;

namespace GestureClip.Tests.Updates;

public sealed class UpdateInstallerScriptBuilderTests
{
    [Fact]
    public void Build_creates_cover_install_script_that_preserves_local_data_and_restarts_app()
    {
        var script = UpdateInstallerScriptBuilder.Build(
            new UpdateInstallerScriptOptions(
                SourceDirectory: @"C:\Temp\GestureClipUpdate",
                InstallDirectory: @"C:\Apps\GestureClip",
                ExecutableName: "GestureClip.exe",
                ParentProcessId: 4242));

        Assert.Contains("$ParentProcessId = 4242", script);
        Assert.Contains("Wait-ForParentProcess", script);
        Assert.Contains("Get-Process -Id $ParentProcessId", script);
        Assert.Contains("WaitForExit($ParentExitTimeoutSeconds * 1000)", script);
        Assert.Contains("robocopy", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("C:\\Temp\\GestureClipUpdate", script);
        Assert.Contains("C:\\Apps\\GestureClip", script);
        Assert.Contains("\"gestureclip.db\", \"gestureclip.db-shm\", \"gestureclip.db-wal\"", script);
        Assert.Contains("\"/XD\", \"logs\"", script);
        Assert.Contains("Source $ExecutableName", script);
        Assert.Contains("Join-Path $Destination $ExecutableName", script);
        Assert.Contains("Start-Process -FilePath $targetExe", script);
        Assert.Contains("update-error.log", script);
        Assert.Contains("$BackupRoot", script);
        Assert.Contains("update-backup", script);
        Assert.Contains("rolling back previous version", script);
        Assert.Contains("备份旧版本失败", script);
        Assert.DoesNotContain("timeout /t 2", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_escapes_single_quotes_in_powershell_literals()
    {
        var script = UpdateInstallerScriptBuilder.Build(
            new UpdateInstallerScriptOptions(
                SourceDirectory: @"C:\Temp\Bob's Update",
                InstallDirectory: @"C:\Apps\Bob's App",
                ExecutableName: "Bob's.exe",
                ParentProcessId: 7));

        Assert.Contains("C:\\Temp\\Bob''s Update", script);
        Assert.Contains("C:\\Apps\\Bob''s App", script);
        Assert.Contains("$ExecutableName = 'Bob''s.exe'", script);
    }
}
