using System.IO;

namespace GestureClip.Infrastructure.Updates;

public static class ReleaseAssetDigest
{
    private const string Sha256Prefix = "sha256:";
    private const int Sha256HexLength = 64;

    public static string RequireSha256(string? digest, string assetName)
    {
        if (string.IsNullOrWhiteSpace(digest))
        {
            throw new InvalidDataException(
                $"更新包 {assetName} 缺少 GitHub 提供的 SHA-256 校验值，已拒绝自动安装。");
        }

        var trimmed = digest.Trim();
        if (!trimmed.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"更新包 {assetName} 的 SHA-256 摘要格式无效，已拒绝自动安装。");
        }

        var hexadecimal = trimmed[Sha256Prefix.Length..];
        if (hexadecimal.Length != Sha256HexLength || !hexadecimal.All(Uri.IsHexDigit))
        {
            throw new InvalidDataException(
                $"更新包 {assetName} 的 SHA-256 摘要格式无效，已拒绝自动安装。");
        }

        return hexadecimal.ToLowerInvariant();
    }
}
