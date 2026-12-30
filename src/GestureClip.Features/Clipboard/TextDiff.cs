using System.Text;

namespace GestureClip.Features.Clipboard;

public enum TextDiffLineKind
{
    Same,
    Added,
    Removed
}

public sealed record TextDiffLine(TextDiffLineKind Kind, string Text, int? OldLineNumber, int? NewLineNumber);

public sealed record TextDiffSummary(int Added, int Removed, int Same);

public sealed record TextDiffResult(IReadOnlyList<TextDiffLine> Lines, TextDiffSummary Summary)
{
    public string BuildReport(string leftLabel, string rightLabel)
    {
        var builder = new StringBuilder();
        builder.AppendLine("文本差异对比");
        builder.AppendLine($"左（{leftLabel}）");
        builder.AppendLine($"右（{rightLabel}）");
        builder.AppendLine($"新增 {Summary.Added} 行，删除 {Summary.Removed} 行，相同 {Summary.Same} 行");
        builder.AppendLine();
        foreach (var line in Lines)
        {
            var marker = line.Kind switch
            {
                TextDiffLineKind.Added => "+ ",
                TextDiffLineKind.Removed => "- ",
                _ => "  "
            };
            builder.Append(marker).AppendLine(line.Text);
        }

        return builder.ToString().TrimEnd();
    }
}

/// <summary>
/// Local line-by-line text diff. No network or persistence; inputs are only compared in memory.
/// </summary>
public static class TextDiffComparer
{
    public const int MaxLinesPerSide = 2000;
    public const int MaxCharactersPerSide = 200_000;

    public static bool TryCompare(
        string? leftText,
        string? rightText,
        out TextDiffResult? result,
        out string? error)
    {
        var left = SplitLines(Normalize(leftText));
        var right = SplitLines(Normalize(rightText));
        if (left.Length > MaxLinesPerSide || right.Length > MaxLinesPerSide ||
            Normalize(leftText).Length > MaxCharactersPerSide || Normalize(rightText).Length > MaxCharactersPerSide)
        {
            result = null;
            error = $"文本过长：每侧最多对比 {MaxLinesPerSide} 行、{MaxCharactersPerSide} 个字符。";
            return false;
        }

        var lcs = new int[left.Length + 1, right.Length + 1];
        for (var i = left.Length - 1; i >= 0; i--)
        {
            for (var j = right.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = string.Equals(left[i], right[j], StringComparison.Ordinal)
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var lines = new List<TextDiffLine>(left.Length + right.Length);
        int added = 0, removed = 0, same = 0;
        int oldIndex = 0, newIndex = 0;
        while (oldIndex < left.Length && newIndex < right.Length)
        {
            if (string.Equals(left[oldIndex], right[newIndex], StringComparison.Ordinal))
            {
                lines.Add(new TextDiffLine(TextDiffLineKind.Same, left[oldIndex], oldIndex + 1, newIndex + 1));
                same++;
                oldIndex++;
                newIndex++;
            }
            else if (lcs[oldIndex + 1, newIndex] >= lcs[oldIndex, newIndex + 1])
            {
                lines.Add(new TextDiffLine(TextDiffLineKind.Removed, left[oldIndex], oldIndex + 1, null));
                removed++;
                oldIndex++;
            }
            else
            {
                lines.Add(new TextDiffLine(TextDiffLineKind.Added, right[newIndex], null, newIndex + 1));
                added++;
                newIndex++;
            }
        }

        while (oldIndex < left.Length)
        {
            lines.Add(new TextDiffLine(TextDiffLineKind.Removed, left[oldIndex], oldIndex + 1, null));
            removed++;
            oldIndex++;
        }

        while (newIndex < right.Length)
        {
            lines.Add(new TextDiffLine(TextDiffLineKind.Added, right[newIndex], null, newIndex + 1));
            added++;
            newIndex++;
        }

        result = new TextDiffResult(lines, new TextDiffSummary(added, removed, same));
        error = null;
        return true;
    }

    private static string Normalize(string? text) =>
        (text ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string[] SplitLines(string normalized)
    {
        if (normalized.Length == 0)
        {
            return [];
        }

        if (normalized.EndsWith('\n'))
        {
            normalized = normalized[..^1];
        }

        return normalized.Split('\n');
    }
}
