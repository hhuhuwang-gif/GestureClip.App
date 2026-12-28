using GestureClip.Core.Clipboard;

namespace GestureClip.Features.Clipboard;

/// <summary>
/// Packed, immutable pinyin-initial index for a clipboard search pool.
/// Initials are computed once per entry and stored as one byte buffer plus offsets,
/// so repeated searches avoid per-item native calls, string allocations and object overhead.
/// </summary>
public sealed class PinyinSearchIndex
{
    private const int MaxInitialsPerField = 2048;
    private const int MaxTargetLength = 64;
    private const byte Separator = 0;

    private readonly byte[] _data;
    private readonly int[] _starts;

    private PinyinSearchIndex(byte[] data, int[] starts)
    {
        _data = data;
        _starts = starts;
    }

    public int Count => _starts.Length - 1;

    /// <summary>Number of packed initials bytes currently held by the index.</summary>
    public int DataLength => _data.Length;

    public static PinyinSearchIndex Build(IReadOnlyList<ClipboardSearchEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var starts = new int[entries.Count + 1];
        var data = new byte[Math.Max(16, entries.Count * 24)];
        var length = 0;
        Span<byte> scratch = stackalloc byte[MaxInitialsPerField];

        for (var index = 0; index < entries.Count; index++)
        {
            starts[index] = length;
            var entry = entries[index];
            if (!TryAppendPersisted(entry.PinyinInitials, ref data, ref length))
            {
                AppendField(entry.PreviewText, scratch, ref data, ref length);
                AppendField(entry.TextContent, scratch, ref data, ref length);
                AppendField(entry.OcrText, scratch, ref data, ref length);
            }
        }

        starts[entries.Count] = length;
        return new PinyinSearchIndex(data[..length], starts);
    }

    /// <summary>
    /// Scans the whole packed index in Rust and writes matching entry indices into
    /// <paramref name="results"/>. Returns the number of written indices.
    /// </summary>
    public unsafe int FindMatches(string? keyword, Span<int> results)
    {
        if (Count == 0 || results.IsEmpty || string.IsNullOrEmpty(keyword))
        {
            return 0;
        }

        fixed (byte* dataPointer = _data)
        fixed (int* startsPointer = _starts)
        fixed (char* keywordPointer = keyword)
        fixed (int* outputPointer = results)
        {
            return (int)PinyinInitialMatcher.NativeMethods.IndexMatch(
                dataPointer, (nuint)_data.Length,
                startsPointer, (nuint)Count,
                keywordPointer, (nuint)keyword.Length,
                outputPointer, (nuint)results.Length);
        }
    }

    public bool Matches(int index, string? keyword)
    {
        if ((uint)index >= (uint)Count || string.IsNullOrEmpty(keyword))
        {
            return false;
        }

        Span<byte> target = stackalloc byte[MaxTargetLength];
        var targetLength = NormalizeTarget(keyword, target);
        if (targetLength == 0)
        {
            return false;
        }

        return _data.AsSpan(_starts[index], _starts[index + 1] - _starts[index])
            .IndexOf(target[..targetLength]) >= 0;
    }

    private static bool TryAppendPersisted(string? combined, ref byte[] data, ref int length)
    {
        if (string.IsNullOrEmpty(combined))
        {
            return false;
        }

        var first = combined.IndexOf('\u0001');
        if (first < 0)
        {
            return false;
        }

        var second = combined.IndexOf('\u0001', first + 1);
        if (second < 0)
        {
            return false;
        }

        AppendAscii(combined.AsSpan(0, first), ref data, ref length);
        AppendAscii(combined.AsSpan(first + 1, second - first - 1), ref data, ref length);
        AppendAscii(combined.AsSpan(second + 1), ref data, ref length);
        return true;
    }

    private static void AppendAscii(ReadOnlySpan<char> initials, ref byte[] data, ref int length)
    {
        var count = Math.Min(initials.Length, MaxInitialsPerField);
        var required = length + count + 1;
        if (required > data.Length)
        {
            Grow(ref data, required);
        }

        for (var index = 0; index < count; index++)
        {
            var character = initials[index];
            data[length++] = character <= 0x7F ? (byte)character : (byte)0;
        }

        data[length++] = Separator;
    }

    private static void AppendField(
        string? text, Span<byte> scratch, ref byte[] data, ref int length)
    {
        var written = PinyinInitialMatcher.WriteInitials(text, scratch);
        var required = length + written + 1;
        if (required > data.Length)
        {
            Grow(ref data, required);
        }

        scratch[..written].CopyTo(data.AsSpan(length, written));
        length += written;
        data[length++] = Separator;
    }

    private static void Grow(ref byte[] data, int required)
    {
        var capacity = Math.Max(required, data.Length * 2);
        var next = new byte[capacity];
        data.AsSpan().CopyTo(next);
        data = next;
    }

    private static int NormalizeTarget(string keyword, Span<byte> target)
    {
        var written = 0;
        foreach (var character in keyword)
        {
            if (character > 0x7F || !char.IsAsciiLetterOrDigit(character))
            {
                continue;
            }

            if (written == target.Length)
            {
                break;
            }

            target[written++] = (byte)(character <= 'Z' ? character + 32 : character);
        }

        return written;
    }
}
