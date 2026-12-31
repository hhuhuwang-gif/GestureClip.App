using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace GestureClip.Features.Clipboard;

/// <summary>
/// Lightweight pinyin-initial matcher: lets an ASCII keyword like "wx" match text
/// containing 「微信」. The generated Rust table preserves the previous zh-CN
/// collation resolutions; ASCII letters and digits pass through.
/// </summary>
public static class PinyinInitialMatcher
{
    private const int MaxScanChars = 2048;

    private static readonly ConcurrentDictionary<char, byte> InitialCache = new();

    /// <summary>True when the initial-letter sequence of <paramref name="text"/> contains <paramref name="initials"/>.</summary>
    public static unsafe bool Matches(string? text, string? initials)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(initials))
        {
            return false;
        }

        // The Rust side lowercases ASCII letters and ignores non-alphanumeric
        // characters, so passing the raw query avoids a per-call string allocation.
        fixed (char* textPointer = text)
        fixed (char* targetPointer = initials)
        {
            return NativeMethods.Matches(textPointer, text.Length, targetPointer, initials.Length) == 1;
        }
    }

    /// <summary>Initial sequence: CJK chars → pinyin initial, ASCII letters/digits → themselves (lowercase).</summary>
    public static unsafe string BuildInitialSequence(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return string.Empty;
        }

        fixed (char* textPointer = text)
        {
            var length = NativeMethods.InitialsLengthUnbounded(textPointer, text.Length);
            if (length == 0)
            {
                return string.Empty;
            }

            var buffer = new byte[length];
            fixed (byte* outputPointer = buffer)
            {
                var written = NativeMethods.InitialsUnbounded(
                    textPointer,
                    text.Length,
                    outputPointer,
                    buffer.Length);

                var initials = Encoding.ASCII.GetString(buffer, 0, written);
                return initials.Length <= MaxScanChars
                    ? initials
                    : initials[..MaxScanChars];
            }
        }
    }

    /// <summary>
    /// Writes the ASCII initial sequence into <paramref name="output"/> without allocating.
    /// Returns the number of bytes written; matches <see cref="BuildInitialSequence"/>.
    /// </summary>
    internal static unsafe int WriteInitials(string? text, Span<byte> output)
    {
        if (string.IsNullOrEmpty(text) || output.IsEmpty)
        {
            return 0;
        }

        fixed (char* textPointer = text)
        fixed (byte* outputPointer = output)
        {
            return NativeMethods.InitialsUnbounded(textPointer, text.Length, outputPointer, output.Length);
        }
    }

    /// <summary>
    /// Builds the persisted three-field initials string (preview, text, OCR) separated by U+0001.
    /// Empty fields are empty segments so the layout is stable. When the preview is a prefix of
    /// the full text its initials are already a prefix of the text initials, so the preview
    /// segment is left empty to keep the indexed value smaller without changing matches.
    /// </summary>
    public static string BuildCombinedInitials(string? previewText, string? textContent, string? ocrText)
    {
        var preview = previewText ?? string.Empty;
        var text = textContent ?? string.Empty;
        var previewInitials = text.StartsWith(preview, StringComparison.Ordinal)
            ? string.Empty
            : BuildInitialSequence(preview);
        return string.Concat(
            previewInitials,
            "\u0001",
            BuildInitialSequence(text),
            "\u0001",
            BuildInitialSequence(ocrText ?? string.Empty));
    }

    /// <summary>Pinyin initial for a CJK unified ideograph, or null when unknown.</summary>
    public static char? GetInitial(char character)
    {
        if (character is < '一' or > '鿿')
        {
            return null;
        }

        var initial = InitialCache.GetOrAdd(character, NativeMethods.Initial);
        return initial == 0 ? null : (char)initial;
    }

    internal static unsafe class NativeMethods
    {
        private const string LibraryName = "gestureclip_core";

        [DllImport(LibraryName, EntryPoint = "gc_pinyin_initials_len_unbounded", ExactSpelling = true)]
        internal static extern int InitialsLengthUnbounded(char* text, int textLength);

        [DllImport(LibraryName, EntryPoint = "gc_pinyin_initials_unbounded", ExactSpelling = true)]
        internal static extern int InitialsUnbounded(char* text, int textLength, byte* output, int outputLength);

        [DllImport(LibraryName, EntryPoint = "gc_pinyin_initial", ExactSpelling = true)]
        internal static extern byte Initial(char codeUnit);

        [DllImport(LibraryName, EntryPoint = "gc_pinyin_matches", ExactSpelling = true)]
        internal static extern byte Matches(char* text, int textLength, char* initials, int initialsLength);

        [DllImport(LibraryName, EntryPoint = "gc_pinyin_index_match", ExactSpelling = true)]
        internal static extern nuint IndexMatch(
            byte* data, nuint dataLength, int* starts, nuint entryCount,
            char* keyword, nuint keywordLength, int* output, nuint outputCapacity);
    }
}
