using Xunit;

namespace GestureClip.Tests.Diagnostics;

public sealed class DiagnosticsPrivacyContractTests
{
    [Fact]
    public void Docs_describe_exported_diagnostics_package_contents_accurately()
    {
        var readme = File.ReadAllText(FindRepositoryFile("README.md"));
        var help = File.ReadAllText(FindRepositoryFile("HELP.md"));
        var knownIssues = File.ReadAllText(FindRepositoryFile("KNOWN_ISSUES.md"));
        var privacy = File.ReadAllText(FindRepositoryFile("PRIVACY.md"));

        Assert.Contains("状态报告与日志清单", readme);
        Assert.DoesNotContain("诊断包不含数据库与图片原图；日志不含剪贴板正文", readme);
        Assert.Contains("diagnostics.txt", help);
        Assert.Contains("logs/manifest.txt", help);
        Assert.Contains("不包含剪贴板数据库、图片原始内容或原始日志文件", help);
        Assert.Contains("diagnostics.txt", knownIssues);
        Assert.Contains("logs/manifest.txt", knownIssues);
        Assert.DoesNotContain("诊断包会包含最近日志文件", knownIssues);
        Assert.Contains("diagnostics.txt", privacy);
        Assert.Contains("logs/manifest.txt", privacy);
        Assert.Contains("不包含剪贴板数据库、图片原始内容或原始日志文件", privacy);
        Assert.DoesNotContain("- 最近日志。", privacy);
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
