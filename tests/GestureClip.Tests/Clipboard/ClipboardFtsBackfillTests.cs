using Dapper;
using GestureClip.Features.Clipboard;
using GestureClip.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed class ClipboardFtsBackfillTests
{
    [Fact]
    public async Task Initialize_backfills_preexisting_rows_in_background_and_becomes_ready()
    {
        await using var database = await BackfillDatabase.CreateAsync(seedRowsBeforeMigration: true);
        var service = new ClipboardFtsBackfillService(
            database.ConnectionFactory,
            NullLogger<ClipboardFtsBackfillService>.Instance);

        await service.InitializeAsync(CancellationToken.None);
        await WaitUntilAsync(() => service.IsReady, TimeSpan.FromSeconds(10));

        await using var connection = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None);
        var indexed = await connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM ClipboardItemsFts_docsize;");
        Assert.Equal(2, indexed);
        var completed = await connection.ExecuteScalarAsync<long>(
            "SELECT Completed FROM ClipboardFtsState WHERE Id = 1;");
        Assert.Equal(1, completed);

        var repository = new ClipboardRepository(database.ConnectionFactory, service);
        var results = await repository.SearchAsync("hello world", 20, CancellationToken.None);
        Assert.Single(results);
        Assert.Contains("hello world", results[0].TextContent ?? results[0].PreviewText ?? "");
    }

    [Fact]
    public async Task Initialize_treats_databases_without_state_table_as_ready()
    {
        await using var database = await BackfillDatabase.CreateAsync(seedRowsBeforeMigration: false);
        await using (var connection = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None))
        {
            await connection.ExecuteAsync("DROP TABLE ClipboardFtsState;");
        }

        var service = new ClipboardFtsBackfillService(
            database.ConnectionFactory,
            NullLogger<ClipboardFtsBackfillService>.Instance);

        await service.InitializeAsync(CancellationToken.None);

        Assert.True(service.IsReady);
    }

    [Fact]
    public async Task Migration10_drops_image_base64_from_fts_and_backfill_restores_searchable_fields()
    {
        await using var database = await BackfillDatabase.CreateAsync(seedRowsBeforeMigration: false);
        await using (var connection = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None))
        {
            var now = DateTimeOffset.UtcNow.ToString("O");
            await connection.ExecuteAsync(
                """
INSERT INTO ClipboardItems (Id, ContentType, TextContent, PreviewText, Hash, SourceApp, SourceProcess, CreatedAt, UpdatedAt)
VALUES (@Id, 'image/png', 'base64uniquetoken content', 'image preview caption', @Hash, 'Test', 'test.exe', @Now, @Now);
""",
                new { Id = Guid.NewGuid().ToString(), Hash = Guid.NewGuid().ToString(), Now = now });

            var oldMatches = await connection.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM ClipboardItemsFts WHERE ClipboardItemsFts MATCH @Query;",
                new { Query = "\"base64uniquetoken\"" });
            Assert.Equal(1, oldMatches);

            var runner = new SqlMigrationRunner(NullLogger<SqlMigrationRunner>.Instance);
            await runner.RunAsync(connection,
                [new SqlMigration(10, "clipboard_fts_text_only", ClipboardFtsTextOnlyMigration.Sql)],
                CancellationToken.None);
        }

        var service = new ClipboardFtsBackfillService(
            database.ConnectionFactory,
            NullLogger<ClipboardFtsBackfillService>.Instance);
        await service.InitializeAsync(CancellationToken.None);
        await WaitUntilAsync(() => service.IsReady, TimeSpan.FromSeconds(10));

        await using (var connection = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None))
        {
            var base64Matches = await connection.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM ClipboardItemsFts WHERE ClipboardItemsFts MATCH @Query;",
                new { Query = "\"base64uniquetoken\"" });
            Assert.Equal(0, base64Matches);

            var previewMatches = await connection.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM ClipboardItemsFts WHERE ClipboardItemsFts MATCH @Query;",
                new { Query = "\"image preview caption\"" });
            Assert.Equal(1, previewMatches);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                Assert.Fail("Timed out waiting for FTS backfill to complete.");
            }

            await Task.Delay(25);
        }
    }

    private sealed class BackfillDatabase : IAsyncDisposable
    {
        private readonly string _path;

        private BackfillDatabase(string path, ISqliteConnectionFactory connectionFactory)
        {
            _path = path;
            ConnectionFactory = connectionFactory;
        }

        public ISqliteConnectionFactory ConnectionFactory { get; }

        public static async Task<BackfillDatabase> CreateAsync(bool seedRowsBeforeMigration)
        {
            var path = Path.Combine(Path.GetTempPath(), $"gestureclip-fts-backfill-{Guid.NewGuid():N}.db");
            var factory = new SqliteConnectionFactory(
                new DatabaseOptions { DatabasePath = path },
                NullLogger<SqliteConnectionFactory>.Instance);
            var database = new BackfillDatabase(path, factory);
            await using var connection = await factory.OpenConnectionAsync(CancellationToken.None);
            var runner = new SqlMigrationRunner(NullLogger<SqlMigrationRunner>.Instance);
            var preMigrations = new[]
            {
                new SqlMigration(1, "initial", InitialMigration.Sql),
                new SqlMigration(5, "clipboard_image_thumbnails", ClipboardThumbnailMigration.Sql),
                new SqlMigration(7, "clipboard_ocr_text", ClipboardOcrMigration.Sql)
            };
            await runner.RunAsync(connection, preMigrations, CancellationToken.None);

            if (seedRowsBeforeMigration)
            {
                var now = DateTimeOffset.UtcNow.ToString("O");
                foreach (var text in new[] { "hello world legacy row", "something else entirely" })
                {
                    await connection.ExecuteAsync(
                        """
INSERT INTO ClipboardItems (Id, ContentType, TextContent, PreviewText, Hash, SourceApp, SourceProcess, CreatedAt, UpdatedAt)
VALUES (@Id, 'text', @Text, @Text, @Hash, 'Test', 'test.exe', @Now, @Now);
""",
                        new { Id = Guid.NewGuid().ToString(), Text = text, Hash = Guid.NewGuid().ToString(), Now = now });
                }
            }

            await runner.RunAsync(connection,
                [
                    new SqlMigration(9, "clipboard_fts_and_pinyin", ClipboardFtsMigration.Sql),
                    new SqlMigration(11, "clipboard_snippet_group", ClipboardSnippetGroupMigration.Sql)
                ],
                CancellationToken.None);
            return database;
        }

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            try
            {
                File.Delete(_path);
                File.Delete($"{_path}-wal");
                File.Delete($"{_path}-shm");
            }
            catch
            {
            }

            return ValueTask.CompletedTask;
        }
    }
}
