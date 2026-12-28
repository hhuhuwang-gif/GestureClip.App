using GestureClip.Features.Privacy;
using GestureClip.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Privacy;

public sealed class AppWorkspaceRuleServiceTests
{
    [Fact]
    public async Task Set_and_try_get_roundtrip_normalizes_process_and_filter()
    {
        var settings = new FakeSettingsService();
        var sut = new AppWorkspaceRuleService(settings, NullLogger<AppWorkspaceRuleService>.Instance);

        await sut.SetAsync("code", "text", "  TODO  ");

        var rule = sut.TryGetRule("CODE.EXE");
        Assert.NotNull(rule);
        Assert.Equal("code.exe", rule!.ProcessName);
        Assert.Equal("Text", rule.Filter);
        Assert.Equal("TODO", rule.Keyword);

        var all = await sut.GetAllAsync();
        Assert.Single(all);
    }

    [Fact]
    public async Task Delete_removes_rule_and_unknown_process_returns_null()
    {
        var settings = new FakeSettingsService();
        var sut = new AppWorkspaceRuleService(settings, NullLogger<AppWorkspaceRuleService>.Instance);

        await sut.SetAsync("chrome.exe", "links", null);
        Assert.NotNull(sut.TryGetRule("chrome.exe"));

        await sut.DeleteAsync("chrome.exe");

        Assert.Null(sut.TryGetRule("chrome.exe"));
        Assert.Empty(await sut.GetAllAsync());
    }

    [Fact]
    public void TryGetRule_returns_null_for_empty_or_unknown_process()
    {
        var settings = new FakeSettingsService();
        var sut = new AppWorkspaceRuleService(settings, NullLogger<AppWorkspaceRuleService>.Instance);

        Assert.Null(sut.TryGetRule(null));
        Assert.Null(sut.TryGetRule(""));
        Assert.Null(sut.TryGetRule("notepad.exe"));
    }
}
