using System.Globalization;

namespace GestureClip.Core.Macros;

public sealed record MacroLibraryEntry(
    string Path,
    string Name,
    DateTimeOffset CreatedAt,
    int EventCount = 0,
    TimeSpan Duration = default)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Name)
        ? $"录制 · {CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}"
        : Name.Trim();

    /// <summary>Short summary of recorded size and length shown next to the name.</summary>
    public string Details => EventCount == 0
        ? "无事件"
        : $"{EventCount} 项 · {Duration.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} 秒";

    public string Subtitle => $"录制于 {CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} · {Details}";
}
