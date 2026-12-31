using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GestureClip.Features.Assistant;

public static partial class LocalTextTransforms
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Trim(string input) => input.Trim();

    public static string NormalizeWhitespace(string input)
    {
        var normalized = MultiWhitespaceRegex().Replace(input.Replace("\r\n", "\n").Replace('\r', '\n'), " ");
        return normalized.Trim();
    }

    public static string ToUpper(string input) => input.ToUpperInvariant();

    public static string ToLower(string input) => input.ToLowerInvariant();

    public static string ToTitleCase(string input)
    {
        var lower = input.ToLower(CultureInfo.CurrentCulture);
        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(lower);
    }

    public static bool TryFormatJson(string input, out string output, out string? errorClass)
    {
        try
        {
            using var document = JsonDocument.Parse(input);
            output = JsonSerializer.Serialize(document.RootElement, PrettyJsonOptions);
            errorClass = null;
            return true;
        }
        catch (JsonException)
        {
            output = input;
            errorClass = "invalid_json";
            return false;
        }
    }

    public static bool TryMinifyJson(string input, out string output, out string? errorClass)
    {
        try
        {
            using var document = JsonDocument.Parse(input);
            output = JsonSerializer.Serialize(document.RootElement, CompactJsonOptions);
            errorClass = null;
            return true;
        }
        catch (JsonException)
        {
            output = input;
            errorClass = "invalid_json";
            return false;
        }
    }

    public static string Base64Encode(string input) => Convert.ToBase64String(Encoding.UTF8.GetBytes(input));

    public static bool TryDecodeBase64(string input, out string output, out string? errorClass)
    {
        var compact = MultiWhitespaceRegex().Replace(input, "");
        try
        {
            output = Encoding.UTF8.GetString(Convert.FromBase64String(compact));
            errorClass = null;
            return true;
        }
        catch (FormatException)
        {
            output = input;
            errorClass = "invalid_base64";
            return false;
        }
    }

    public static string UrlEncode(string input) => Uri.EscapeDataString(input);

    public static string UrlDecode(string input)
    {
        try
        {
            return Uri.UnescapeDataString(input.Replace("+", "%20"));
        }
        catch (UriFormatException)
        {
            return input;
        }
    }

    public static string Quote(string input)
    {
        var escaped = input.Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    public static string Unquote(string input)
    {
        var trimmed = input.Trim();
        if (trimmed.Length >= 2)
        {
            var first = trimmed[0];
            var last = trimmed[^1];
            if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
            {
                var inner = trimmed[1..^1];
                if (first == '"')
                {
                    return inner.Replace("\\\"", "\"", StringComparison.Ordinal);
                }

                return inner.Replace("\\'", "'", StringComparison.Ordinal);
            }
        }

        return input;
    }

    public static string CollapseBlankLines(string input)
    {
        var normalized = input.Replace("\r\n", "\n").Replace('\r', '\n');
        return MultiBlankLinesRegex().Replace(normalized, "\n\n").Trim();
    }

    /// <summary>Strip common Markdown syntax into readable plain text; fenced code content is kept as-is.</summary>
    public static string MarkdownToPlainText(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        var inFence = false;
        foreach (var raw in SplitLines(input))
        {
            var trimmed = raw.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                builder.Append(raw).Append('\n');
                continue;
            }

            if (MarkdownRuleRegex().IsMatch(trimmed))
            {
                continue;
            }

            var line = MarkdownHeadingRegex().Replace(raw, "");
            line = MarkdownHeadingClosingRegex().Replace(line, "");
            line = MarkdownQuoteRegex().Replace(line, "");
            line = MarkdownImageRegex().Replace(line, "$1");
            line = MarkdownLinkRegex().Replace(line, "$1");
            line = MarkdownInlineCodeRegex().Replace(line, "$1");
            line = MarkdownStrongRegex().Replace(line, "$2");
            line = MarkdownEmphasisRegex().Replace(line, "$1");
            line = MarkdownStrikeRegex().Replace(line, "$1");
            line = MarkdownBulletRegex().Replace(line, "• ");
            builder.Append(line).Append('\n');
        }

        return CollapseBlankLines(builder.ToString());
    }

    /// <summary>Strip simple HTML tags / entities into readable plain text.</summary>
    public static string HtmlToPlainText(string input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.IndexOf('<') < 0)
        {
            return CollapseBlankLines(input);
        }

        var text = input;
        text = ScriptStyleRegex().Replace(text, " ");
        text = BlockBreakRegex().Replace(text, "\n");
        text = TagRegex().Replace(text, " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        text = MultiWhitespaceRegex().Replace(text, " ");
        text = MultiBlankLinesRegex().Replace(text, "\n\n");
        return text.Trim();
    }

    /// <summary>Lightweight conversion: HTML → Markdown-ish plain structure, or clean plain text.</summary>
    public static string ToMarkdownLite(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        if (input.IndexOf('<') < 0)
        {
            return CollapseBlankLines(input.Trim());
        }

        var text = ScriptStyleRegex().Replace(input, " ");
        text = HeadingRegex().Replace(text, m =>
        {
            var level = int.TryParse(m.Groups[1].Value, out var n) ? n : 1;
            var body = TagRegex().Replace(m.Groups[2].Value, "").Trim();
            body = System.Net.WebUtility.HtmlDecode(body);
            return "\n" + new string('#', Math.Clamp(level, 1, 6)) + " " + body + "\n";
        });
        text = LinkRegex().Replace(text, m =>
        {
            var href = m.Groups[1].Value.Trim();
            var label = TagRegex().Replace(m.Groups[2].Value, "").Trim();
            label = System.Net.WebUtility.HtmlDecode(label);
            return string.IsNullOrWhiteSpace(label) ? href : $"[{label}]({href})";
        });
        text = BoldRegex().Replace(text, m => $"**{System.Net.WebUtility.HtmlDecode(TagRegex().Replace(m.Groups[2].Value, "").Trim())}**");
        text = ItalicRegex().Replace(text, m => $"*{System.Net.WebUtility.HtmlDecode(TagRegex().Replace(m.Groups[2].Value, "").Trim())}*");
        text = ListItemRegex().Replace(text, m =>
            "\n- " + System.Net.WebUtility.HtmlDecode(TagRegex().Replace(m.Groups[1].Value, "").Trim()));
        text = BlockBreakRegex().Replace(text, "\n");
        text = TagRegex().Replace(text, " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        text = MultiWhitespaceOnLineRegex().Replace(text, " ");
        text = MultiBlankLinesRegex().Replace(text, "\n\n");
        return text.Trim();
    }

    /// <summary>Remove common tracking query parameters from http(s) URLs in text.</summary>
    public static string CleanTrackingUrls(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        return UrlInTextRegex().Replace(input, match => CleanSingleUrl(match.Value));
    }

    public static string ToPlainText(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        // Already plain: keep content intact (code/newlines/indent).
        if (input.IndexOf('<') < 0)
        {
            return input;
        }

        return CollapseBlankLines(HtmlToPlainText(input));
    }

    private static string CleanSingleUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return url;
        }

        var builder = new UriBuilder(uri);
        if (string.IsNullOrEmpty(builder.Query))
        {
            return url;
        }

        var query = builder.Query.TrimStart('?');
        if (string.IsNullOrEmpty(query))
        {
            return url;
        }

        var kept = new List<string>();
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var key = eq >= 0 ? part[..eq] : part;
            if (IsTrackingQueryKey(key))
            {
                continue;
            }

            kept.Add(part);
        }

        builder.Query = kept.Count == 0 ? "" : string.Join("&", kept);
        // UriBuilder may add trailing slash differences; prefer original host/path.
        var cleaned = builder.Uri.GetComponents(
            UriComponents.SchemeAndServer | UriComponents.Path | UriComponents.Query,
            UriFormat.UriEscaped);
        if (cleaned.EndsWith('?'))
        {
            cleaned = cleaned[..^1];
        }

        return cleaned;
    }

    private static bool IsTrackingQueryKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var k = key.Trim();
        if (k.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("spm", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("scm", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("clk", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("gclid", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("fbclid", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("mc_", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("pk_", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("mtm_", StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("vero_", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return k.Equals("spm", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("spm_id_from", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("from_spmid", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("share_source", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("share_medium", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("share_plat", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("share_session_id", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("share_tag", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("share_from", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("tt_from", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("vd_source", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("ref_src", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("ref_url", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("si", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("feature", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("yclid", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("msclkid", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("igshid", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("_hsenc", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("_hsmi", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("mc_cid", StringComparison.OrdinalIgnoreCase) ||
               k.Equals("mc_eid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Remove blank/whitespace-only lines, keeping the remaining lines in order.</summary>
    public static string RemoveBlankLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var kept = SplitLines(input).Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        return string.Join("\n", kept);
    }

    /// <summary>Remove duplicate lines, keeping the first occurrence in original order.</summary>
    public static string DedupeLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<string>();
        foreach (var line in SplitLines(input))
        {
            if (seen.Add(line))
            {
                kept.Add(line);
            }
        }

        return string.Join("\n", kept);
    }

    /// <summary>Sort lines ascending (case-insensitive, stable for equal keys).</summary>
    public static string SortLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var lines = SplitLines(input);
        return string.Join("\n", lines.OrderBy(line => line, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Remove duplicate lines (exact match) and sort ascending (case-insensitive, stable).</summary>
    public static string UniqueSortedLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        return string.Join("\n", SplitLines(input)
            .Where(line => seen.Add(line))
            .OrderBy(line => line, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Sort lines descending (case-insensitive, stable for equal keys).</summary>
    public static string SortLinesDescending(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var lines = SplitLines(input);
        return string.Join("\n", lines.OrderByDescending(line => line, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Trim each line, drop blank lines, and join the rest with single spaces.</summary>
    public static string JoinLinesWithSpaces(string input) => JoinNonEmptyLines(input, " ");

    /// <summary>Trim each line, drop blank lines, and join the rest as a comma-separated list.</summary>
    public static string JoinLinesWithCommas(string input) => JoinNonEmptyLines(input, ", ");

    private static string JoinNonEmptyLines(string input, string separator)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var kept = SplitLines(input)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0);
        return string.Join(separator, kept);
    }

    /// <summary>Trim leading and trailing whitespace on every line, keeping line count.</summary>
    public static string TrimLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var lines = SplitLines(input);
        for (var index = 0; index < lines.Length; index++)
        {
            lines[index] = lines[index].Trim();
        }

        return string.Join("\n", lines);
    }

    /// <summary>Reverse line order without changing line content.</summary>
    public static string ReverseLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var lines = SplitLines(input);
        Array.Reverse(lines);
        return string.Join("\n", lines);
    }

    /// <summary>Prefix non-blank lines with sequential numbers (1. / 2. ...).</summary>
    public static string NumberLines(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var lines = SplitLines(input);
        var builder = new StringBuilder(input.Length + lines.Length * 3);
        var number = 1;
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
            {
                builder.Append('\n');
            }

            var line = lines[index];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            builder.Append(number++).Append(". ").Append(line);
        }

        return builder.ToString();
    }

    /// <summary>Strip common leading list numbers such as "1. ", "2、" or "(3)".</summary>
    public static string RemoveLineNumbers(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var lines = SplitLines(input);
        for (var index = 0; index < lines.Length; index++)
        {
            lines[index] = LineNumberPrefixRegex().Replace(lines[index], "");
        }

        return string.Join("\n", lines);
    }

    /// <summary>Convert full-width ASCII characters and ideographic spaces to half-width.</summary>
    public static string ToHalfWidth(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch == '\u3000')
            {
                builder.Append(' ');
            }
            else if (ch is >= '\uFF01' and <= '\uFF5E')
            {
                builder.Append((char)(ch - 0xFEE0));
            }
            else
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>Convert printable ASCII characters and spaces to full-width forms.</summary>
    public static string ToFullWidth(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch == ' ')
            {
                builder.Append('\u3000');
            }
            else if (ch is >= '!' and <= '~')
            {
                builder.Append((char)(ch + 0xFEE0));
            }
            else
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>Remove zero-width and other invisible formatting characters.</summary>
    public static string StripInvisibleCharacters(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (!IsInvisibleCharacter(ch))
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>Extract distinct http(s) URLs in order of appearance.</summary>
    public static string ExtractUrls(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return "";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (Match match in UrlInTextRegex().Matches(input))
        {
            var raw = match.Value;
            var terminator = raw.IndexOfAny(UrlTerminators);
            if (terminator >= 0)
            {
                raw = raw[..terminator];
            }

            var value = raw.TrimEnd('.', ',', ';', ')', ']');
            if (value.Length > 0 && seen.Add(value))
            {
                result.Add(value);
            }
        }

        return string.Join("\n", result);
    }

    /// <summary>Extract distinct numbers (decimals and thousands separators supported) in order of appearance.</summary>
    public static string ExtractNumbers(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return "";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (Match match in NumberRegex().Matches(input))
        {
            if (seen.Add(match.Value))
            {
                result.Add(match.Value);
            }
        }

        return string.Join("\n", result);
    }

    /// <summary>Extract distinct mainland China mobile numbers (11 digits, optional +86/separators) in order.</summary>
    public static string ExtractPhoneNumbers(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return "";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (Match match in PhoneNumberRegex().Matches(input))
        {
            var digits = new string(match.Value.Where(char.IsAsciiDigit).ToArray());
            if (digits.Length == 13 && digits.StartsWith("86", StringComparison.Ordinal))
            {
                digits = digits[3..];
            }

            if (digits.Length != 11 || digits[0] != '1' || digits[1] < '3' || digits[1] > '9')
            {
                continue;
            }

            if (seen.Add(digits))
            {
                result.Add(digits);
            }
        }

        return string.Join("\n", result);
    }

    /// <summary>Extract distinct e-mail addresses in order of appearance.</summary>
    public static string ExtractEmails(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return "";
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (Match match in EmailRegex().Matches(input))
        {
            if (seen.Add(match.Value))
            {
                result.Add(match.Value);
            }
        }

        return string.Join("\n", result);
    }

    /// <summary>Quick text statistics summary for copy/paste limits.</summary>
    public static string TextStats(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return "字符数：0\n非空白字符数：0\n行数：0\nUTF-8 字节数：0";
        }

        var normalized = NormalizeLines(input);
        var nonWhitespace = 0;
        foreach (var ch in input)
        {
            if (!char.IsWhiteSpace(ch))
            {
                nonWhitespace++;
            }
        }

        var lineCount = normalized.Split('\n').Length;
        var bytes = Encoding.UTF8.GetByteCount(input);
        return $"字符数：{input.Length}\n非空白字符数：{nonWhitespace}\n行数：{lineCount}\nUTF-8 字节数：{bytes}";
    }

    private static readonly char[] UrlTerminators =
        ['。', '，', '、', '；', '：', '！', '？', '（', '）', '【', '】', '《', '》', '「', '」', '“', '”', '‘', '’'];

    /// <summary>Transpose tab-separated rows (Excel copy/paste friendly). Rows may be ragged.</summary>
    public static string TransposeTabSeparated(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var rows = SplitLines(input)
            .Where(line => line.Length > 0)
            .Select(line => line.Split('\t'))
            .ToArray();
        if (rows.Length == 0)
        {
            return "";
        }

        var columns = rows.Max(row => row.Length);
        var builder = new StringBuilder(input.Length + columns);
        for (var column = 0; column < columns; column++)
        {
            if (column > 0)
            {
                builder.Append('\n');
            }

            for (var row = 0; row < rows.Length; row++)
            {
                if (row > 0)
                {
                    builder.Append('\t');
                }

                if (column < rows[row].Length)
                {
                    builder.Append(rows[row][column]);
                }
            }
        }

        return builder.ToString();
    }

    /// <summary>Convert tab-separated rows (first row = header) into a Markdown table.</summary>
    public static string TabSeparatedToMarkdownTable(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var rows = SplitLines(input)
            .Where(line => line.Length > 0)
            .Select(line => line.Split('\t'))
            .ToArray();
        if (rows.Length == 0)
        {
            return "";
        }

        var columns = rows.Max(row => row.Length);
        var builder = new StringBuilder(input.Length * 2);
        AppendMarkdownRow(builder, rows[0], columns);
        builder.Append('\n').Append('|');
        for (var column = 0; column < columns; column++)
        {
            builder.Append(" --- |");
        }

        for (var row = 1; row < rows.Length; row++)
        {
            builder.Append('\n');
            AppendMarkdownRow(builder, rows[row], columns);
        }

        return builder.ToString();
    }

    /// <summary>Convert a Markdown table back into tab-separated rows (paste into Excel).</summary>
    public static string MarkdownTableToTabSeparated(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        foreach (var raw in SplitLines(input))
        {
            var line = raw.Trim();
            if (line.Length == 0 || !line.Contains('|'))
            {
                continue;
            }

            var cells = SplitMarkdownRow(line);
            if (cells.All(IsTableSeparatorCell))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append(string.Join('\t', cells));
        }

        return builder.ToString();
    }

    /// <summary>Convert RFC 4180 CSV (quoted fields, embedded commas/newlines) into a Markdown table; first row is the header.</summary>
    public static string CsvToMarkdownTable(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var rows = ParseCsvRows(input)
            .Where(row => row.Any(cell => cell.Trim().Length > 0))
            .Select(row => row.Select(cell => cell.Trim()
                .Replace("\r\n", "<br>", StringComparison.Ordinal)
                .Replace('\r', ' ')
                .Replace("\n", "<br>", StringComparison.Ordinal)).ToArray())
            .ToArray();
        if (rows.Length == 0)
        {
            return "";
        }

        var columns = rows.Max(row => row.Length);
        var builder = new StringBuilder(input.Length * 2);
        AppendMarkdownRow(builder, rows[0], columns);
        builder.Append('\n').Append('|');
        for (var column = 0; column < columns; column++)
        {
            builder.Append(" --- |");
        }

        for (var row = 1; row < rows.Length; row++)
        {
            builder.Append('\n');
            AppendMarkdownRow(builder, rows[row], columns);
        }

        return builder.ToString();
    }

    /// <summary>Convert a Markdown table into RFC 4180 CSV (fields quoted only when needed).</summary>
    public static string MarkdownTableToCsv(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var builder = new StringBuilder(input.Length);
        foreach (var raw in SplitLines(input))
        {
            var line = raw.Trim();
            if (line.Length == 0 || !line.Contains('|'))
            {
                continue;
            }

            var cells = SplitMarkdownRow(line);
            if (cells.All(IsTableSeparatorCell))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            for (var index = 0; index < cells.Length; index++)
            {
                if (index > 0)
                {
                    builder.Append(',');
                }

                builder.Append(EscapeCsvField(cells[index]));
            }
        }

        return builder.ToString();
    }

    /// <summary>Convert a Unix timestamp (10-digit seconds or 13-digit milliseconds) into local yyyy-MM-dd HH:mm:ss.</summary>
    public static bool TryUnixTimestampToLocalDateTime(string input, out string output, out string? errorClass)
    {
        output = string.Empty;
        errorClass = null;
        var trimmed = input.Trim();
        if (trimmed.Length is not (10 or 13) || trimmed.Any(ch => ch is < '0' or > '9'))
        {
            errorClass = "invalid_timestamp";
            return false;
        }

        if (!long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            errorClass = "invalid_timestamp";
            return false;
        }

        // Every non-negative 10-digit (seconds) or 13-digit (milliseconds) value fits DateTimeOffset's range (max year 2286).
        var utc = trimmed.Length == 10
            ? DateTimeOffset.FromUnixTimeSeconds(value)
            : DateTimeOffset.FromUnixTimeMilliseconds(value);
        output = utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return true;
    }

    private static List<string[]> ParseCsvRows(string input)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        void EndField()
        {
            fields.Add(field.ToString());
            field.Clear();
        }

        void EndRow()
        {
            EndField();
            rows.Add(fields.ToArray());
            fields.Clear();
        }

        for (var index = 0; index < input.Length; index++)
        {
            var ch = input[index];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (index + 1 < input.Length && input[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }

                continue;
            }

            if (ch == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                EndField();
            }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && index + 1 < input.Length && input[index + 1] == '\n')
                {
                    index++;
                }

                EndRow();
            }
            else
            {
                field.Append(ch);
            }
        }

        if (inQuotes || field.Length > 0 || fields.Count > 0)
        {
            EndRow();
        }

        return rows;
    }

    private static string EscapeCsvField(string cell)
    {
        cell = cell.Replace("\r\n", "\n").Replace('\r', '\n');
        if (cell.IndexOfAny([',', '"', '\n']) < 0)
        {
            return cell;
        }

        return "\"" + cell.Replace("\"", "\"\"") + "\"";
    }

    private static bool IsTableSeparatorCell(string cell)
    {
        var inner = cell.Trim(':');
        return inner.Length > 0 && inner.All(ch => ch == '-');
    }

    private static string[] SplitMarkdownRow(string line)
    {
        if (line.StartsWith('|'))
        {
            line = line[1..];
        }

        if (line.EndsWith('|') && !line.EndsWith("\\|", StringComparison.Ordinal))
        {
            line = line[..^1];
        }

        var cells = new List<string>();
        var cell = new StringBuilder();
        for (var index = 0; index < line.Length; index++)
        {
            var ch = line[index];
            if (ch == '\\' && index + 1 < line.Length && line[index + 1] == '|')
            {
                cell.Append('|');
                index++;
            }
            else if (ch == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(ch);
            }
        }

        cells.Add(cell.ToString().Trim());
        return cells.ToArray();
    }

    private static void AppendMarkdownRow(StringBuilder builder, string[] cells, int columns)
    {
        builder.Append('|');
        for (var column = 0; column < columns; column++)
        {
            var cell = column < cells.Length ? cells[column] : "";
            builder.Append(' ').Append(cell.Replace("|", "\\|", StringComparison.Ordinal)).Append(" |");
        }
    }

    /// <summary>Current local date as yyyy-MM-dd.</summary>
    public static string FormatDate(DateTimeOffset now) => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Current local date and time as yyyy-MM-dd HH:mm.</summary>
    public static string FormatDateTime(DateTimeOffset now) => now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Unix timestamp in seconds (UTC).</summary>
    public static string FormatUnixTimestamp(DateTimeOffset now) => now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static string NormalizeLines(string input) => input.Replace("\r\n", "\n").Replace('\r', '\n');

    private static string[] SplitLines(string input)
    {
        var lines = NormalizeLines(input).Split('\n');
        return lines.Length > 1 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    private static bool IsInvisibleCharacter(char ch) => ch is
        '\u200B' or '\u200C' or '\u200D' or '\u200E' or '\u200F' or '\u2060' or '\uFEFF' or '\u00AD';

    [GeneratedRegex(@"[ \t\f\v]+")]
    private static partial Regex MultiWhitespaceRegex();

    [GeneratedRegex(@"[ \t\f\v]+")]
    private static partial Regex MultiWhitespaceOnLineRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex MultiBlankLinesRegex();

    [GeneratedRegex(@"<(script|style)[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"</?(p|div|br|tr|li|h[1-6]|section|article|header|footer|blockquote)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockBreakRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"<h([1-6])[^>]*>([\s\S]*?)</h\1>", RegexOptions.IgnoreCase)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"<a\s+[^>]*href\s*=\s*[""']([^""']+)[""'][^>]*>([\s\S]*?)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"<(strong|b)[^>]*>([\s\S]*?)</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"<(em|i)[^>]*>([\s\S]*?)</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ItalicRegex();

    [GeneratedRegex(@"<li[^>]*>([\s\S]*?)</li>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemRegex();

    [GeneratedRegex(@"https?://[^\s<>""']+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlInTextRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<!\d)(?:\+?86[-\s]?)?1[3-9]\d(?:[-\s]?\d){8}(?!\d)")]
    private static partial Regex PhoneNumberRegex();

    [GeneratedRegex(@"(?<![\d.,])(?:\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"^[ \t]{0,3}#{1,6}[ \t]+")]
    private static partial Regex MarkdownHeadingRegex();

    [GeneratedRegex(@"[ \t]+#+[ \t]*$")]
    private static partial Regex MarkdownHeadingClosingRegex();

    [GeneratedRegex(@"^[ \t]{0,3}>[ \t]?")]
    private static partial Regex MarkdownQuoteRegex();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownImageRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex MarkdownInlineCodeRegex();

    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1")]
    private static partial Regex MarkdownStrongRegex();

    [GeneratedRegex(@"\*(?=\S)([^*\n]+?)(?<=\S)\*")]
    private static partial Regex MarkdownEmphasisRegex();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~")]
    private static partial Regex MarkdownStrikeRegex();

    [GeneratedRegex(@"^[ \t]*[-*+][ \t]+")]
    private static partial Regex MarkdownBulletRegex();

    [GeneratedRegex(@"^([-*_])(?:[ \t]*\1){2,}$")]
    private static partial Regex MarkdownRuleRegex();

    [GeneratedRegex(@"^\s*(?:\(\d+\)|（\d+）|\[\d+\]|\d+\s*[.、．)）:：])\s*")]
    private static partial Regex LineNumberPrefixRegex();
}
