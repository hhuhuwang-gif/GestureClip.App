using System.IO;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Maintenance;
using Microsoft.Data.Sqlite;

namespace GestureClip.Infrastructure.Database;

public sealed class DatabaseMaintenanceService : IDatabaseMaintenanceService
{
    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly DatabaseOptions _options;

    public DatabaseMaintenanceService(ISqliteConnectionFactory connectionFactory, DatabaseOptions options)
    {
        _connectionFactory = connectionFactory;
        _options = options;
    }

    public async Task<DatabaseMaintenanceSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var pageCount = await ScalarLongAsync(connection, "PRAGMA page_count;", cancellationToken);
        var pageSize = await ScalarLongAsync(connection, "PRAGMA page_size;", cancellationToken);
        var freelistCount = await ScalarLongAsync(connection, "PRAGMA freelist_count;", cancellationToken);
        var itemCount = (int)await ScalarLongAsync(connection, "SELECT COUNT(*) FROM ClipboardItems;", cancellationToken);
        var (databaseBytes, walBytes, _) = ReadFileBytes(_options.DatabasePath);
        return new DatabaseMaintenanceSnapshot(
            _options.DatabasePath,
            databaseBytes,
            walBytes,
            pageCount,
            pageSize,
            freelistCount,
            freelistCount * pageSize,
            itemCount);
    }

    public async Task<DatabaseMaintenanceResult> CheckpointAsync(CancellationToken cancellationToken)
    {
        var before = ReadFileBytes(_options.DatabasePath);
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var (busy, logPages, checkpointedPages) = await RunCheckpointAsync(connection, cancellationToken);
        var after = ReadFileBytes(_options.DatabasePath);
        return new DatabaseMaintenanceResult(
            "WAL 检查点",
            before.Database,
            after.Database,
            Math.Max(0, before.Wal - after.Wal),
            busy,
            logPages,
            checkpointedPages,
            busy == 0
                ? $"检查点完成，回收 WAL 日志 {Math.Max(0, logPages - checkpointedPages)} 页。"
                : "检查点部分完成：数据库正被其他操作占用，请稍后重试。");
    }

    public async Task<DatabaseMaintenanceResult> VacuumAsync(CancellationToken cancellationToken)
    {
        var before = ReadFileBytes(_options.DatabasePath);
        SqliteConnection.ClearAllPools();
        await using (var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "VACUUM;";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        SqliteConnection.ClearAllPools();
        int busy;
        int logPages;
        int checkpointedPages;
        await using (var checkpointConnection = await _connectionFactory.OpenConnectionAsync(cancellationToken))
        {
            (busy, logPages, checkpointedPages) = await RunCheckpointAsync(checkpointConnection, cancellationToken);
        }

        var after = ReadFileBytes(_options.DatabasePath);
        var reclaimed = before.Total - after.Total;
        return new DatabaseMaintenanceResult(
            "VACUUM 整理",
            before.Total,
            after.Total,
            Math.Max(0, reclaimed),
            busy,
            logPages,
            checkpointedPages,
            reclaimed >= 0
                ? $"整理完成，释放 {FormatBytes(reclaimed)}。"
                : $"整理完成，文件增加 {FormatBytes(-reclaimed)}。");
    }

    private static async Task<(int Busy, int LogPages, int CheckpointedPages)> RunCheckpointAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return (0, 0, 0);
        }

        return (
            reader.IsDBNull(0) ? 0 : reader.GetInt32(0),
            reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
            reader.IsDBNull(2) ? 0 : reader.GetInt32(2));
    }

    private static async Task<long> ScalarLongAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private static (long Database, long Wal, long Total) ReadFileBytes(string databasePath)
    {
        var database = File.Exists(databasePath) ? new FileInfo(databasePath).Length : 0;
        var walPath = databasePath + "-wal";
        var wal = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;
        return (database, wal, database + wal);
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024d:F1} KB";
        return $"{bytes / (1024d * 1024d):F2} MB";
    }
}
