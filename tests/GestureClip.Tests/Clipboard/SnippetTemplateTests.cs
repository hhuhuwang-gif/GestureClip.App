using GestureClip.Features.Clipboard;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed class SnippetTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 26, 14, 30, 0, TimeSpan.FromHours(8));

    [Fact]
    public void Expand_replaces_known_variables()
    {
        var text = "日期 {date} 时间 {time} 全 {datetime} 年{year}月{month}日{day} {weekday}";

        var expanded = SnippetTemplate.Expand(text, Now);

        Assert.Equal("日期 2026-07-26 时间 14:30 全 2026-07-26 14:30 年2026月07日26 周日", expanded);
    }

    [Fact]
    public void Expand_is_case_insensitive_and_keeps_unknown_braces()
    {
        var expanded = SnippetTemplate.Expand("{DATE} {json} {0}", Now);

        Assert.Equal("2026-07-26 {json} {0}", expanded);
    }

    [Fact]
    public void Expand_supports_timestamp_iso_uuid_and_random_variables()
    {
        var expanded = SnippetTemplate.Expand("{timestamp}|{iso}|{uuid}|{random}|{random:4}", Now);
        var parts = expanded.Split('|');

        Assert.Equal(Now.ToUnixTimeSeconds().ToString(), parts[0]);
        Assert.Equal("2026-07-26T14:30:00+08:00", parts[1]);
        Assert.True(Guid.TryParse(parts[2], out var id));
        Assert.NotEqual(Guid.Empty, id);
        Assert.Matches(@"^\d{6}$", parts[3]);
        Assert.Matches(@"^\d{4}$", parts[4]);
    }

    [Theory]
    [InlineData("{random:99}", 12)]
    [InlineData("{random:0}", 1)]
    public void Expand_clamps_random_length_between_1_and_12_digits(string template, int expectedDigits)
    {
        var expanded = SnippetTemplate.Expand(template, Now);

        Assert.Matches($"^\\d{{{expectedDigits}}}$", expanded);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("plain text", false)]
    [InlineData("code { block }", false)]
    [InlineData("今天是 {date}", true)]
    [InlineData("{WEEKDAY} 例会", true)]
    [InlineData("id={uuid} code={random:4}", true)]
    [InlineData("ts={timestamp} iso={iso}", true)]
    [InlineData("{random:abc}", false)]
    public void ContainsVariables_detects_only_known_variables(string? text, bool expected)
    {
        Assert.Equal(expected, SnippetTemplate.ContainsVariables(text));
    }
}
