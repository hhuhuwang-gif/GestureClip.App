using System.Globalization;
using GestureClip.Features.Assistant;
using Xunit;

namespace GestureClip.Tests.Assistant;

public sealed class LocalTextTransformsTests
{
    [Fact]
    public void Trim_removes_leading_and_trailing_whitespace()
    {
        Assert.Equal("hello", LocalTextTransforms.Trim("  hello \n"));
    }

    [Fact]
    public void NormalizeWhitespace_collapses_runs()
    {
        Assert.Equal("a b c", LocalTextTransforms.NormalizeWhitespace(" a   b\t\tc "));
    }

    [Fact]
    public void Case_converters_work()
    {
        Assert.Equal("ABC", LocalTextTransforms.ToUpper("abc"));
        Assert.Equal("abc", LocalTextTransforms.ToLower("ABC"));
        Assert.Equal("Hello World", LocalTextTransforms.ToTitleCase("hello world"));
    }

    [Fact]
    public void Json_format_and_minify()
    {
        Assert.True(LocalTextTransforms.TryFormatJson("{\"a\":1}", out var pretty, out var error));
        Assert.Null(error);
        Assert.Contains("\n", pretty);
        Assert.Contains("\"a\"", pretty);

        Assert.True(LocalTextTransforms.TryMinifyJson(pretty, out var compact, out error));
        Assert.Null(error);
        Assert.Equal("{\"a\":1}", compact);
    }

    [Fact]
    public void Json_invalid_returns_error_class()
    {
        Assert.False(LocalTextTransforms.TryFormatJson("{bad", out _, out var error));
        Assert.Equal("invalid_json", error);
    }

    [Fact]
    public void Url_encode_decode_and_quote()
    {
        var encoded = LocalTextTransforms.UrlEncode("a b");
        Assert.Equal("a%20b", encoded);
        Assert.Equal("a b", LocalTextTransforms.UrlDecode(encoded));

        Assert.Equal("\"hi \\\"there\\\"\"", LocalTextTransforms.Quote("hi \"there\""));
        Assert.Equal("hi \"there\"", LocalTextTransforms.Unquote("\"hi \\\"there\\\"\""));
        Assert.Equal("plain", LocalTextTransforms.Unquote("'plain'"));
    }

    [Fact]
    public void CollapseBlankLines_limits_empty_rows()
    {
        Assert.Equal("a\n\nb", LocalTextTransforms.CollapseBlankLines("a\n\n\n\nb\n"));
    }

    [Fact]
    public void HtmlToPlainText_strips_tags()
    {
        var plain = LocalTextTransforms.HtmlToPlainText("<p>Hello <b>world</b></p>");
        Assert.Contains("Hello", plain);
        Assert.Contains("world", plain);
        Assert.DoesNotContain("<", plain);
    }

    [Fact]
    public void ToMarkdownLite_converts_simple_link_and_heading()
    {
        var md = LocalTextTransforms.ToMarkdownLite("<h2>Title</h2><p><a href=\"https://example.com\">Go</a></p>");
        Assert.Contains("## Title", md);
        Assert.Contains("[Go](https://example.com)", md);
    }

    [Fact]
    public void CleanTrackingUrls_removes_utm_and_spm()
    {
        var cleaned = LocalTextTransforms.CleanTrackingUrls(
            "see https://example.com/path?id=1&utm_source=tw&spm=a.b.c&keep=yes end");
        Assert.Contains("https://example.com/path?id=1&keep=yes", cleaned);
        Assert.DoesNotContain("utm_source", cleaned);
        Assert.DoesNotContain("spm=", cleaned);
    }

    [Fact]
    public void ToPlainText_handles_plain_input()
    {
        // Plain input keeps original content (no aggressive collapse).
        Assert.Equal("hi\n\n\n", LocalTextTransforms.ToPlainText("hi\n\n\n"));
    }

    [Fact]
    public void Line_tools_handle_blank_dedupe_sort_and_numbering()
    {
        Assert.Equal("a\nb", LocalTextTransforms.RemoveBlankLines("a\r\n  \r\n\nb\n"));
        Assert.Equal("a\nb", LocalTextTransforms.DedupeLines("a\nb\na\n"));
        Assert.Equal("a\nb\nc", LocalTextTransforms.SortLines("c\na\nb"));
        Assert.Equal("1. a\n\n2. b", LocalTextTransforms.NumberLines("a\n\nb"));
    }

    [Fact]
    public void RemoveLineNumbers_strips_common_prefixes_only()
    {
        Assert.Equal("a\nb\nc\nd", LocalTextTransforms.RemoveLineNumbers("1. a\n2、b\n(3) c\n[4] d"));
        Assert.Equal("2026年计划", LocalTextTransforms.RemoveLineNumbers("2026年计划"));
    }

    [Fact]
    public void Width_and_invisible_character_conversion_round_trips_ascii()
    {
        var full = LocalTextTransforms.ToFullWidth("A1 !");
        Assert.Equal("Ａ１\u3000！", full);
        Assert.Equal("A1 !", LocalTextTransforms.ToHalfWidth(full));
        Assert.Equal("ab", LocalTextTransforms.StripInvisibleCharacters("a\u200B\uFEFFb\u00AD"));
    }

    [Fact]
    public void Extract_urls_and_emails_are_deduplicated_in_order()
    {
        const string text = "看 https://example.com/a?x=1。再发 https://example.com/a?x=1 和 http://b.test/p，联系 A@Example.com 或 a@example.com。";
        Assert.Equal("https://example.com/a?x=1\nhttp://b.test/p", LocalTextTransforms.ExtractUrls(text));
        Assert.Equal("A@Example.com", LocalTextTransforms.ExtractEmails(text));
        Assert.Equal("", LocalTextTransforms.ExtractEmails("没有邮箱"));
    }

    [Fact]
    public void Table_tools_transpose_ragged_rows_and_build_markdown_table()
    {
        Assert.Equal("a\t1\nb\t2\nc\t", LocalTextTransforms.TransposeTabSeparated("a\tb\tc\n1\t2\n"));
        Assert.Equal(
            "| 姓名 | 金额 |\n| --- | --- |\n| 张三 | 100 |\n| 李四 | 200 |",
            LocalTextTransforms.TabSeparatedToMarkdownTable("姓名\t金额\n张三\t100\n李四\t200"));
        Assert.Equal(
            "| a | b |\n| --- | --- |\n| 1 |  |",
            LocalTextTransforms.TabSeparatedToMarkdownTable("a\tb\n1"));
    }

    [Fact]
    public void Base64_encode_and_decode_round_trip_and_reject_invalid_input()
    {
        var encoded = LocalTextTransforms.Base64Encode("你好, GestureClip!");
        Assert.Equal("5L2g5aW9LCBHZXN0dXJlQ2xpcCE=", encoded);
        Assert.True(LocalTextTransforms.TryDecodeBase64("5L2g5aW9LCBH ZXN0dXJl\nQ2xpcCE=", out var decoded, out var error));
        Assert.Null(error);
        Assert.Equal("你好, GestureClip!", decoded);
        Assert.False(LocalTextTransforms.TryDecodeBase64("not base64!!", out _, out var invalid));
        Assert.Equal("invalid_base64", invalid);
    }

    [Fact]
    public void Markdown_to_plain_text_strips_formatting_but_keeps_fenced_code()
    {
        const string markdown = "# 标题 ##\n\n> 引用 **重点** 和 `code`\n\n- 第一项\n- 第二项\n\n[链接](https://example.com) ~~旧~~\n\n---\n\n```csharp\nvar x = **1**;\n```";
        var plain = LocalTextTransforms.MarkdownToPlainText(markdown);
        Assert.Contains("标题", plain);
        Assert.DoesNotContain("##", plain);
        Assert.Contains("引用 重点 和 code", plain);
        Assert.Contains("• 第一项", plain);
        Assert.Contains("链接 旧", plain);
        Assert.DoesNotContain("https://example.com", plain);
        Assert.DoesNotContain("~~", plain);
        Assert.DoesNotContain("---", plain);
        Assert.Contains("var x = **1**;", plain);
        Assert.DoesNotContain("```", plain);
    }

    [Fact]
    public void JoinLines_trims_lines_skips_blanks_and_uses_requested_separator()
    {
        const string input = "  第一行 \r\n\r\n  第二行\t\n第三行";
        Assert.Equal("第一行 第二行 第三行", LocalTextTransforms.JoinLinesWithSpaces(input));
        Assert.Equal("第一行, 第二行, 第三行", LocalTextTransforms.JoinLinesWithCommas(input));
        Assert.Equal("", LocalTextTransforms.JoinLinesWithSpaces("  \n\n  "));
        Assert.Equal("", LocalTextTransforms.JoinLinesWithCommas(""));
    }

    [Fact]
    public void UniqueSortedLines_dedupes_exact_lines_then_sorts_case_insensitively()
    {
        Assert.Equal("a\nb\nB\nc", LocalTextTransforms.UniqueSortedLines("b\na\nB\na\nc"));
        Assert.Equal("", LocalTextTransforms.UniqueSortedLines(""));
        Assert.Null(LocalTextTransforms.UniqueSortedLines(null!));
    }

    [Fact]
    public void SortLinesDescending_is_case_insensitive_and_stable()
    {
        Assert.Equal("c\nb\na\nA", LocalTextTransforms.SortLinesDescending("a\nA\nb\nc"));
        Assert.Equal("", LocalTextTransforms.SortLinesDescending(""));
    }

    [Fact]
    public void ExtractNumbers_keeps_order_and_supports_decimals_and_thousands_separators()
    {
        const string text = "金额 1,234.50，数量 88，重复 88，税率 3.14。";
        Assert.Equal("1,234.50\n88\n3.14", LocalTextTransforms.ExtractNumbers(text));
        Assert.Equal("", LocalTextTransforms.ExtractNumbers("没有数字"));
        Assert.Equal("", LocalTextTransforms.ExtractNumbers(""));
    }

    [Fact]
    public void ExtractPhoneNumbers_normalizes_and_dedupes_mainland_mobile_numbers()
    {
        const string text = "联系人：+86 138-1234-5678，备用 13812345678；座机 010-12345678；订单号 138123456789；另一个 19912345678。";
        Assert.Equal("13812345678\n19912345678", LocalTextTransforms.ExtractPhoneNumbers(text));
        Assert.Equal("", LocalTextTransforms.ExtractPhoneNumbers("没有号码 12345"));
        Assert.Equal("", LocalTextTransforms.ExtractPhoneNumbers(""));
    }

    [Fact]
    public void TrimLines_and_ReverseLines_work_line_by_line()
    {
        Assert.Equal("a\nb\n", LocalTextTransforms.TrimLines("  a  \n\tb\t\n   "));
        Assert.Equal("c\nb\na", LocalTextTransforms.ReverseLines("a\nb\nc\n"));
        Assert.Equal("a", LocalTextTransforms.ReverseLines("a"));
        Assert.Equal("", LocalTextTransforms.ReverseLines(""));
    }

    [Fact]
    public void Markdown_table_converts_back_to_tab_separated_rows()
    {
        const string markdown = "| 姓名 | 金额 |\n| --- | :---: |\n| 张三 | 100 |\n| a \\| b | 200 |";
        Assert.Equal("姓名\t金额\n张三\t100\na | b\t200", LocalTextTransforms.MarkdownTableToTabSeparated(markdown));

        const string tsv = "姓名\t金额\n张三\t100";
        Assert.Equal(tsv, LocalTextTransforms.MarkdownTableToTabSeparated(LocalTextTransforms.TabSeparatedToMarkdownTable(tsv)));
        Assert.Equal("", LocalTextTransforms.MarkdownTableToTabSeparated("not a table"));
    }

    [Fact]
    public void Insert_helpers_format_date_datetime_and_unix_timestamp()
    {
        var now = new DateTimeOffset(2026, 12, 28, 9, 5, 0, TimeSpan.FromHours(8));
        Assert.Equal("2026-12-28", LocalTextTransforms.FormatDate(now));
        Assert.Equal("2026-12-28 09:05", LocalTextTransforms.FormatDateTime(now));
        Assert.Equal("1798419900", LocalTextTransforms.FormatUnixTimestamp(now));
    }

    [Fact]
    public void Csv_converts_to_markdown_table_with_quoted_fields_commas_and_newlines()
    {
        const string csv = "姓名,备注,金额\r\n张三,\"含,逗号\",100\r\n\r\n李四,\"第一行\n第二行\",200\r\n\"王|五\",\"说\"\"你好\"\"\",300\r\n";
        Assert.Equal(
            "| 姓名 | 备注 | 金额 |\n| --- | --- | --- |\n| 张三 | 含,逗号 | 100 |\n| 李四 | 第一行<br>第二行 | 200 |\n| 王\\|五 | 说\"你好\" | 300 |",
            LocalTextTransforms.CsvToMarkdownTable(csv));
        Assert.Equal("", LocalTextTransforms.CsvToMarkdownTable(""));
        Assert.Equal("", LocalTextTransforms.CsvToMarkdownTable(" , \n , "));
    }

    [Fact]
    public void Markdown_table_converts_to_csv_with_minimal_quoting()
    {
        const string markdown = "| 姓名 | 备注 |\n| --- | :---: |\n| 张三 | 含,逗号 |\n| 李四 | 说\"你好\" |\n| 王 \\| 五 | 空 |";
        Assert.Equal(
            "姓名,备注\n张三,\"含,逗号\"\n李四,\"说\"\"你好\"\"\"\n王 | 五,空",
            LocalTextTransforms.MarkdownTableToCsv(markdown));

        const string csv = "姓名,金额\n张三,100\n李四,\"含,逗号\"";
        Assert.Equal(csv, LocalTextTransforms.MarkdownTableToCsv(LocalTextTransforms.CsvToMarkdownTable(csv)));
        Assert.Equal("", LocalTextTransforms.MarkdownTableToCsv("not a table"));
        Assert.Equal("", LocalTextTransforms.MarkdownTableToCsv(""));
    }

    [Fact]
    public void Unix_timestamp_converts_to_local_datetime_for_seconds_and_milliseconds()
    {
        const long seconds = 1798419900;
        var expectedSeconds = DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        Assert.True(LocalTextTransforms.TryUnixTimestampToLocalDateTime(" 1798419900 ", out var fromSeconds, out var errorClass));
        Assert.Null(errorClass);
        Assert.Equal(expectedSeconds, fromSeconds);

        const long milliseconds = 1798419900500;
        var expectedMillis = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        Assert.True(LocalTextTransforms.TryUnixTimestampToLocalDateTime("1798419900500", out var fromMillis, out errorClass));
        Assert.Null(errorClass);
        Assert.Equal(expectedMillis, fromMillis);

        Assert.False(LocalTextTransforms.TryUnixTimestampToLocalDateTime("not-a-timestamp", out _, out errorClass));
        Assert.Equal("invalid_timestamp", errorClass);
        Assert.False(LocalTextTransforms.TryUnixTimestampToLocalDateTime("17984199001234", out _, out errorClass));
        Assert.Equal("invalid_timestamp", errorClass);
        Assert.False(LocalTextTransforms.TryUnixTimestampToLocalDateTime("123", out _, out errorClass));
        Assert.Equal("invalid_timestamp", errorClass);
        Assert.False(LocalTextTransforms.TryUnixTimestampToLocalDateTime("1798419900abc", out _, out errorClass));
        Assert.Equal("invalid_timestamp", errorClass);
        Assert.False(LocalTextTransforms.TryUnixTimestampToLocalDateTime("", out _, out errorClass));
        Assert.Equal("invalid_timestamp", errorClass);
    }

    [Fact]
    public void TextStats_counts_characters_lines_and_utf8_bytes()
    {
        Assert.Equal(
            "字符数：5\n非空白字符数：3\n行数：2\nUTF-8 字节数：7",
            LocalTextTransforms.TextStats("a b\n中"));
        Assert.Contains("字符数：0", LocalTextTransforms.TextStats(""));
    }
}
