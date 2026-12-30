using Dapper;
using GestureClip.Core.Clipboard;

namespace GestureClip.Features.Clipboard;

public sealed partial class ClipboardRepository
{
    private const int MaximumSearchIndexPageSize = 5000;
    private const int MaximumDisplayItemBatchSize = 900;

    public async Task<IReadOnlyList<ClipboardSearchEntry>> ReadSearchIndexAsync(
        ClipboardSearchIndexPage page, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var filterSql = ToFilterSql(page.Filter);
        var whereSql = filterSql.Length == 0 ? "" : $"WHERE {filterSql}";
        // Pinyin matches only need persisted initials; legacy rows without them still read
        // TextContent so the runtime pinyin fallback keeps working. Regex search keeps full text.
        var textContentSql = page.IncludeTextContent
            ? "CASE WHEN ContentType LIKE 'image/%' THEN NULL ELSE TextContent END"
            : "CASE WHEN PinyinInitials IS NULL AND ContentType NOT LIKE 'image/%' THEN TextContent ELSE NULL END";
        var sql = $"""
SELECT Id, ContentType = 'text' COLLATE NOCASE AS IsText,
    {textContentSql} AS TextContent,
    PreviewText, OcrText, PinyinInitials
FROM ClipboardItems
{whereSql}
ORDER BY IsPinned DESC, COALESCE(LastUsedAt, CreatedAt) DESC, CreatedAt DESC
LIMIT @Limit OFFSET @Offset;
""";
        var limit = Math.Clamp(page.Limit, 1, MaximumSearchIndexPageSize);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@Limit", limit);
        command.Parameters.AddWithValue("@Offset", Math.Max(0, page.Offset));
        var entries = new List<ClipboardSearchEntry>(limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            entries.Add(new ClipboardSearchEntry(
                Guid.Parse(reader.GetString(0)),
                reader.GetInt64(1) != 0,
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return entries;
    }

    public async Task<IReadOnlyList<ClipboardItem>> GetDisplayItemsAsync(
        IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0) return [];
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var results = new Dictionary<Guid, ClipboardItem>();
        // Batch SQL parameters without limiting the number of matches returned to the caller.
        foreach (var batch in ids.Distinct().Chunk(MaximumDisplayItemBatchSize))
        {
            var rows = await connection.QueryAsync<ClipboardItemRow>(new CommandDefinition("""
SELECT Id, ContentType,
    CASE WHEN ContentType LIKE 'image/%' THEN NULL ELSE TextContent END AS TextContent,
    ThumbnailContent, PreviewText, Hash, PlainTextHash, SourceApp, SourceProcess,
    IsPinned, IsFavorite, IsSensitive, UseCount, CreatedAt, UpdatedAt, LastUsedAt, OcrText, SnippetGroup
FROM ClipboardItems
WHERE Id IN @Ids;
""", new { Ids = batch.Select(id => id.ToString()).ToArray() }, cancellationToken: cancellationToken));
            foreach (var row in rows)
            {
                var item = row.ToModel();
                results[item.Id] = item;
            }
        }

        return ids.Where(results.ContainsKey).Select(id => results[id]).ToArray();
    }

}
