using Xunit;

namespace GestureClip.Tests.App;

public sealed class SettingsAccessibilityContractTests
{
    [Fact]
    public void Title_bar_and_hotkey_controls_have_unique_accessible_names()
    {
        var xaml = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml");

        Assert.Contains("AutomationProperties.Name=\"关闭到托盘\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"放大窗口\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"缩小窗口\"", xaml);

        foreach (var label in new[] { "打开历史", "快捷动作", "纯文本粘贴", "区域截图" })
        {
            Assert.Contains($"AutomationProperties.Name=\"{label}快捷键\"", xaml);
            Assert.Contains($"AutomationProperties.Name=\"录制{label}快捷键\"", xaml);
        }
    }

    [Fact]
    public void Gesture_direction_and_template_buttons_have_readable_names()
    {
        var xaml = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml");

        Assert.Contains("AutomationProperties.Name=\"添加向上方向\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"添加向下方向\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"添加向左方向\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"添加向右方向\"", xaml);
    }

    [Fact]
    public void Privacy_lists_have_empty_states_and_contextual_action_names()
    {
        var xaml = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml");

        Assert.Contains("还没有智能粘贴规则；默认保留原格式，只有添加规则后才按策略转换。", xaml);
        Assert.Contains("还没有前台工作区规则；打开剪贴板浮层时保持默认视图。", xaml);
        Assert.Contains("还没有屏蔽规则；密码管理器与远程桌面默认已预置。", xaml);
        Assert.Contains("Binding=\"{Binding AppSmartPasteRules.Count}\" Value=\"0\"", xaml);
        Assert.Contains("Binding=\"{Binding AppWorkspaceRules.Count}\" Value=\"0\"", xaml);
        Assert.Contains("Binding=\"{Binding AppBlacklistItems.Count}\" Value=\"0\"", xaml);

        Assert.Contains("AutomationProperties.Name=\"智能粘贴规则进程名\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"智能粘贴策略\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"添加智能粘贴规则\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"用前台窗口添加智能粘贴规则\"", xaml);
        Assert.Contains("StringFormat='智能粘贴策略：{0}'", xaml);
        Assert.Contains("StringFormat='删除智能粘贴规则：{0}'", xaml);

        Assert.Contains("AutomationProperties.Name=\"工作区规则进程名\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"工作区筛选类型\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"工作区搜索关键词\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"添加工作区规则\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"用前台窗口添加工作区规则\"", xaml);
        Assert.Contains("StringFormat='工作区筛选类型：{0}'", xaml);
        Assert.Contains("StringFormat='工作区搜索关键词：{0}'", xaml);
        Assert.Contains("StringFormat='删除工作区规则：{0}'", xaml);

        Assert.Contains("AutomationProperties.Name=\"要添加的进程名\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"添加屏蔽进程\"", xaml);
        Assert.Contains("StringFormat='不记剪贴板：{0}'", xaml);
        Assert.Contains("StringFormat='禁用手势：{0}'", xaml);
        Assert.Contains("StringFormat='删除屏蔽规则：{0}'", xaml);
    }

    [Fact]
    public void Remaining_pages_and_macro_controls_expose_accessible_names()
    {
        var xaml = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml");
        var macro = ReadRepositoryFile("src", "GestureClip.App", "Controls", "MacroRecorderControl.xaml");

        Assert.Contains("AutomationProperties.Name=\"启用剪贴板记录\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"按前台应用自动切换工作区\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"敏感记录自动清除保留时长\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"识别敏感内容并跳过捕获\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"密码输入窗口暂停捕获\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"开机自动启动 GestureClip\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"诊断信息内容\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"启动后在后台预下载更新\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"退出时自动安装已准备的更新\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"更新日志内容\"", xaml);

        Assert.Contains("AutomationProperties.Name=\"回放速度\"", macro);
        Assert.Contains("AutomationProperties.Name=\"循环次数\"", macro);
        Assert.Contains("AutomationProperties.Name=\"本次录制名称\"", macro);
        Assert.Contains("AutomationProperties.Name=\"选择已保存的操作宏\"", macro);
        Assert.Contains("AutomationProperties.Name=\"操作宏步骤列表\"", macro);
        Assert.Contains("AutomationProperties.Name=\"步骤延迟毫秒\"", macro);
    }

    [Fact]
    public void Screenshot_settings_are_discoverable_from_home_search_and_whats_new()
    {
        var xaml = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.xaml");
        var search = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.Search.cs");
        var navigation = ReadRepositoryFile("src", "GestureClip.App", "SettingsWindow.Navigation.cs");

        Assert.Contains("本次更新 · v0.6.55 新功能", xaml);
        Assert.Contains("长截图完成反馈", xaml);
        Assert.Contains("高缩放", xaml);
        Assert.Contains("CSV 转 Markdown 表格", xaml);
        Assert.Contains("时间戳转日期时间", xaml);
        Assert.Contains("一键整理并复制", xaml);
        Assert.Contains("拼音搜索", xaml);
        Assert.Contains("设置 → 剪贴板 → 截图", xaml);
        Assert.Contains("Tag=\"screenshot\"", xaml);
        Assert.Contains("ScreenshotFeatureCard", xaml);
        Assert.Contains("NavigateToPage(\"clipboard\", \"SectionScreenshots\")", navigation);

        Assert.Contains("SectionClipboardHotkeys", xaml);
        Assert.Contains("\"clipboard\", \"SectionScreenshots\"", search);
        Assert.Contains("new(\"区域截图\"", search);
        Assert.Contains("new(\"窗口截图\"", search);
        Assert.Contains("new(\"滚动长截图\"", search);
        Assert.Contains("new(\"截图快捷键\"", search);
    }

    private static string ReadRepositoryFile(params string[] segments)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(segments).ToArray());
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not locate repository file.", Path.Combine(segments));
    }
}
