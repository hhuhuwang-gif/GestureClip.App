using GestureClip.Core.Clipboard;
using Microsoft.Extensions.Logging;

namespace GestureClip.Features.Clipboard;

public sealed partial class ClipboardService
{
    private const int PinyinBackfillBatchSize = 200;

    public Task<IReadOnlyList<ClipboardSearchEntry>> ReadSearchIndexAsync(
        ClipboardSearchIndexPage page, CancellationToken cancellationToken) =>
        _clipboardRepository.ReadSearchIndexAsync(page, cancellationToken);

    public Task<IReadOnlyList<ClipboardItem>> GetDisplayItemsAsync(
        IReadOnlyList<Guid> ids, CancellationToken cancellationToken) =>
        _clipboardRepository.GetDisplayItemsAsync(ids, cancellationToken);

    public Task<IReadOnlyList<Guid>?> FindPinyinMatchesAsync(
        string keyword, ClipboardContentFilter filter, CancellationToken cancellationToken) =>
        _clipboardRepository.FindPinyinMatchesAsync(keyword, filter, cancellationToken);

    public Task<int> BackfillPinyinInitialsBatchAsync(int batchSize, CancellationToken cancellationToken) =>
        _clipboardRepository.BackfillPinyinInitialsBatchAsync(batchSize, cancellationToken);

    /// <summary>Fills persisted initials for legacy rows in the background after startup.</summary>
    private async Task BackfillPinyinInitialsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var updated = await _clipboardRepository.BackfillPinyinInitialsBatchAsync(
                    PinyinBackfillBatchSize, cancellationToken);
                if (updated == 0)
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Clipboard pinyin initials backfill failed.");
        }
    }
}
