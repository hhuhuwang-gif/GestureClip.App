using GestureClip.Features.Clipboard;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed class SensitiveContentDetectorTests
{
    [Theory]
    [InlineData("验证码 123456，请勿泄露")]
    [InlineData("sk-live-secret-token")]
    [InlineData("AKIAIOSFODNN7EXAMPLE")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz")]
    [InlineData("4111111111111111")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.signature")]
    [InlineData("github_pat_11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz")]
    [InlineData("xoxp-1234567890-1234567890123-abcdef")]
    [InlineData("AIzaSyD-EXAMPLEKEY1234567890abcdef")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIEowIBAAKCAQEA")]
    [InlineData("password: hunter2pass")]
    [InlineData("api_key=abc123456")]
    [InlineData("密码：mySecret123")]
    [InlineData("110101199003071234")]
    [InlineData("4012888888881881")]
    public void LooksSensitive_detects_basic_sensitive_text(string text)
    {
        var detector = new SensitiveContentDetector();

        Assert.True(detector.LooksSensitive(text));
    }

    [Fact]
    public void LooksSensitive_ignores_normal_text()
    {
        var detector = new SensitiveContentDetector();

        Assert.False(detector.LooksSensitive("normal clipboard note"));
        Assert.False(detector.LooksSensitive("123456"));
        Assert.False(detector.LooksSensitive("20260822"));
        // 16 digits failing the Luhn check and short numeric IDs must not be flagged as bank cards.
        Assert.False(detector.LooksSensitive("4111111111111112"));
        Assert.False(detector.LooksSensitive("11010119900307123"));
        Assert.False(detector.LooksSensitive("order 1101011990 total 120"));
    }

    [Fact]
    public void LooksSensitive_returns_false_for_null_or_whitespace_input()
    {
        var detector = new SensitiveContentDetector();

        Assert.False(detector.LooksSensitive(null!));
        Assert.False(detector.LooksSensitive(""));
        Assert.False(detector.LooksSensitive("   \t\r\n"));
    }

    [Fact]
    public void LooksSensitive_requires_both_private_key_markers()
    {
        var detector = new SensitiveContentDetector();

        Assert.False(detector.LooksSensitive("-----BEGIN CERTIFICATE-----"));
        Assert.False(detector.LooksSensitive("PRIVATE KEY"));
        Assert.True(detector.LooksSensitive("-----BEGIN PRIVATE KEY-----"));
    }
}
