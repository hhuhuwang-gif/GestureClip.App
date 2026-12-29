using System.Text;
using GestureClip.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestureClip.Tests.Database;

public sealed class DatabaseInitializerTests
{
    [Fact]
    public async Task InitializeAsync_fails_on_corrupt_database_without_modifying_file()
    {
        var root = Path.Combine(Path.GetTempPath(), "gestureclip-initializer-tests", Guid.NewGuid().ToString("N"));
        var dbPath = Path.Combine(root, "gestureclip.db");
        var original = Encoding.UTF8.GetBytes("this is not a sqlite database");
        try
        {
            Directory.CreateDirectory(root);
            await File.WriteAllBytesAsync(dbPath, original);
            var options = new DatabaseOptions { DatabasePath = dbPath };
            var factory = new SqliteConnectionFactory(options, NullLogger<SqliteConnectionFactory>.Instance);
            var initializer = new DatabaseInitializer(
                factory,
                new SqlMigrationRunner(NullLogger<SqlMigrationRunner>.Instance),
                new ClipboardFtsBackfillService(factory, NullLogger<ClipboardFtsBackfillService>.Instance),
                NullLogger<DatabaseInitializer>.Instance);

            var exception = await Assert.ThrowsAnyAsync<SqliteException>(
                () => initializer.InitializeAsync(CancellationToken.None));

            var message = DatabaseErrorDescriber.Describe(exception, dbPath, "启动时数据库初始化/迁移");
            Assert.Contains("已损坏", message);
            Assert.Contains("不会自动删除", message);
            SqliteConnection.ClearAllPools();
            Assert.Equal(original, await File.ReadAllBytesAsync(dbPath));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
