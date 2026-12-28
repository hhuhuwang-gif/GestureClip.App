using Xunit;
using GestureClip.Tests.TestDoubles;

namespace GestureClip.Tests.App;

public sealed class ReleaseEngineeringTests
{
    [Fact]
    public void App_project_uses_v0651_beta_version_metadata()
    {
        var project = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "GestureClip.App.csproj"));

        Assert.Contains("<Version>0.6.51-beta</Version>", project);
        Assert.Contains("<FileVersion>0.6.51.0</FileVersion>", project);
        Assert.Contains("<AssemblyVersion>0.6.51.0</AssemblyVersion>", project);
        Assert.Contains("<InformationalVersion>0.6.51 Beta</InformationalVersion>", project);
    }

    [Fact]
    public void Startup_log_includes_human_readable_version()
    {
        var app = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "App.xaml.cs"));

        Assert.Contains("AssemblyInformationalVersionAttribute", app);
        Assert.Contains("GestureClip v{AppVersion} started.", app);
    }

    [Fact]
    public void Publish_script_creates_single_beta_package_and_checksum()
    {
        var script = File.ReadAllText(FindRepositoryFile("scripts", "publish-win-x64.ps1"));

        Assert.Contains("GestureClip-v$packageVersion-win-x64.zip", script);
        Assert.DoesNotContain("GestureClip-v$packageVersion-update-win-x64.zip", script);
        Assert.Contains("UPDATE.md", script);
        Assert.Contains("HELP.md", script);
        Assert.Contains("BETA_TEST.md", script);
        Assert.Contains("KNOWN_ISSUES.md", script);
        Assert.Contains("CHANGELOG.md", script);
        Assert.Contains("Get-FileHash", script);
        Assert.Contains("SHA256SUMS.txt", script);
        Assert.Contains("PRIVACY.md", script);
        Assert.True(script.IndexOf("sign-release.ps1", StringComparison.Ordinal)
            < script.IndexOf("Compress-Archive", StringComparison.Ordinal));
        Assert.True(script.IndexOf("Compress-Archive", StringComparison.Ordinal)
            < script.IndexOf("Get-FileHash", StringComparison.Ordinal));
        var setup = File.ReadAllText(FindRepositoryFile("scripts", "build-setup.ps1"));
        Assert.DoesNotContain("\"-Path\", $PublishDir", setup);
        // Local runtime data must be stripped from the package. The removals go through
        // Remove-BuildOutput so a deletion guard that reports a late failure cannot abort publish.
        Assert.Contains("Remove-BuildOutput (Join-Path $output $name)", script);
        Assert.Contains("\"gestureclip.db\", \"gestureclip.db-shm\", \"gestureclip.db-wal\", \"logs\"", script);
        Assert.Contains("Remove-BuildOutput $pdb.FullName", script);
        Assert.Contains("Remove-BuildOutput $output", script);

        var checkScript = File.ReadAllText(FindRepositoryFile("scripts", "check-release.ps1"));
        Assert.Contains("GestureClip-v$packageVersion-win-x64.zip", checkScript);
        Assert.DoesNotContain("GestureClip-v$packageVersion-update-win-x64.zip", checkScript);

        Assert.NotNull(FindRepositoryFileOptional("scripts", "build-setup.ps1"));
        Assert.NotNull(FindRepositoryFileOptional("scripts", "sign-release.ps1"));
        Assert.NotNull(FindRepositoryFileOptional("scripts", "install", "Setup.cmd"));
        Assert.NotNull(FindRepositoryFileOptional("scripts", "install", "install.ps1"));
    }

    [Fact]
    public void Launcher_rebuilds_instead_of_starting_a_stale_binary()
    {
        var launcher = File.ReadAllText(FindRepositoryFile("Start-GestureClip.bat"));
        var quickScript = File.ReadAllText(FindRepositoryFile("scripts", "build-quick.ps1"));

        // 源码比产物新时要先重建，不能像旧实现那样打印警告后照样启动旧 exe
        Assert.Contains("check-build-freshness.ps1", launcher);
        Assert.Contains("if /i \"%STATE%\"==\"FRESH\" goto launch", launcher);
        Assert.Contains("build-quick.ps1", launcher);
        Assert.Contains("publish-win-x64.ps1", launcher);
        Assert.Contains("--quick", launcher);
        Assert.Contains("--no-build", launcher);
        Assert.Contains("--packaged", launcher);
        Assert.DoesNotContain("timeout /t 5", launcher);

        // 一键启动：默认路径不能卡在交互菜单上，--ask 才显示选择菜单
        Assert.Contains("--ask", launcher);
        var defaultFlow = launcher.Substring(0, launcher.IndexOf(":ask_menu", StringComparison.Ordinal));
        Assert.DoesNotContain("choice /c", defaultFlow);
        Assert.DoesNotContain("pause", defaultFlow);

        Assert.Contains("$Configuration = \"Debug\"", quickScript);
        Assert.Contains("\"build\", $project, \"-c\", $Configuration", quickScript);
    }

    [Fact]
    public void CI_runs_dotnet_and_rust_tests()
    {
        var ci = File.ReadAllText(FindRepositoryFile(".github", "workflows", "ci.yml"));

        Assert.Contains("Invoke-DotNetTests", ci);
        Assert.Contains("dtolnay/rust-toolchain@stable", ci);
        Assert.Contains("working-directory: native/gestureclip-core", ci);
        Assert.Contains("cargo test --locked", ci);
    }

    [Fact]
    public void Auto_backup_loop_runs_off_ui_thread_and_is_canceled_on_exit()
    {
        var app = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "App.xaml.cs"));

        Assert.Contains("Task.Run(", app);
        Assert.Contains("RunClipboardAutoBackupLoopAsync(logger, _autoBackupCancellation.Token)", app);
        Assert.Contains("WaitForNextTickAsync(cancellationToken)", app);
        Assert.Contains("RunAutoBackupIfDueAsync(cancellationToken)", app);
        Assert.Contains("_autoBackupCancellation.Cancel();", app);
        Assert.Contains("_autoBackupLoopTask?.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();", app);
        Assert.Contains("catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)", app);
    }

    [Fact]
    public void Release_documents_describe_cover_update_and_local_data()
    {
        var readme = File.ReadAllText(FindRepositoryFile("README.md"));
        var update = File.ReadAllText(FindRepositoryFile("UPDATE.md"));
        var help = File.ReadAllText(FindRepositoryFile("HELP.md"));
        var betaTest = File.ReadAllText(FindRepositoryFile("BETA_TEST.md"));
        var knownIssues = File.ReadAllText(FindRepositoryFile("KNOWN_ISSUES.md"));
        var changelog = File.ReadAllText(FindRepositoryFile("CHANGELOG.md"));
        var releaseDraft = File.ReadAllText(FindRepositoryFile("docs", "github-release-v0.6.51-beta.md"));

        Assert.Contains("v0.6.51 Beta", readme);
        Assert.Contains("GestureClip-v0.6.51-beta-win-x64.zip", readme);
        Assert.Contains("Setup", File.ReadAllText(FindRepositoryFile("scripts", "build-setup.ps1")));
        Assert.Contains("sign-release", File.ReadAllText(FindRepositoryFile("scripts", "sign-release.ps1")));
        Assert.Contains("%LOCALAPPDATA%\\GestureClip", update);
        Assert.Contains("覆盖", update);
        Assert.Contains("导出诊断包", help);
        Assert.Contains("公测检查清单", betaTest);
        Assert.Contains("SmartScreen", knownIssues);
        Assert.Contains("GestureClip v0.6.51 Beta", changelog);
        Assert.Contains("GestureClip-v0.6.51-beta-win-x64.zip", releaseDraft);
        Assert.Contains("SHA256SUMS.txt", releaseDraft);
        Assert.Contains("%LOCALAPPDATA%\\GestureClip", releaseDraft);
        var clipboardOverlayXaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml"));
        var clipboardOverlayCode = RepositorySource.ReadClassSources(FindRepositoryFile("src", "GestureClip.App", "ClipboardOverlayWindow.xaml.cs"));
        Assert.Contains("双击复制", clipboardOverlayXaml);
        Assert.Contains("SegmentedFilter", clipboardOverlayXaml);
        Assert.Contains("CopyItemAndHideAsync", clipboardOverlayCode);
        Assert.Contains("ConfirmDeleteSelectedItems", clipboardOverlayCode);
    }

    [Fact]
    public void Restart_with_update_marks_explicit_exit_and_keeps_app_open_when_restart_launch_fails()
    {
        var lifecycle = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "Services", "AppLifecycleService.cs"));
        var start = lifecycle.IndexOf("public async Task RestartAndUpdateAsync()", StringComparison.Ordinal);
        var end = lifecycle.IndexOf("private bool LaunchRestartScript()", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        var restartWithUpdate = lifecycle[start..end];

        Assert.Contains("IsExplicitExit = true;", restartWithUpdate);
        Assert.Contains("if (!LaunchRestartScript())", restartWithUpdate);
        Assert.Contains("Interlocked.Exchange(ref _exitStarted, 0);", restartWithUpdate);
    }

    private static string FindRepositoryFile(params string[] segments)
    {
        var path = FindRepositoryFileOptional(segments);
        if (path is null)
        {
            throw new FileNotFoundException("Could not locate repository file.", Path.Combine(segments));
        }

        return path;
    }

    private static string? FindRepositoryFileOptional(params string[] segments)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(segments).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
