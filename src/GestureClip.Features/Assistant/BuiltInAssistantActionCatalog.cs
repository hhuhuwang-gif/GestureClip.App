using GestureClip.Core.Abstractions;
using GestureClip.Core.Assistant;

namespace GestureClip.Features.Assistant;

public sealed class BuiltInAssistantActionCatalog : IAssistantActionCatalog
{
    public const string TrimId = "text.trim";
    public const string NormalizeWhitespaceId = "text.normalize_whitespace";
    public const string UpperId = "text.upper";
    public const string LowerId = "text.lower";
    public const string TitleCaseId = "text.title_case";
    public const string JsonFormatId = "text.json_format";
    public const string JsonMinifyId = "text.json_minify";
    public const string UrlEncodeId = "text.url_encode";
    public const string Base64EncodeId = "text.base64_encode";
    public const string Base64DecodeId = "text.base64_decode";
    public const string MarkdownToTextId = "text.markdown_to_text";
    public const string UrlDecodeId = "text.url_decode";
    public const string QuoteId = "text.quote";
    public const string UnquoteId = "text.unquote";
    public const string CollapseBlankLinesId = "text.collapse_blank_lines";
    public const string PlainTextId = "text.plain";
    public const string HtmlToTextId = "text.html_to_text";
    public const string ToMarkdownId = "text.to_markdown";
    public const string CleanUrlId = "text.clean_url";
    public const string RemoveBlankLinesId = "text.remove_blank_lines";
    public const string DedupeLinesId = "text.dedupe_lines";
    public const string SortLinesId = "text.sort_lines";
    public const string SortLinesDescId = "text.sort_lines_desc";
    public const string UniqueSortedLinesId = "text.unique_sorted_lines";
    public const string JoinLinesSpacesId = "text.lines_to_single_line";
    public const string JoinLinesCommasId = "text.lines_to_comma_list";
    public const string TrimLinesId = "text.trim_lines";
    public const string ReverseLinesId = "text.reverse_lines";
    public const string NumberLinesId = "text.number_lines";
    public const string RemoveLineNumbersId = "text.remove_line_numbers";
    public const string ToHalfWidthId = "text.to_halfwidth";
    public const string ToFullWidthId = "text.to_fullwidth";
    public const string StripInvisibleId = "text.strip_invisible";
    public const string ExtractUrlsId = "text.extract_urls";
    public const string ExtractEmailsId = "text.extract_emails";
    public const string ExtractPhonesId = "text.extract_phones";
    public const string ExtractNumbersId = "text.extract_numbers";
    public const string TextStatsId = "text.stats";
    public const string TransposeTsvId = "text.transpose_tsv";
    public const string TsvToMarkdownId = "text.tsv_to_markdown";
    public const string MarkdownToTsvId = "text.markdown_to_tsv";
    public const string CsvToMarkdownId = "text.csv_to_markdown";
    public const string MarkdownToCsvId = "text.markdown_to_csv";
    public const string UnixToDateTimeId = "text.unix_to_datetime";
    public const string InsertCurrentDateId = "insert.current_date";
    public const string InsertCurrentDateTimeId = "insert.current_datetime";
    public const string InsertUnixTimestampId = "insert.unix_timestamp";
    public const string OpenSettingsId = "app.open_settings";
    public const string ExportDiagnosticsId = "app.export_diagnostics";

    private static readonly IReadOnlyList<AssistantActionDefinition> Actions =
    [
        new(TrimId, "去除首尾空格", "文本整理", "去掉剪贴板文本开头和结尾的空白。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(NormalizeWhitespaceId, "合并多余空格", "文本整理", "把连续空白压成单个空格，并去掉首尾空白。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(CollapseBlankLinesId, "合并多余空行", "文本整理", "把连续空行压成最多一个空行。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(PlainTextId, "转为纯文本", "粘贴变形", "去掉 HTML/多余空白，只保留可读纯文本。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(HtmlToTextId, "HTML 转文本", "粘贴变形", "剥离 HTML 标签与脚本样式，保留正文。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ToMarkdownId, "转为 Markdown", "粘贴变形", "把简单 HTML 转成轻量 Markdown（标题/链接/列表）。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(CleanUrlId, "链接净化", "粘贴变形", "去掉 utm、spm、fbclid 等追踪参数，保留干净链接。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(UpperId, "转成大写", "大小写", "把文本全部转成大写。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(LowerId, "转成小写", "大小写", "把文本全部转成小写。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(TitleCaseId, "转成标题大小写", "大小写", "按当前语言规则转成标题大小写。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(JsonFormatId, "JSON 美化", "JSON", "把 JSON 格式化成缩进文本。无效 JSON 会提示失败。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(JsonMinifyId, "JSON 压缩", "JSON", "把 JSON 压成单行。无效 JSON 会提示失败。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(UrlEncodeId, "URL 编码", "编码", "对文本做 URL 编码。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(Base64EncodeId, "Base64 编码", "编码", "把文本按 UTF-8 编码为 Base64。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(Base64DecodeId, "Base64 解码", "编码", "把 Base64 文本解码为 UTF-8 文本，自动忽略空白换行。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(MarkdownToTextId, "Markdown 转纯文本", "文本整理", "去掉标题、强调、链接、引用等 Markdown 标记，保留代码块内容。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(UrlDecodeId, "URL 解码", "编码", "对文本做 URL 解码。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(QuoteId, "加双引号", "引号", "给文本加上双引号，并转义内部引号。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(UnquoteId, "去掉外层引号", "引号", "去掉文本外层的单引号或双引号。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(RemoveBlankLinesId, "删除空行", "行处理", "删掉空白行，只保留有内容的行。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(DedupeLinesId, "行去重", "行处理", "删除重复行，保留每行第一次出现的位置。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(SortLinesId, "行排序", "行处理", "按字母顺序升序排列每一行（英文不区分大小写）。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(SortLinesDescId, "行排序（倒序）", "行处理", "按字母顺序倒序排列每一行（英文不区分大小写）。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(UniqueSortedLinesId, "行去重并排序", "行处理", "先去掉完全重复的行，再按字母顺序升序排列（英文不区分大小写）。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(JoinLinesSpacesId, "多行合并（空格）", "行处理", "去掉每行首尾空白和空行后合并成一行，行间用一个空格分隔。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(JoinLinesCommasId, "多行合并（逗号）", "行处理", "去掉每行首尾空白和空行后用逗号加空格连接，适合把一列数据变成逗号列表。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(TrimLinesId, "逐行去首尾空格", "行处理", "去掉每一行开头和结尾的空格、制表符。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ReverseLinesId, "行倒序", "行处理", "把每一行按相反顺序排列，行内容不变。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(NumberLinesId, "添加行号", "行处理", "给非空行依次加上 1. 2. 3. 行号。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(RemoveLineNumbersId, "去除行号", "行处理", "去掉行首的 1.、2、、(3) 等列表编号。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ToHalfWidthId, "全角转半角", "全半角", "把全角字母数字标点和全角空格转为半角。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ToFullWidthId, "半角转全角", "全半角", "把半角字母数字标点和空格转为全角。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(StripInvisibleId, "清除不可见字符", "文本整理", "去掉零宽空格、BOM、软连字符等不可见字符。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ExtractUrlsId, "提取链接", "提取", "从文本中提取所有 http/https 链接并按顺序去重。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ExtractEmailsId, "提取邮箱", "提取", "从文本中提取所有邮箱地址并按顺序去重。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ExtractPhonesId, "提取手机号", "提取", "从文本中提取中国大陆手机号（支持 +86、空格或短横线分隔）并按顺序去重。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(ExtractNumbersId, "提取数字", "提取", "从文本中提取数字（支持小数和千分位逗号）并按顺序去重。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(TextStatsId, "文本统计", "信息", "统计字符数、非空白字符数、行数和 UTF-8 字节数。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(TransposeTsvId, "表格转置（TSV）", "表格", "把从 Excel/表格复制的制表符分隔数据行列互换。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(TsvToMarkdownId, "表格转 Markdown", "表格", "把制表符分隔数据转成 Markdown 表格，首行作为表头。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(MarkdownToTsvId, "Markdown 表格转 TSV", "表格", "把 Markdown 表格转成制表符分隔数据，可直接粘贴到 Excel。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(CsvToMarkdownId, "CSV 转 Markdown 表格", "表格", "把逗号分隔数据（支持引号字段、引号内逗号/换行）转成 Markdown 表格，首行作为表头。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(MarkdownToCsvId, "Markdown 表格转 CSV", "表格", "把 Markdown 表格转成逗号分隔数据，按需给含逗号/引号/换行的字段加引号。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(UnixToDateTimeId, "时间戳转日期时间", "时间", "把 10 位秒或 13 位毫秒 Unix 时间戳转成本地 yyyy-MM-dd HH:mm:ss 日期时间。", AssistantInputKind.ClipboardText, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(InsertCurrentDateId, "插入当前日期", "插入", "复制今天的日期，格式 yyyy-MM-dd。", AssistantInputKind.None, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(InsertCurrentDateTimeId, "插入当前日期时间", "插入", "复制当前日期和时间，格式 yyyy-MM-dd HH:mm。", AssistantInputKind.None, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(InsertUnixTimestampId, "插入 Unix 时间戳", "插入", "复制当前 Unix 时间戳（秒）。", AssistantInputKind.None, AssistantOutputKind.Clipboard, AssistantPrivacyLevel.LocalOnly),
        new(OpenSettingsId, "打开设置", "应用", "打开 GestureClip 设置窗口。", AssistantInputKind.None, AssistantOutputKind.None, AssistantPrivacyLevel.LocalOnly),
        new(ExportDiagnosticsId, "导出诊断包", "应用", "导出隐私安全的诊断包，不包含剪贴板正文。", AssistantInputKind.None, AssistantOutputKind.None, AssistantPrivacyLevel.LocalOnly)
    ];

    private static readonly Dictionary<string, AssistantActionDefinition> ById =
        Actions.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AssistantActionDefinition> GetActions() => Actions;

    public AssistantActionDefinition? GetById(string actionId)
    {
        if (string.IsNullOrWhiteSpace(actionId))
        {
            return null;
        }

        return ById.TryGetValue(actionId.Trim(), out var definition) ? definition : null;
    }
}
