using Xunit;

namespace GestureClip.Tests.Privacy;

public sealed class PrivacySettingsContractTests
{
    [Fact]
    public void Sensitive_protection_settings_have_ui_search_and_docs()
    {
        var xaml = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml"));
        var search = File.ReadAllText(FindRepositoryFile("src", "GestureClip.App", "SettingsWindow.Search.cs"));
        var help = File.ReadAllText(FindRepositoryFile("HELP.md"));
        var privacy = File.ReadAllText(FindRepositoryFile("PRIVACY.md"));

        Assert.Contains("x:Name=\"SectionSensitiveProtection\"", xaml);
        Assert.Contains("IsChecked=\"{Binding PrivacySuppressSensitive, Mode=TwoWay}\"", xaml);
        Assert.Contains("IsChecked=\"{Binding PrivacySuppressPasswordFields, Mode=TwoWay}\"", xaml);
        Assert.Contains("识别敏感内容并跳过捕获", xaml);
        Assert.Contains("密码输入窗口暂停捕获", xaml);

        Assert.Contains("new(\"敏感内容保护\", \"隐私 / 敏感内容保护\"", search);
        Assert.Contains("new(\"密码输入窗口暂停捕获\", \"隐私 / 敏感内容保护\"", search);
        Assert.Contains("\"SectionSensitiveProtection\"", search);

        Assert.Contains("隐私 → 敏感内容保护", help);
        Assert.Contains("Privacy.SuppressSensitive", help);
        Assert.Contains("Privacy.SuppressPasswordFields", help);
        Assert.Contains("敏感内容保护", privacy);
        Assert.Contains("Privacy.SuppressSensitive", privacy);
        Assert.Contains("Privacy.SuppressPasswordFields", privacy);
        Assert.Contains("不上传", privacy);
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
