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

        var target = initials.Trim().ToLowerInvariant();
        if (target.Length == 0)
        {
            return false;
        }

        fixed (char* textPointer = text)
        fixed (char* targetPointer = target)
        {
            return NativeMethods.Matches(textPointer, text.Length, targetPointer, target.Length) == 1;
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

    private static unsafe class NativeMethods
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
    }
}
