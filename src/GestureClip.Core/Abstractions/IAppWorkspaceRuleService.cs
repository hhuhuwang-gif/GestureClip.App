using GestureClip.Core.Privacy;

namespace GestureClip.Core.Abstractions;

public interface IAppWorkspaceRuleService
{
    Task<IReadOnlyList<AppWorkspaceRule>> GetAllAsync(CancellationToken cancellationToken = default);

    Task SetAsync(
        string processName,
        string filter,
        string? keyword = null,
        string? note = null,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string processName, CancellationToken cancellationToken = default);

    /// <summary>Returns null when no workspace rule is configured for the process.</summary>
    AppWorkspaceRule? TryGetRule(string? processName);

    Task RefreshAsync(CancellationToken cancellationToken = default);
}
