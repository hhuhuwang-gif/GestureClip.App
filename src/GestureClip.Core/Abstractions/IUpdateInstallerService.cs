using GestureClip.Core.Updates;

namespace GestureClip.Core.Abstractions;

public interface IUpdateInstallerService
{
    bool HasPreparedUpdate { get; }

    string? PreparedVersion { get; }

    /// <summary>
    /// Checks the latest release, downloads and verifies a package in the background.
    /// Returns true when a newer package is ready to apply.
    /// </summary>
    Task<bool> PrepareUpdateAsync(CancellationToken cancellationToken = default);

    /// <summary>Launches the prepared update package. Returns true when the installer was started.</summary>
    Task<bool> ApplyPreparedUpdateAsync(CancellationToken cancellationToken = default);

    Task StartCoverUpdateAsync(CancellationToken cancellationToken = default);
}
