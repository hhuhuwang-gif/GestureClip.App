namespace GestureClip.Core.Abstractions;

public interface ISettingsService
{
    T Get<T>(string key, T defaultValue);

    Task SetAsync<T>(string key, T value, CancellationToken cancellationToken);

    /// <summary>Returns every stored setting as raw serialized values (for config migration).</summary>
    Task<IReadOnlyDictionary<string, string>> GetAllRawAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
    }

    /// <summary>Replaces all settings with the supplied raw serialized values.</summary>
    Task ReplaceAllRawAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
