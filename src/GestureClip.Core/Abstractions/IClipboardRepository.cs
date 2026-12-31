using GestureClip.Core.Clipboard;

namespace GestureClip.Core.Abstractions;

public interface IClipboardRepository : IClipboardSearchIndex
{
    Task<ClipboardItem?> FindByHashAsync(string hash, CancellationToken cancellationToken);

    Task InsertAsync(ClipboardItem item, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken);

    /// <summary>Fills persisted pinyin initials for legacy rows; returns rows updated in this batch.</summary>
    Task<int> BackfillPinyinInitialsBatchAsync(int batchSize, CancellationToken cancellationToken) =>
        Task.FromResult(0);

    Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, int offset, CancellationToken cancellationToken)
    {
        return offset <= 0
            ? SearchAsync(keyword, limit, cancellationToken)
            : Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
    }

    async Task<IReadOnlyList<ClipboardItem>> SearchAsync(
        string keyword,
        int limit,
        int offset,
        ClipboardContentFilter filter,
        CancellationToken cancellationToken)
    {
        var results = await SearchAsync(keyword, limit, offset, cancellationToken);
        return results.Where(item => MatchesFilter(item, filter)).ToArray();
    }

    Task<ClipboardItem?> GetLatestAsync(CancellationToken cancellationToken);

    Task<ClipboardItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return Task.FromResult<ClipboardItem?>(null);
    }

    Task TouchAsync(Guid id, CancellationToken cancellationToken)
    {
        return IncrementUseCountAsync(id, cancellationToken);
    }

    Task IncrementUseCountAsync(Guid id, CancellationToken cancellationToken);

    async Task IncrementUseCountsAsync(IReadOnlyDictionary<Guid, int> increments, CancellationToken cancellationToken)
    {
        foreach (var (id, count) in increments)
        {
            for (var index = 0; index < count; index++)
            {
                await IncrementUseCountAsync(id, cancellationToken);
            }
        }
    }

    Task<int> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken);

    Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken);

    Task SetOcrTextAsync(Guid id, string? ocrText, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    Task SetSnippetGroupAsync(Guid id, string? group, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<ClipboardItem>> GetAllAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
    }

    /// <summary>Inserts items whose Id and Hash are both absent; returns inserted count.</summary>
    async Task<int> InsertManyIfMissingAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken)
    {
        var inserted = 0;
        foreach (var item in items)
        {
            if (await GetByIdAsync(item.Id, cancellationToken) is not null ||
                await FindByHashAsync(item.Hash, cancellationToken) is not null)
            {
                continue;
            }

            await InsertAsync(item, cancellationToken);
            inserted++;
        }

        return inserted;
    }

    /// <summary>Rewrites a text item's content (with recomputed hashes/preview). Default no-op.</summary>
    Task UpdateTextContentAsync(
        Guid id,
        string text,
        string hash,
        string? plainTextHash,
        string preview,
        CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    Task<bool> IsProcessBlockedAsync(string? processName, CancellationToken cancellationToken);

    Task<int> GetCountAsync(CancellationToken cancellationToken);

    Task<int> ClearAllAsync(CancellationToken cancellationToken);

    Task<int> ClearUnpinnedAsync(CancellationToken cancellationToken);

    Task<int> CleanupAsync(int maxItems, int retentionDays, CancellationToken cancellationToken);

    Task<int> DeleteExpiredSensitiveAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        return Task.FromResult(0);
    }

    private static bool MatchesFilter(ClipboardItem item, ClipboardContentFilter filter)
    {
        return filter switch
        {
            ClipboardContentFilter.Pinned => item.IsPinned,
            ClipboardContentFilter.Favorites => item.IsFavorite,
            ClipboardContentFilter.Text => item.IsText,
            ClipboardContentFilter.Images => item.IsImage,
            ClipboardContentFilter.Links => item.IsText &&
                ((item.TextContent ?? item.PreviewText ?? "").Contains("://", StringComparison.Ordinal) ||
                 (item.TextContent ?? item.PreviewText ?? "").StartsWith("www.", StringComparison.OrdinalIgnoreCase)),
            _ => true
        };
    }
}
