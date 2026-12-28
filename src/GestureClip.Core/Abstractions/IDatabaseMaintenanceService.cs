using GestureClip.Core.Maintenance;

namespace GestureClip.Core.Abstractions;

public interface IDatabaseMaintenanceService
{
    Task<DatabaseMaintenanceSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);

    Task<DatabaseMaintenanceResult> CheckpointAsync(CancellationToken cancellationToken);

    Task<DatabaseMaintenanceResult> VacuumAsync(CancellationToken cancellationToken);
}
