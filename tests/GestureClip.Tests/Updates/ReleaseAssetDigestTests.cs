using System.Security.Cryptography;
using GestureClip.Infrastructure.Updates;
using Xunit;

namespace GestureClip.Tests.Updates;

public sealed class ReleaseAssetDigestTests
{
    private static readonly string ValidHash = Convert.ToHexString(SHA256.HashData("release"u8)).ToLowerInvariant();

    [Fact]
    public void RequireSha256_accepts_github_sha256_digest()
    {
        var digest = ReleaseAssetDigest.RequireSha256(
            "sha256:" + ValidHash.ToUpperInvariant(),
            "GestureClip.zip");

        Assert.Equal(ValidHash, digest);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("md5:1234")]
    [InlineData("sha256:not-hex")]
    [InlineData("sha256:abcd")]
    public void RequireSha256_rejects_missing_or_invalid_digest(string? digest)
    {
        var exception = Assert.Throws<InvalidDataException>(() =>
            ReleaseAssetDigest.RequireSha256(digest, "GestureClip.zip"));

        Assert.Contains("GestureClip.zip", exception.Message);
        Assert.Contains("已拒绝自动安装", exception.Message);
    }
}
