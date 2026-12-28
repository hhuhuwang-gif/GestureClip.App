namespace GestureClip.Core.Privacy;

public static class DefaultPrivacyBlacklist
{
    public static readonly string[] ProcessNames =
    [
        "1Password.exe",
        "Bitwarden.exe",
        "KeePass.exe",
        "KeePassXC.exe",
        "LastPass.exe",
        "Enpass.exe",
        "Dashlane.exe",
        "Authenticator.exe",
        "Authy Desktop.exe",
        "RoboForm.exe",
        "NordPass.exe",
        "ProtonPass.exe"
    ];

    public static bool IsPasswordManagerProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        var normalized = processName.Trim();
        if (!normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            normalized += ".exe";
        }

        foreach (var name in ProcessNames)
        {
            if (name.Equals(normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool LooksLikeSensitiveTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        var t = title.Trim();
        return t.Contains("密码", StringComparison.Ordinal) ||
               t.Contains("口令", StringComparison.Ordinal) ||
               t.Contains("验证码登录", StringComparison.Ordinal) ||
               t.Contains("password", StringComparison.OrdinalIgnoreCase) ||
               t.Contains("passcode", StringComparison.OrdinalIgnoreCase) ||
               t.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
               t.Contains("log in", StringComparison.OrdinalIgnoreCase) ||
               t.Contains("login", StringComparison.OrdinalIgnoreCase) &&
               (t.Contains("bank", StringComparison.OrdinalIgnoreCase) ||
                t.Contains("wallet", StringComparison.OrdinalIgnoreCase) ||
                t.Contains("secure", StringComparison.OrdinalIgnoreCase));
    }
}
