using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Gestures;

namespace GestureClip.Features.Gestures;

public sealed partial class DirectionGestureRecognizer : IMouseGestureRecognizer
{
    private const int StackPointCapacity = 128;
    private const int MaxPatternSegments = 8;
    private static readonly ConcurrentDictionary<ulong, string> PatternCache = new();

    public unsafe GestureResult Recognize(IReadOnlyList<GesturePoint> points, GestureOptions options)
    {
        if (points.Count == 0 || points.Count < options.MinGesturePoints)
        {
            return GestureResult.Invalid();
        }

        var count = points.Count;
        Span<NativeGesturePoint> nativePoints = count <= StackPointCapacity
            ? stackalloc NativeGesturePoint[count]
            : new NativeGesturePoint[count];
        Span<byte> patternBuffer = count <= StackPointCapacity
            ? stackalloc byte[count]
            : new byte[count];

        if (points is GesturePoint[] array)
        {
            for (var index = 0; index < count; index++)
            {
                var point = array[index];
                nativePoints[index] = new NativeGesturePoint
                {
                    X = point.X,
                    Y = point.Y,
                    TimeTicks = point.Time.UtcTicks
                };
            }
        }
        else
        {
            for (var index = 0; index < count; index++)
            {
                var point = points[index];
                nativePoints[index] = new NativeGesturePoint
                {
                    X = point.X,
                    Y = point.Y,
                    TimeTicks = point.Time.UtcTicks
                };
            }
        }

        fixed (NativeGesturePoint* pointsPointer = nativePoints)
        fixed (byte* patternPointer = patternBuffer)
        {
            byte isValid = 0;
            var length = (int)NativeMethods.RecognizeGesture(
                pointsPointer, (nuint)count,
                options.TriggerThreshold, options.SegmentThreshold,
                options.MaxDurationMs, options.MinGesturePoints,
                patternPointer, (nuint)patternBuffer.Length, &isValid);

            if (length == 0)
            {
                return GestureResult.Invalid();
            }

            var pattern = ResolvePattern(patternBuffer[..length]);
            return new GestureResult(pattern, isValid == 1);
        }
    }

    private static string ResolvePattern(ReadOnlySpan<byte> pattern)
    {
        if (pattern.IsEmpty)
        {
            return string.Empty;
        }

        if (pattern.Length == 1)
        {
            return pattern[0] switch
            {
                (byte)'<' => "<",
                (byte)'>' => ">",
                (byte)'L' => "L",
                (byte)'R' => "R",
                (byte)'U' => "U",
                (byte)'D' => "D",
                _ => Encoding.ASCII.GetString(pattern)
            };
        }

        if (pattern.Length <= MaxPatternSegments)
        {
            ulong key = (ulong)pattern.Length;
            var shift = 4;
            foreach (var value in pattern)
            {
                key |= (ulong)(value & 0x3F) << shift;
                shift += 6;
            }
            if (PatternCache.TryGetValue(key, out var cached))
            {
                return cached;
            }
            var created = Encoding.ASCII.GetString(pattern);
            return PatternCache.GetOrAdd(key, created);
        }

        return Encoding.ASCII.GetString(pattern);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeGesturePoint
    {
        public int X;
        public int Y;
        public long TimeTicks;
    }

    private static unsafe partial class NativeMethods
    {
        private const string LibraryName = "gestureclip_core";

        [LibraryImport(LibraryName, EntryPoint = "gc_recognize_gesture")]
        internal static partial nuint RecognizeGesture(
            NativeGesturePoint* points, nuint pointCount,
            int triggerThreshold, int segmentThreshold,
            int maxDurationMs, int minGesturePoints,
            byte* pattern, nuint patternCapacity, byte* isValid);
    }
}
