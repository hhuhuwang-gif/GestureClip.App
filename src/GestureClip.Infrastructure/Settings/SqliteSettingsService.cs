using System.Text.Json;
using Dapper;
using GestureClip.Core.Abstractions;
using GestureClip.Infrastructure.Database;

namespace GestureClip.Infrastructure.Settings;

public sealed class SqliteSettingsService : ISettingsService
{
    private readonly ISqliteConnectionFactory _connectionFactory;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, string?> _cache = [];
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SqliteSettingsService(ISqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public T Get<T>(string key, T defaultValue)
    {
        if (TryGetCached(key, out var cachedValue))
        {
            return Deserialize(cachedValue, defaultValue);
        }

        using var connection = _connectionFactory.OpenConnectionAsync(CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        var value = connection.ExecuteScalar<string?>(
            "SELECT Value FROM Settings WHERE Key = @Key;",
            new { Key = key });

        lock (_cacheLock)
        {
            _cache[key] = value;
        }

        return Deserialize(value, defaultValue);
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken cancellationToken)
    {
        var serialized = JsonSerializer.Serialize(value);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var write = new SettingWrite(key, serialized, typeof(T).Name);
            await Task.Run(() => PersistAsync(write, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task PersistAsync(SettingWrite write, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(
            """
INSERT INTO Settings (Key, Value, ValueType, UpdatedAt)
VALUES (@Key, @Value, @ValueType, @UpdatedAt)
ON CONFLICT(Key) DO UPDATE SET
    Value = excluded.Value,
    ValueType = excluded.ValueType,
    UpdatedAt = excluded.UpdatedAt;
""",
            new
            {
                Key = write.Key,
                Value = write.Serialized,
                ValueType = write.ValueType,
                UpdatedAt = DateTimeOffset.UtcNow.ToString("O")
            });

        lock (_cacheLock)
        {
            _cache[write.Key] = write.Serialized;
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAllRawAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string Key, string? Value)>(
            "SELECT Key, Value FROM Settings;");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in rows)
        {
            if (value is not null)
            {
                result[key] = value;
            }
        }

        return result;
    }

    public async Task ReplaceAllRawAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await Task.Run(() => ReplaceAllRawCoreAsync(values, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReplaceAllRawCoreAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            await connection.ExecuteAsync("DELETE FROM Settings;", transaction: transaction);
            var now = DateTimeOffset.UtcNow.ToString("O");
            foreach (var (key, value) in values)
            {
                await connection.ExecuteAsync(
                    """
INSERT INTO Settings (Key, Value, ValueType, UpdatedAt)
VALUES (@Key, @Value, @ValueType, @UpdatedAt);
""",
                    new { Key = key, Value = value, ValueType = "json", UpdatedAt = now },
                    transaction);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        lock (_cacheLock)
        {
            _cache.Clear();
            foreach (var (key, value) in values)
            {
                _cache[key] = value;
            }
        }
    }

    private sealed record SettingWrite(string Key, string Serialized, string ValueType);

    private bool TryGetCached(string key, out string? value)
    {
        lock (_cacheLock)
        {
            return _cache.TryGetValue(key, out value);
        }
    }

    private static T Deserialize<T>(string? value, T defaultValue)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(value) ?? defaultValue;
        }
        catch (JsonException)
        {
            return defaultValue;
        }
    }
}
