using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using GestureClip.Core.Abstractions;

namespace GestureClip.Features.Clipboard;

public sealed class ClipboardHashService : IClipboardHashService
{
    private const int StackBufferThreshold = 1024;
    private const string LowerHexDigits = "0123456789abcdef";

    public string ComputeHash(string text)
    {
        return ComputeSha256(text);
    }

    public string ComputePlainTextHash(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Trim();

        return ComputeSha256(normalized);
    }

    private static string ComputeSha256(string value)
    {
        var maxBytes = Encoding.UTF8.GetMaxByteCount(value.Length);
        byte[]? rented = null;
        Span<byte> buffer = maxBytes <= StackBufferThreshold
            ? stackalloc byte[maxBytes]
            : (rented = ArrayPool<byte>.Shared.Rent(maxBytes));
        try
        {
            var byteCount = Encoding.UTF8.GetBytes(value, buffer);
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(buffer[..byteCount], hash);
            return FormatHash(hash);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    private static string FormatHash(ReadOnlySpan<byte> hash)
    {
        Span<char> chars = stackalloc char[hash.Length * 2];
        for (var index = 0; index < hash.Length; index++)
        {
            var value = hash[index];
            chars[index * 2] = LowerHexDigits[value >> 4];
            chars[index * 2 + 1] = LowerHexDigits[value & 0x0F];
        }
        return new string(chars);
    }
}
