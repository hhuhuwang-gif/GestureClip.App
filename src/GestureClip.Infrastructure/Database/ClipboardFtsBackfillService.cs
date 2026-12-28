using Dapper;
using Microsoft.Extensions.Logging;

namespace GestureClip.Infrastructure.Database;

/// <summary>
/// 迁移 9 只建 FTS 表和触发器，历史数据由后台按批补索引，避免大库升级时阻塞启动。
/// 补索引完成前 <see cref="IsReady"/> 为 false，搜索自动回退 LIKE。
/// 对升级前已同步 rebuild 过的旧库（无 ClipboardFtsState 表）视为已就绪。
/// </summary>
public sealed class ClipboardFtsBackfillService
{
    private const int BatchSize = 2000;

    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly ILogger<ClipboardFtsBackfillService> _logger;
    private volatile bool _isReady = true;
    private int _started;

    public ClipboardFtsBackfillService(
        ISqliteConnectionFactory connectionFactory,
        ILogger<ClipboardFtsBackfillService> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    public bool IsReady => _isReady;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var pending = await HasPendingBackfillAsync(cancellationToken);
        if (!pending)
        {
            _isReady = true;
            return;
        }

        _isReady = false;
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return;
        }

        _ = Task.Run(RunBackfillAsync);
    }

    private async Task<bool> HasPendingBackfillAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var tableExists = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'ClipboardFtsState';");
        if (tableExists == 0)
        {
            return false;
        }

        var completed = await connection.ExecuteScalarAsync<long?>(
            "SELECT Completed FROM ClipboardFtsState WHERE Id = 1;");
        return completed != 1;
    }

    private async Task RunBackfillAsync()
    {
        try
        {
            var total = 0;
            while (true)
            {
                var inserted = await BackfillBatchAsync();
                if (inserted == 0)
                {
                    break;
                }

                total += inserted;
                _logger.LogInformation("Clipboard FTS backfill progress: {TotalIndexed} rows indexed.", total);
            }

            await using (var connection = await _connectionFactory.OpenConnectionAsync(CancellationToken.None))
            {
                await connection.ExecuteAsync(
                    "UPDATE ClipboardFtsState SET Completed = 1 WHERE Id = 1;");
            }

            _isReady = true;
            _logger.LogInformation(
                "Clipboard FTS backfill completed in background. Indexed {TotalIndexed} rows.", total);
        }
        catch (Exception ex)
        {
            _isReady = false;
            _logger.LogError(ex, "Clipboard FTS backfill failed; search will keep using LIKE fallback.");
        }
    }

    private async Task<int> BackfillBatchAsync()
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(CancellationToken.None);
        const string sql = """
INSERT INTO ClipboardItemsFts(rowid, TextContent, PreviewText, OcrText)
SELECT c.rowid,
       CASE WHEN c.ContentType = 'text' THEN c.TextContent ELSE NULL END,
       c.PreviewText,
       c.OcrText
FROM ClipboardItems c
LEFT JOIN ClipboardItemsFts_docsize d ON d.id = c.rowid
WHERE d.id IS NULL
LIMIT @BatchSize;
""";
        return await connection.ExecuteAsync(sql, new { BatchSize });
    }
}
