using GestureClip.Core.SystemInfo;
using GestureClip.Features.Gestures;
using Xunit;

namespace GestureClip.Tests.Gestures;

public sealed class SmartPastePolicyTests
{
    [Theory]
    [InlineData("WeChat.exe")]
    [InlineData("Feishu.exe")]
    [InlineData("DingTalk.exe")]
    [InlineData("Code.exe")]
    [InlineData("chrome.exe")]
    [InlineData("WINWORD.EXE")]
    [InlineData("unknown.exe")]
    [InlineData("")]
    public void Select_defaults_to_normal_paste_without_explicit_rule(string process)
    {
        var strategy = SmartPastePolicy.Select(new ForegroundAppInfo(process, "title"));
        Assert.Equal(SmartPasteStrategy.NormalPaste, strategy);
    }

    [Theory]
    [InlineData("plain", SmartPasteStrategy.PlainTextPaste)]
    [InlineData(" plaintext ", SmartPasteStrategy.PlainTextPaste)]
    [InlineData("PlainTextPaste", SmartPasteStrategy.PlainTextPaste)]
    [InlineData("clean", SmartPasteStrategy.CleanTextPaste)]
    [InlineData(" CleanTextPaste ", SmartPasteStrategy.CleanTextPaste)]
    [InlineData("normal", SmartPasteStrategy.NormalPaste)]
    [InlineData("NormalPaste", SmartPasteStrategy.NormalPaste)]
    [InlineData("unknown-strategy", SmartPasteStrategy.NormalPaste)]
    [InlineData("", SmartPasteStrategy.NormalPaste)]
    [InlineData(null, SmartPasteStrategy.NormalPaste)]
    public void Select_respects_explicit_override_and_falls_back_to_normal(string? strategyOverride, SmartPasteStrategy expected)
    {
        var app = new ForegroundAppInfo("WeChat.exe", "聊天");
        var strategy = SmartPastePolicy.Select(app, strategyOverride);
        Assert.Equal(expected, strategy);
    }

    [Fact]
    public void Select_override_takes_priority_over_process_name()
    {
        var app = new ForegroundAppInfo("chrome.exe", "网页");
        Assert.Equal(SmartPasteStrategy.PlainTextPaste, SmartPastePolicy.Select(app, "plain"));
        Assert.Equal(SmartPasteStrategy.NormalPaste, SmartPastePolicy.Select(app, "normal"));
    }

    [Fact]
    public void TryParseStrategy_returns_false_for_empty_or_invalid_values()
    {
        Assert.False(SmartPastePolicy.TryParseStrategy(null, out _));
        Assert.False(SmartPastePolicy.TryParseStrategy("   ", out _));
        Assert.False(SmartPastePolicy.TryParseStrategy("not-a-strategy", out _));
        Assert.True(SmartPastePolicy.TryParseStrategy("CleanTextPaste", out var strategy));
        Assert.Equal(SmartPasteStrategy.CleanTextPaste, strategy);
    }

    [Fact]
    public void TransformForStrategy_normal_keeps_original_html()
    {
        var result = SmartPastePolicy.TransformForStrategy("<b>x</b>", SmartPasteStrategy.NormalPaste);
        Assert.Equal("<b>x</b>", result);
    }

    [Fact]
    public void TransformForStrategy_plain_strips_html()
    {
        var result = SmartPastePolicy.TransformForStrategy("<b>x</b>", SmartPasteStrategy.PlainTextPaste);
        Assert.Equal("x", result);
    }

    [Fact]
    public void TransformForStrategy_clean_collapses_blank_lines_and_trailing_spaces()
    {
        var result = SmartPastePolicy.TransformForStrategy(
            "  标题  \r\n\r\n\r\n正文  ",
            SmartPasteStrategy.CleanTextPaste);
        Assert.Equal("  标题\r\n\r\n正文", result);
    }

    [Fact]
    public void TransformForStrategy_returns_empty_input_unchanged()
    {
        Assert.Equal("", SmartPastePolicy.TransformForStrategy("", SmartPasteStrategy.CleanTextPaste));
    }
}
