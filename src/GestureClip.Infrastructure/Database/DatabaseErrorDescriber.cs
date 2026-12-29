using System.IO;
using Microsoft.Data.Sqlite;

namespace GestureClip.Infrastructure.Database;

public static class DatabaseErrorDescriber
{
    private const int SqlitePermission = 3;
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteReadOnly = 8;
    private const int SqliteCorrupt = 11;
    private const int SqliteFull = 13;
    private const int SqliteCannotOpen = 14;
    private const int SqliteNotADatabase = 26;

    public static string Describe(Exception exception, string databasePath, string operation)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var sqlite = FindSqliteException(exception);
        if (sqlite is not null)
        {
            return sqlite.SqliteErrorCode switch
            {
                SqliteCorrupt or SqliteNotADatabase =>
                    $"{operation}失败：数据库文件已损坏或不是有效的 SQLite 数据库。程序不会自动删除它；请先备份并移走该文件后重新启动，再查看日志获取详细信息。数据库文件：{databasePath}。（{sqlite.Message}）",
                SqliteReadOnly or SqliteCannotOpen or SqlitePermission =>
                    $"{operation}失败：数据库文件或所在目录不可写（只读、权限不足或无法打开）。请检查目录写权限与磁盘空间后重试，现有数据库未被修改。数据库文件：{databasePath}。（{sqlite.Message}）",
                SqliteFull =>
                    $"{operation}失败：磁盘空间不足。请清理磁盘后重试，现有数据库未被修改。数据库文件：{databasePath}。（{sqlite.Message}）",
                SqliteBusy or SqliteLocked =>
                    $"{operation}失败：数据库正被其他操作占用，请稍后重试。数据库文件：{databasePath}。（{sqlite.Message}）",
                _ =>
                    $"{operation}失败：数据库操作未完成；如为迁移失败，当前迁移已回滚，程序不会自动删除现有数据库。请查看日志后重试。数据库文件：{databasePath}。（{sqlite.Message}）"
            };
        }

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is UnauthorizedAccessException)
            {
                return $"{operation}失败：数据库文件或所在目录不可写（权限不足）。请检查目录写权限后重试，现有数据库未被修改。数据库文件：{databasePath}。（{current.Message}）";
            }

            if (current is IOException)
            {
                return $"{operation}失败：数据库文件无法访问或所在磁盘不可写。请检查磁盘空间与目录权限后重试，现有数据库未被修改。数据库文件：{databasePath}。（{current.Message}）";
            }
        }

        return $"{operation}失败：数据库操作未完成，程序不会自动删除现有数据库。请查看日志获取详细信息。数据库文件：{databasePath}。（{exception.Message}）";
    }

    private static SqliteException? FindSqliteException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqliteException sqlite)
            {
                return sqlite;
            }
        }

        return null;
    }
}
