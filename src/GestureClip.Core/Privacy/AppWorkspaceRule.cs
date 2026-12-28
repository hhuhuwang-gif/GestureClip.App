namespace GestureClip.Core.Privacy;

/// <summary>
/// Clipboard workspace rule bound to a foreground process: optional filter and keyword applied when the overlay opens.
/// </summary>
public sealed record AppWorkspaceRule(
    string ProcessName,
    string Filter,
    string? Keyword = null,
    string? Note = null);
