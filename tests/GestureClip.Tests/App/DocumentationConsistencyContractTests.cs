using System.Text.RegularExpressions;
using Xunit;

namespace GestureClip.Tests.App;

public sealed class DocumentationConsistencyContractTests
{
    private static readonly Regex MarkdownLinkPattern = new(
        @"!?\[[^\]]*\]\(([^)\s]+)",
        RegexOptions.Compiled);

    [Fact]
    public void Local_markdown_links_resolve_to_existing_files()
    {
        var root = FindRepositoryRoot();
        var broken = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories))
        {
            if (IsIgnored(root, file))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            foreach (Match match in MarkdownLinkPattern.Matches(text))
            {
                var target = match.Groups[1].Value.Trim('<', '>');
                if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                    || target.StartsWith('#'))
                {
                    continue;
                }

                var pathPart = target.Split('#', 2)[0];
                if (pathPart.Length == 0 || Regex.IsMatch(pathPart, "^[a-zA-Z][a-zA-Z0-9+.-]*:"))
                {
                    continue;
                }

                var decoded = Uri.UnescapeDataString(pathPart).Replace('/', Path.DirectorySeparatorChar);
                var resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, decoded));
                if (!File.Exists(resolved) && !Directory.Exists(resolved))
                {
                    broken.Add($"{Path.GetRelativePath(root, file)} -> {target}");
                }
            }
        }

        Assert.Empty(broken);
    }

    [Fact]
    public void Docs_describe_current_release_behavior_without_stale_placeholders()
    {
        var root = FindRepositoryRoot();
        var officeWorkflow = File.ReadAllText(Path.Combine(root, "docs", "OFFICE_WORKFLOW.md"));
        var roadmap = File.ReadAllText(Path.Combine(root, "ROADMAP.md"));
        var betaTest = File.ReadAllText(Path.Combine(root, "BETA_TEST.md"));
        var regression = File.ReadAllText(Path.Combine(root, "docs", "regression-checklist.md"));
        var privacy = File.ReadAllText(Path.Combine(root, "PRIVACY.md"));

        Assert.Contains("### 纯文本快捷键的目标与失败行为", officeWorkflow);
        Assert.DoesNotContain("未发布", officeWorkflow);

        Assert.Contains("更完整的异常恢复和数据库备份提示。——已落地基础版", roadmap);
        Assert.Contains("疑似 Token / 密码不保存提醒。——已落地基础版", roadmap);

        Assert.Contains("v0.6.53 Beta 公测检查清单", betaTest);
        Assert.DoesNotContain("v0.6.24", betaTest);
        Assert.Contains("GestureClip-Setup-v0.6.53-beta-win-x64.exe", betaTest);
        Assert.Contains("## 7. 截图测试", betaTest);
        Assert.Contains("Ctrl + Shift + PrintScreen", betaTest);
        Assert.Contains("## 8. 数据库异常与诊断包", betaTest);
        Assert.Contains("diagnostics.txt", betaTest);
        Assert.Contains("logs/manifest.txt", betaTest);

        Assert.Contains("## Screenshots", regression);
        Assert.Contains("## Database Recovery", regression);
        Assert.Contains("only diagnostics.txt and logs/manifest.txt", regression);

        Assert.Contains("默认可能未签名", privacy);
    }

    private static bool IsIgnored(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative
            .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => segment is ".git" or "bin" or "obj" or "artifacts" or "uploads" or "node_modules" or ".codex-tasks");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "README.md"))
                && Directory.Exists(Path.Combine(directory.FullName, "docs")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
