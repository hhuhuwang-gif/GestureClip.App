using GestureClip.Core.Configuration;

namespace GestureClip.Core.Abstractions;

public interface IConfigMigrationService
{
    Task<ConfigPackageSummary> ExportAsync(string filePath, CancellationToken cancellationToken);

    Task<ConfigPackageSummary> InspectAsync(string filePath, CancellationToken cancellationToken);

    Task<ConfigImportResult> ImportAsync(string filePath, CancellationToken cancellationToken);
}
