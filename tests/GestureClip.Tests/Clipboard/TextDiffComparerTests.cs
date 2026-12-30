using GestureClip.Features.Clipboard;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed class TextDiffComparerTests
{
    [Fact]
    public void TryCompare_reports_same_added_and_removed_lines_with_numbers()
    {
        var ok = TextDiffComparer.TryCompare("第一行\n旧内容\n第三行", "第一行\n新内容\n第三行\n补充", out var result, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.NotNull(result);
        Assert.Equal(2, result!.Summary.Added);
        Assert.Equal(1, result.Summary.Removed);
        Assert.Equal(2, result.Summary.Same);
        var removed = Assert.Single(result.Lines, line => line.Kind == TextDiffLineKind.Removed);
        Assert.Equal("旧内容", removed.Text);
        Assert.Equal(2, removed.OldLineNumber);
        Assert.Null(removed.NewLineNumber);
        var added = Assert.Single(result.Lines, line => line.Kind == TextDiffLineKind.Added && line.Text == "新内容");
        Assert.Equal(2, added.NewLineNumber);
        Assert.Null(added.OldLineNumber);
        Assert.Contains(result.Lines, line => line.Kind == TextDiffLineKind.Added && line.Text == "补充" && line.NewLineNumber == 4);
    }

    [Fact]
    public void TryCompare_treats_line_ending_differences_as_same_and_handles_empty_text()
    {
        Assert.True(TextDiffComparer.TryCompare("A\r\nB\r\n", "A\nB", out var result, out _));
        Assert.All(result!.Lines, line => Assert.Equal(TextDiffLineKind.Same, line.Kind));
        Assert.Equal(2, result.Summary.Same);

        Assert.True(TextDiffComparer.TryCompare(null, "", out var empty, out _));
        Assert.Empty(empty!.Lines);
        Assert.Equal(0, empty.Summary.Same + empty.Summary.Added + empty.Summary.Removed);
    }

    [Fact]
    public void TryCompare_rejects_oversized_input_with_clear_message()
    {
        var tooManyLines = string.Join('\n', Enumerable.Repeat("line", TextDiffComparer.MaxLinesPerSide + 1));

        var ok = TextDiffComparer.TryCompare(tooManyLines, "x", out var result, out var error);

        Assert.False(ok);
        Assert.Null(result);
        Assert.Contains("文本过长", error);
        Assert.Contains(TextDiffComparer.MaxLinesPerSide.ToString(), error);
    }

    [Fact]
    public void BuildReport_contains_summary_and_diff_markers()
    {
        Assert.True(TextDiffComparer.TryCompare("A\nB", "A\nC", out var result, out _));

        var report = result!.BuildReport("记录 1", "记录 2");

        Assert.Contains("文本差异对比", report);
        Assert.Contains("左（记录 1）", report);
        Assert.Contains("右（记录 2）", report);
        Assert.Contains("新增 1 行，删除 1 行，相同 1 行", report);
        Assert.Contains("- B", report);
        Assert.Contains("+ C", report);
        Assert.Contains("  A", report);
    }
}
