using Dapper;
using GestureClip.Core.Clipboard;
using Microsoft.Data.Sqlite;

namespace GestureClip.Features.Clipboard;

public sealed partial class ClipboardRepository
{
    private const int MaximumSearchIndexPageSize = 5000;
    private const int MaximumDisplayItemBatchSize = 900;
    // Mirrors PinyinInitialMatcher.MaxScanChars: each persisted field keeps at most this many initials.
    private const int PinyinInitialsFieldCap = 2048;
    private const int MaximumPinyinKeywordLength = 64;

    private sealed record PinyinMatchRow(Guid Id, bool Pinned, string ActivityKey, string CreatedAt);
    private sealed record LegacyPinyinRow(
        Guid Id, bool Pinned, string ActivityKey, string CreatedAt,
        bool IsText, string? TextContent, string? PreviewText, string? OcrText);
    private sealed record PinyinBackfillRow(string Id, string? PreviewText, string? TextContent, string? OcrText);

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

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>?> FindPinyinMatchesAsync(
        string keyword, ClipboardContentFilter filter, CancellationToken cancellationToken)
    {
        var normalized = NormalizePinyinKeyword(keyword);
        if (normalized.Length == 0)
        {
            return [];
        }

        var trimmed = keyword.Trim();
        var likePattern = $"%{EscapeLikeValue(trimmed)}%";
        var filterSql = ToFilterSql(filter);
        var filterAnd = filterSql.Length == 0 ? "" : $" AND {filterSql}";

        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            var matches = new List<PinyinMatchRow>();
            var seen = new HashSet<Guid>();

            // Scan only the covering PinyinInitials index. Rows whose initials may have been capped
            // fall back to a literal LIKE so matches beyond the cap remain reachable.
            var mainSql = $"""
SELECT c.Id, c.IsPinned, COALESCE(c.LastUsedAt, c.CreatedAt) AS ActivityKey, c.CreatedAt
FROM ClipboardItems c
JOIN (
    SELECT rowid AS r, instr(PinyinInitials, @Keyword) > 0 AS hit
    FROM ClipboardItems INDEXED BY IX_ClipboardItems_PinyinInitials
    WHERE PinyinInitials IS NOT NULL
      AND (instr(PinyinInitials, @Keyword) > 0 OR length(PinyinInitials) >= @Cap)
) m ON c.rowid = m.r
WHERE (m.hit = 1 OR
    ((c.ContentType = 'text' AND (c.TextContent LIKE @LikeKeyword ESCAPE '\' OR c.PreviewText LIKE @LikeKeyword ESCAPE '\' OR IFNULL(c.OcrText,'') LIKE @LikeKeyword ESCAPE '\'))
     OR (c.ContentType <> 'text' AND (c.PreviewText LIKE @LikeKeyword ESCAPE '\' OR IFNULL(c.OcrText,'') LIKE @LikeKeyword ESCAPE '\')))){filterAnd}
""";
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = mainSql;
                command.Parameters.AddWithValue("@Keyword", normalized);
                command.Parameters.AddWithValue("@LikeKeyword", likePattern);
                command.Parameters.AddWithValue("@Cap", PinyinInitialsFieldCap);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = Guid.Parse(reader.GetString(0));
                    if (seen.Add(id))
                    {
                        matches.Add(new PinyinMatchRow(
                            id,
                            reader.GetInt64(1) != 0,
                            reader.IsDBNull(2) ? "" : reader.GetString(2),
                            reader.IsDBNull(3) ? "" : reader.GetString(3)));
                    }
                }
            }

            // Legacy rows without persisted initials compute initials at runtime, matching the
            // previous pool-based fallback. The read transaction keeps both queries on one snapshot.
            var legacySql = $"""
SELECT Id, IsPinned, COALESCE(LastUsedAt, CreatedAt) AS ActivityKey, CreatedAt,
    ContentType = 'text' COLLATE NOCASE AS IsText,
    CASE WHEN ContentType LIKE 'image/%' THEN NULL ELSE TextContent END AS TextContent,
    PreviewText, OcrText
FROM ClipboardItems
WHERE PinyinInitials IS NULL{filterAnd}
""";
            var legacyRows = new List<LegacyPinyinRow>();
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = legacySql;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    legacyRows.Add(new LegacyPinyinRow(
                        Guid.Parse(reader.GetString(0)),
                        reader.GetInt64(1) != 0,
                        reader.IsDBNull(2) ? "" : reader.GetString(2),
                        reader.IsDBNull(3) ? "" : reader.GetString(3),
                        reader.GetInt64(4) != 0,
                        reader.IsDBNull(5) ? null : reader.GetString(5),
                        reader.IsDBNull(6) ? null : reader.GetString(6),
                        reader.IsDBNull(7) ? null : reader.GetString(7)));
                }
            }

            if (legacyRows.Count > 0)
            {
                var entries = new ClipboardSearchEntry[legacyRows.Count];
                for (var index = 0; index < legacyRows.Count; index++)
                {
                    var row = legacyRows[index];
                    entries[index] = new ClipboardSearchEntry(
                        row.Id, row.IsText, row.TextContent, row.PreviewText, row.OcrText);
                }

                var searchIndex = PinyinSearchIndex.Build(entries);
                var indices = new int[entries.Length];
                var matchCount = searchIndex.FindMatches(normalized, indices.AsSpan(0, entries.Length));
                for (var index = 0; index < matchCount; index++)
                {
                    var row = legacyRows[indices[index]];
                    if (seen.Add(row.Id))
                    {
                        matches.Add(new PinyinMatchRow(row.Id, row.Pinned, row.ActivityKey, row.CreatedAt));
                    }
                }
            }

            await transaction.CommitAsync(cancellationToken);
            matches.Sort(static (left, right) =>
            {
                var pinned = right.Pinned.CompareTo(left.Pinned);
                if (pinned != 0) return pinned;
                var activity = string.CompareOrdinal(right.ActivityKey, left.ActivityKey);
                if (activity != 0) return activity;
                return string.CompareOrdinal(right.CreatedAt, left.CreatedAt);
            });
            var results = new Guid[matches.Count];
            for (var index = 0; index < matches.Count; index++)
            {
                results[index] = matches[index].Id;
            }

            return results;
        }
        finally
        {
            await transaction.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public async Task<int> BackfillPinyinInitialsBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(batchSize, 1, 1000);
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var rows = new List<PinyinBackfillRow>(limit);
        await using (var select = connection.CreateCommand())
        {
            select.CommandText = """
SELECT Id, PreviewText,
    CASE WHEN ContentType LIKE 'image/%' THEN NULL ELSE TextContent END AS TextContent,
    OcrText
FROM ClipboardItems
WHERE PinyinInitials IS NULL
LIMIT @Limit;
""";
            select.Parameters.AddWithValue("@Limit", limit);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(new PinyinBackfillRow(
                    reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3)));
            }
        }

        if (rows.Count == 0)
        {
            return 0;
        }

        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            await using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
UPDATE ClipboardItems
SET PinyinInitials = @PinyinInitials
WHERE Id = @Id AND PinyinInitials IS NULL;
""";
            var idParameter = update.Parameters.Add("@Id", SqliteType.Text);
            var initialsParameter = update.Parameters.Add("@PinyinInitials", SqliteType.Text);
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                idParameter.Value = row.Id;
                initialsParameter.Value = PinyinInitialMatcher.BuildCombinedInitials(
                    row.PreviewText, row.TextContent, row.OcrText);
                await update.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return rows.Count;
        }
        finally
        {
            await transaction.DisposeAsync();
        }
    }

    private static string NormalizePinyinKeyword(string keyword)
    {
        Span<char> buffer = stackalloc char[MaximumPinyinKeywordLength];
        var length = 0;
        foreach (var character in keyword)
        {
            if (length == buffer.Length)
            {
                break;
            }

            if (character > 0x7F || !char.IsAsciiLetterOrDigit(character))
            {
                continue;
            }

            buffer[length++] = character <= 'Z' ? (char)(character + 32) : character;
        }

        return new string(buffer[..length]);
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
