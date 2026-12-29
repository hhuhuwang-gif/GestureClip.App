using GestureClip.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GestureClip.Tests.Database;

public sealed class DatabaseErrorDescriberTests
{
    private const string DatabasePath = @"C:\Users\tester\AppData\Local\GestureClip\gestureclip.db";

    [Fact]
    public void Corrupt_database_message_mentions_backup_and_never_auto_deletes()
    {
        var message = DatabaseErrorDescriber.Describe(
            new SqliteException("file is not a database", 26),
            DatabasePath,
            "启动时数据库初始化/迁移");

        Assert.Contains("已损坏", message);
        Assert.Contains("不会自动删除", message);
        Assert.Contains("备份", message);
        Assert.Contains(DatabasePath, message);
        Assert.Contains("file is not a database", message);
    }

    [Fact]
    public void Read_only_and_unauthorized_messages_mention_permissions_and_unchanged_database()
    {
        var sqliteMessage = DatabaseErrorDescriber.Describe(
            new SqliteException("attempt to write a readonly database", 8),
            DatabasePath,
            "WAL 检查点");
        var permissionMessage = DatabaseErrorDescriber.Describe(
            new UnauthorizedAccessException("Access denied"),
            DatabasePath,
            "数据库整理（VACUUM）");

        Assert.Contains("只读", sqliteMessage);
        Assert.Contains("权限", sqliteMessage);
        Assert.Contains("未被修改", sqliteMessage);
        Assert.Contains("WAL 检查点失败", sqliteMessage);
        Assert.Contains(DatabasePath, permissionMessage);
        Assert.Contains("权限不足", permissionMessage);
        Assert.Contains("未被修改", permissionMessage);
    }

    [Fact]
    public void Busy_full_and_generic_migration_messages_are_actionable()
    {
        var busy = DatabaseErrorDescriber.Describe(
            new SqliteException("database is locked", 5),
            DatabasePath,
            "读取数据库状态");
        var full = DatabaseErrorDescriber.Describe(
            new SqliteException("database or disk is full", 13),
            DatabasePath,
            "数据库整理（VACUUM）");
        var migration = DatabaseErrorDescriber.Describe(
            new SqliteException("no such table: MissingTable", 1),
            DatabasePath,
            "数据库迁移");

        Assert.Contains("占用", busy);
        Assert.Contains("稍后重试", busy);
        Assert.Contains("磁盘空间不足", full);
        Assert.Contains("未被修改", full);
        Assert.Contains("数据库迁移失败", migration);
        Assert.Contains("已回滚", migration);
        Assert.Contains("不会自动删除", migration);
        Assert.Contains("MissingTable", migration);
    }
}
