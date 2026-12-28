namespace GestureClip.Core.Maintenance;

public sealed record DatabaseMaintenanceSnapshot(
    string DatabasePath,
    long DatabaseBytes,
    long WalBytes,
    long PageCount,
    long PageSize,
    long FreelistCount,
    long FreeBytes,
    int ClipboardItemCount);

public sealed record DatabaseMaintenanceResult(
    string Operation,
    long BeforeBytes,
    long AfterBytes,
    long ReclaimedBytes,
    int Busy,
    int LogPages,
    int CheckpointedPages,
    string Message);
