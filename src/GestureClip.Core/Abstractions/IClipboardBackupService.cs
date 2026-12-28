using GestureClip.Core.Clipboard;

namespace GestureClip.Core.Abstractions;

public interface IClipboardBackupService
{
    string BackupDirectory { get; }

    Task<string> ExportAsync(string filePath, CancellationToken cancellationToken);

    Task<ClipboardImportResult> ImportAsync(string filePath, CancellationToken cancellationToken);

    Task<ClipboardAutoBackupResult> RunAutoBackupIfDueAsync(CancellationToken cancellationToken);

    IReadOnlyList<ClipboardBackupFileInfo> ListBackups();
}
