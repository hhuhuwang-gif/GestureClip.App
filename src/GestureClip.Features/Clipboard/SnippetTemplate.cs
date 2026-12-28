using System.Text.RegularExpressions;

namespace GestureClip.Features.Clipboard;

/// <summary>
/// Expands {date}/{time} style variables inside user snippets (favorite items) at paste time.
/// Unknown variables are left untouched so normal braces in code snippets survive.
/// </summary>
public static partial class SnippetTemplate
{
    [GeneratedRegex(@"\{(date|time|datetime|year|month|day|weekday|timestamp|iso|uuid|random(?::(\d+))?)\}", RegexOptions.IgnoreCase)]
    private static partial Regex VariablePattern();

    private static readonly string[] WeekdayNames = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"];

    public static bool ContainsVariables(string? text)
    {
        return !string.IsNullOrEmpty(text) && VariablePattern().IsMatch(text);
    }

    public static string Expand(string text, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        // The caller supplies the intended wall-clock offset (DateTimeOffset.Now in production).
        // Converting again makes templates timezone-dependent in CI and remote sessions.
        var local = now;
        return VariablePattern().Replace(text, match => match.Groups[1].Value.ToLowerInvariant() switch
        {
            "date" => local.ToString("yyyy-MM-dd"),
            "time" => local.ToString("HH:mm"),
            "datetime" => local.ToString("yyyy-MM-dd HH:mm"),
            "year" => local.Year.ToString(),
            "month" => local.Month.ToString("00"),
            "day" => local.Day.ToString("00"),
            "weekday" => WeekdayNames[(int)local.DayOfWeek],
            "timestamp" => local.ToUnixTimeSeconds().ToString(),
            "iso" => local.ToString("yyyy-MM-ddTHH:mm:sszzz"),
            "uuid" => Guid.NewGuid().ToString(),
            "random" => Random.Shared.Next(0, 1000000).ToString("D6"),
            _ when match.Value.StartsWith("{random:", StringComparison.OrdinalIgnoreCase) =>
                ExpandRandom(match.Groups[2].Value),
            _ => match.Value
        });
    }

    private static string ExpandRandom(string digitsText)
    {
        if (!int.TryParse(digitsText, out var digits))
        {
            return "{" + "random:" + digitsText + "}";
        }

        digits = Math.Clamp(digits, 1, 12);
        var builder = new System.Text.StringBuilder(digits);
        for (var index = 0; index < digits; index++)
        {
            builder.Append((char)('0' + Random.Shared.Next(0, 10)));
        }

        return builder.ToString();
    }
}
