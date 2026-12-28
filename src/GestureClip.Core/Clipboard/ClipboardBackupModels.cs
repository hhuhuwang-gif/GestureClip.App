namespace GestureClip.Core.Clipboard;

public sealed record ClipboardBackupDocument
{
    public int FormatVersion { get; init; } = 1;
    public DateTimeOffset ExportedAt { get; init; } = DateTimeOffset.UtcNow;
    public string AppVersion { get; init; } = "";
    public IReadOnlyList<ClipboardItem> Items { get; init; } = [];
}

public sealed record ClipboardImportResult(int Imported, int Skipped, int Total);

public sealed record ClipboardBackupFileInfo(string Path, string FileName, DateTimeOffset CreatedAt, long SizeBytes);

public sealed record ClipboardAutoBackupResult(bool Ran, string? Path, int Exported, int RemovedOld);
