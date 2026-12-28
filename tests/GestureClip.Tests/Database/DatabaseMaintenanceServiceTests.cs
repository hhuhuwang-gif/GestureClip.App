using Dapper;
using GestureClip.Core.Clipboard;
using GestureClip.Features.Clipboard;
using GestureClip.Infrastructure.Database;
using GestureClip.Infrastructure.Paths;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Database;

public sealed class DatabaseMaintenanceServiceTests
{
    [Fact]
    public async Task Snapshot_checkpoint_and_vacuum_reclaim_space_and_keep_history()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestureclip-maintenance-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPathProvider(root);
            var options = new DatabaseOptions { DatabasePath = paths.DatabasePath };
            var factory = new SqliteConnectionFactory(options, NullLogger<SqliteConnectionFactory>.Instance);
            var initializer = new DatabaseInitializer(
                factory,
                new SqlMigrationRunner(NullLogger<SqlMigrationRunner>.Instance),
                new ClipboardFtsBackfillService(factory, NullLogger<ClipboardFtsBackfillService>.Instance),
                NullLogger<DatabaseInitializer>.Instance);
            await initializer.InitializeAsync(CancellationToken.None);

            await using (var connection = await factory.OpenConnectionAsync(CancellationToken.None))
            {
                var columns = await connection.QueryAsync<string>(
                    "SELECT name FROM pragma_table_info('ClipboardItems');");
                Assert.Contains("SnippetGroup", columns);
            }

            var repository = new ClipboardRepository(factory);
            var now = DateTimeOffset.UtcNow;
            var ids = new List<Guid>();
            var body = new string('x', 2048);
            for (var index = 0; index < 40; index++)
            {
                var id = Guid.NewGuid();
                ids.Add(id);
                await repository.InsertAsync(new ClipboardItem(
                    id,
                    "text",
                    $"row-{index}-{body}",
                    $"row-{index}",
                    "hash-" + index,
                    "plain-" + index,
                    "test.exe",
                    "test.exe",
                    false,
                    false,
                    false,
                    0,
                    now.AddSeconds(-index),
                    now.AddSeconds(-index),
                    null), CancellationToken.None);
            }

            await repository.DeleteAsync(ids.Take(30).ToArray(), CancellationToken.None);
            var maintenance = new DatabaseMaintenanceService(factory, options);

            var before = await maintenance.GetSnapshotAsync(CancellationToken.None);
            Assert.Equal(options.DatabasePath, before.DatabasePath);
            Assert.Equal(10, before.ClipboardItemCount);
            Assert.True(before.PageSize > 0);
            Assert.Equal(before.FreelistCount * before.PageSize, before.FreeBytes);
            Assert.True(before.FreelistCount > 0);

            var checkpoint = await maintenance.CheckpointAsync(CancellationToken.None);
            Assert.Equal("WAL 检查点", checkpoint.Operation);
            Assert.False(string.IsNullOrWhiteSpace(checkpoint.Message));
            Assert.True(checkpoint.ReclaimedBytes >= 0);

            var vacuum = await maintenance.VacuumAsync(CancellationToken.None);
            Assert.Equal("VACUUM 整理", vacuum.Operation);
            Assert.True(vacuum.BeforeBytes > 0);
            Assert.True(vacuum.AfterBytes > 0);
            Assert.True(vacuum.ReclaimedBytes > 0);
            Assert.Contains("整理完成", vacuum.Message);

            var after = await maintenance.GetSnapshotAsync(CancellationToken.None);
            Assert.Equal(10, after.ClipboardItemCount);
            Assert.Equal(0, after.FreelistCount);
            var remaining = await repository.SearchAsync("row-", 20, CancellationToken.None);
            Assert.Equal(10, remaining.Count);
            Assert.Contains(remaining, item => item.TextContent!.StartsWith("row-39-", StringComparison.Ordinal));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Cancelled_maintenance_operations_do_not_modify_existing_history()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestureclip-maintenance-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPathProvider(root);
            var options = new DatabaseOptions { DatabasePath = paths.DatabasePath };
            var factory = new SqliteConnectionFactory(options, NullLogger<SqliteConnectionFactory>.Instance);
            var initializer = new DatabaseInitializer(
                factory,
                new SqlMigrationRunner(NullLogger<SqlMigrationRunner>.Instance),
                new ClipboardFtsBackfillService(factory, NullLogger<ClipboardFtsBackfillService>.Instance),
                NullLogger<DatabaseInitializer>.Instance);
            await initializer.InitializeAsync(CancellationToken.None);
            var repository = new ClipboardRepository(factory);
            await repository.InsertAsync(new ClipboardItem(
                Guid.NewGuid(), "text", "keep-me", "keep-me", "keep-hash", "keep-plain",
                "test.exe", "test.exe", false, true, false, 0,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null), CancellationToken.None);
            var maintenance = new DatabaseMaintenanceService(factory, options);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => maintenance.GetSnapshotAsync(cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => maintenance.CheckpointAsync(cts.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => maintenance.VacuumAsync(cts.Token));

            var after = await maintenance.GetSnapshotAsync(CancellationToken.None);
            Assert.Equal(1, after.ClipboardItemCount);
            var items = await repository.GetAllAsync(CancellationToken.None);
            var kept = Assert.Single(items);
            Assert.Equal("keep-me", kept.TextContent);
            Assert.True(kept.IsFavorite);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Maintenance_operations_fail_without_destroying_path_when_database_path_is_a_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestureclip-maintenance-tests", Guid.NewGuid().ToString("N"));
        var databaseDirectory = Path.Combine(root, "not-a-database");
        try
        {
            Directory.CreateDirectory(databaseDirectory);
            var options = new DatabaseOptions { DatabasePath = databaseDirectory };
            var factory = new SqliteConnectionFactory(options, NullLogger<SqliteConnectionFactory>.Instance);
            var maintenance = new DatabaseMaintenanceService(factory, options);

            var snapshotError = await Record.ExceptionAsync(() => maintenance.GetSnapshotAsync(CancellationToken.None));
            var checkpointError = await Record.ExceptionAsync(() => maintenance.CheckpointAsync(CancellationToken.None));
            var vacuumError = await Record.ExceptionAsync(() => maintenance.VacuumAsync(CancellationToken.None));

            Assert.NotNull(snapshotError);
            Assert.NotNull(checkpointError);
            Assert.NotNull(vacuumError);
            Assert.True(Directory.Exists(databaseDirectory));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
