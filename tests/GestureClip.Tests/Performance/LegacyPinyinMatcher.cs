using System.Globalization;
using System.Text;

namespace GestureClip.Tests.Performance;

internal static class LegacyPinyinMatcher
{
    private const int MaxScanChars = 2048;
    private static readonly CompareInfo ChineseCompare = new CultureInfo("zh-CN").CompareInfo;
    private static readonly (string Boundary, char Initial)[] Boundaries =
    [
        ("啊", 'a'), ("芭", 'b'), ("擦", 'c'), ("搭", 'd'), ("蛾", 'e'), ("发", 'f'),
        ("噶", 'g'), ("哈", 'h'), ("击", 'j'), ("喀", 'k'), ("垃", 'l'), ("妈", 'm'),
        ("拿", 'n'), ("哦", 'o'), ("啪", 'p'), ("期", 'q'), ("然", 'r'), ("撒", 's'),
        ("塌", 't'), ("挖", 'w'), ("昔", 'x'), ("压", 'y'), ("匝", 'z')
    ];

    internal static bool Matches(string? text, string? initials)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(initials)) return false;
        var target = initials.Trim().ToLowerInvariant();
        if (target.Length == 0) return false;
        return BuildInitialSequence(text).Contains(target, StringComparison.Ordinal);
    }

    private static string BuildInitialSequence(string text)
    {
        var builder = new StringBuilder(Math.Min(text.Length, MaxScanChars));
        var scanned = 0;
        foreach (var character in text)
        {
            if (++scanned > MaxScanChars) break;
            if (char.IsAsciiLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                continue;
            }
            if (ResolveInitial(character) is { } initial) builder.Append(initial);
        }
        return builder.ToString();
    }

    private static char? ResolveInitial(char character)
    {
        if (character is < '一' or > '鿿') return null;
        var text = character.ToString();
        var result = '\0';
        foreach (var (boundary, initial) in Boundaries)
        {
            if (ChineseCompare.Compare(text, boundary) >= 0) result = initial;
            else break;
        }
        return result == '\0' ? null : result;
    }
}
