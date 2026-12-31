using GestureClip.Core.Clipboard;

namespace GestureClip.Core.Abstractions;

public interface IClipboardSearchIndex
{
    Task<IReadOnlyList<ClipboardSearchEntry>> ReadSearchIndexAsync(
        ClipboardSearchIndexPage page, CancellationToken cancellationToken);

    /// <summary>Loads list presentation fields for matching IDs, without full image Base64.</summary>
    Task<IReadOnlyList<ClipboardItem>> GetDisplayItemsAsync(
        IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Returns IDs whose pinyin initials match <paramref name="keyword"/>, ordered by pinned/activity.
    /// The result also includes literal matches that fall beyond the stored initials window.
    /// Returns null when indexed pinyin search is unavailable and callers should scan the search pool.
    /// </summary>
    Task<IReadOnlyList<Guid>?> FindPinyinMatchesAsync(
        string keyword, ClipboardContentFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>?>(null);
}
