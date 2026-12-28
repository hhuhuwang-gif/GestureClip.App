using System.Text.RegularExpressions;
using GestureClip.Core.Abstractions;

namespace GestureClip.Features.Clipboard;

public sealed partial class SensitiveContentDetector : ISensitiveContentDetector
{
    public bool LooksSensitive(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();

        if (VerificationCodeRegex().IsMatch(trimmed))
        {
            return true;
        }

        if (trimmed.Contains("sk-", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("AKIA", StringComparison.Ordinal) ||
            trimmed.Contains("ghp_", StringComparison.Ordinal) ||
            trimmed.Contains("github_pat_", StringComparison.Ordinal) ||
            trimmed.Contains("xoxb-", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("xoxp-", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("AIza", StringComparison.Ordinal) ||
            (trimmed.Contains("-----BEGIN", StringComparison.Ordinal) &&
             trimmed.Contains("PRIVATE KEY", StringComparison.Ordinal)))
        {
            return true;
        }

        if (PasswordAssignmentRegex().IsMatch(trimmed))
        {
            return true;
        }

        if (ChineseIdCardRegex().IsMatch(trimmed))
        {
            return true;
        }

        if (JwtLikeRegex().IsMatch(trimmed))
        {
            return true;
        }

        foreach (Match match in BankCardLikeRegex().Matches(trimmed))
        {
            if (PassesLuhn(match.Value))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PassesLuhn(string digits)
    {
        var sum = 0;
        var doubleDigit = false;
        for (var index = digits.Length - 1; index >= 0; index--)
        {
            var value = digits[index] - '0';
            if (doubleDigit)
            {
                value *= 2;
                if (value > 9)
                {
                    value -= 9;
                }
            }

            sum += value;
            doubleDigit = !doubleDigit;
        }

        return sum % 10 == 0;
    }

    // Do not blanket-classify every 4-8 digit clipboard value as an OTP. Years, prices,
    // document ids and table cells are common clipboard content. Require nearby OTP context;
    // password/login windows are still protected by ISensitiveCaptureGate.
    [GeneratedRegex(
        @"(?ix)(?:(?:验证码|校验码|动态码|一次性密码|otp|verification\s*code|security\s*code|passcode)\D{0,16}\d{4,8}\b|\b\d{4,8}\D{0,24}(?:验证码|校验码|otp|verification\s*code|security\s*code|passcode))")]
    private static partial Regex VerificationCodeRegex();

    [GeneratedRegex(@"\b\d{13,19}\b")]
    private static partial Regex BankCardLikeRegex();

    [GeneratedRegex(@"(?ix)(?:password|passwd|pwd|secret|api[_-]?key|access[_-]?token|auth[_-]?token|密码|密钥|口令)\s*[:=：]\s*\S{4,}")]
    private static partial Regex PasswordAssignmentRegex();

    [GeneratedRegex(@"(?<![0-9A-Za-z])[1-9]\d{5}(?:19|20)\d{2}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])\d{3}[0-9Xx](?![0-9A-Za-z])")]
    private static partial Regex ChineseIdCardRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$")]
    private static partial Regex JwtLikeRegex();
}
