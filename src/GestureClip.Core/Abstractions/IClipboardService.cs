using GestureClip.Core.Clipboard;

namespace GestureClip.Core.Abstractions;

public interface IClipboardService : IClipboardSearchIndex
{
    bool IsCaptureEnabled { get; }

    DateTimeOffset? SuppressCaptureUntil { get; }

    /// <summary>
    /// Monotonically increases whenever persisted clipboard history changes.
    /// Consumers can reuse an already loaded page while this value is unchanged.
    /// </summary>
    long HistoryRevision => 0;

    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);

    Task SetCaptureEnabledAsync(bool enabled, CancellationToken cancellationToken);

    void SuppressCaptureFor(TimeSpan duration);

    Task CaptureTextAsync(ClipboardCapture capture, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClipboardItem>> SearchAsync(string keyword, int limit, CancellationToken cancellationToken);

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

    Task PasteAsync(ClipboardItem item, PasteOptions options, CancellationToken cancellationToken);

    Task CopyItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken);

    Task<int> DeleteItemsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Re-insert previously deleted history items (same ids). Used for short-lived undo.
    /// </summary>
    Task RestoreItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    Task SetPinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken);

    Task SetFavoriteAsync(Guid id, bool isFavorite, CancellationToken cancellationToken);

    /// <summary>
    /// Insert a user-authored text snippet directly into history as a favorite.
    /// Returns the stored item, or null if the text was empty.
    /// </summary>
    Task<ClipboardItem?> AddSnippetAsync(string text, CancellationToken cancellationToken)
    {
        return Task.FromResult<ClipboardItem?>(null);
    }

    /// <summary>
    /// Insert a normal (non-favorite) text history record, used when merging selected records into a new entry.
    /// Returns the stored item, or null when the text was empty.
    /// </summary>
    Task<ClipboardItem?> AddTextRecordAsync(string text, CancellationToken cancellationToken)
    {
        return AddSnippetAsync(text, cancellationToken);
    }

    /// <summary>
    /// Edit a text history item in place (CopyQ-style). Returns the updated item,
    /// or null when the item does not exist / is not text / the text is empty.
    /// </summary>
    Task<ClipboardItem?> UpdateTextContentAsync(Guid id, string text, CancellationToken cancellationToken)
    {
        return Task.FromResult<ClipboardItem?>(null);
    }

    async Task<ClipboardItem?> AddSnippetAsync(string text, string? group, CancellationToken cancellationToken)
    {
        var item = await AddSnippetAsync(text, cancellationToken);
        if (item is null)
        {
            return null;
        }

        await SetSnippetGroupAsync(item.Id, group, cancellationToken);
        return item with { SnippetGroup = group };
    }

    Task SetSnippetGroupAsync(Guid id, string? group, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<ClipboardItem>> GetAllAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<ClipboardItem>>([]);
    }

    /// <summary>Imports persisted history items, skipping existing ids/hashes. Returns inserted count.</summary>
    Task<int> ImportItemsAsync(IReadOnlyList<ClipboardItem> items, CancellationToken cancellationToken)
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
            ClipboardContentFilter.Links => LooksLikeLink(item),
            _ => true
        };
    }

    private static bool LooksLikeLink(ClipboardItem item)
    {
        if (!item.IsText)
        {
            return false;
        }

        var text = item.TextContent ?? item.PreviewText ?? "";
        return text.Contains("://", StringComparison.Ordinal) ||
            text.StartsWith("www.", StringComparison.OrdinalIgnoreCase);
    }
}
