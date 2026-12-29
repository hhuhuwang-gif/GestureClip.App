using Xunit;

namespace GestureClip.Tests.Database;

public sealed class DatabaseRecoveryContractTests
{
    [Fact]
    public void Startup_and_maintenance_use_actionable_database_error_guidance()
    {
        var app = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "App.xaml.cs"));
        var describer = File.ReadAllText(FindRepositoryFile(
            "src",
            "GestureClip.Infrastructure",
            "Database",
            "DatabaseErrorDescriber.cs"));
        var maintenance = File.ReadAllText(FindRepositoryFile(
            "src",
            "GestureClip.App",
            "ViewModels",
            "SettingsViewModel.Maintenance.cs"));
        var help = File.ReadAllText(FindRepositoryFile("HELP.md"));
        var knownIssues = File.ReadAllText(FindRepositoryFile("KNOWN_ISSUES.md"));

        Assert.Contains("DatabaseErrorDescriber.Describe(databaseEx, paths.DatabasePath, \"启动时数据库初始化/迁移\")", app);
        Assert.Contains("paths.LogDirectory", app);
        Assert.Contains("不会自动删除", describer);
        Assert.Contains("未被修改", describer);
        Assert.Contains("已回滚", describer);

        Assert.Contains("DatabaseErrorDescriber.Describe(ex, DatabasePath, \"读取数据库状态\")", maintenance);
        Assert.Contains("DatabaseErrorDescriber.Describe(ex, DatabasePath, \"WAL 检查点\")", maintenance);
        Assert.Contains("DatabaseErrorDescriber.Describe(ex, DatabasePath, \"数据库整理（VACUUM）\")", maintenance);

        Assert.Contains("不会自动删除或覆盖现有数据库", help);
        Assert.Contains("失败的迁移已回滚", help);
        Assert.Contains("数据库损坏、只读/权限不足或迁移失败", knownIssues);
        Assert.Contains("不会自动删除或覆盖现有数据库", knownIssues);
        Assert.Contains("数据库损坏时请先备份并移走", knownIssues);
    }

    private static string FindRepositoryFile(params string[] segments)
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

        throw new FileNotFoundException("Could not locate repository file.", Path.Combine(segments));
    }
}
