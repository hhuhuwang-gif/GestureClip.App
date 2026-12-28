using System.Diagnostics;
using GestureClip.Core.Clipboard;
using GestureClip.Features.Clipboard;
using Xunit;
using Xunit.Abstractions;

namespace GestureClip.Tests.Clipboard;

public sealed class PinyinSearchIndexTests
{
    private const int DatasetSize = 20000;
    private static readonly string[] Keys = ["wx", "zfb", "nhsj", "hyjy", "qq", "abc", "W-X!", "A1"];
    private readonly ITestOutputHelper _output;

    public PinyinSearchIndexTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Index_matches_matcher_across_mixed_entries()
    {
        var entries = new List<ClipboardSearchEntry>
        {
            new(Guid.NewGuid(), true, "微信", "微信", null),
            new(Guid.NewGuid(), true, null, "发送到微信 group", "付款二维码"),
            new(Guid.NewGuid(), false, null, null, null),
            new(Guid.NewGuid(), true, "支付宝", "支付宝", "abc123"),
            new(Guid.NewGuid(), true, "你好世界", "", "会议纪要")
        };
        for (var index = 0; index < 300; index++)
        {
            var words = (index % 5) switch
            {
                0 => "微信 " + index,
                1 => "支付宝 " + index,
                2 => "你好世界 " + index,
                3 => "发送到微信 " + index,
                _ => "会议纪要 " + index
            };
            entries.Add(new(Guid.NewGuid(), true, words, words, index % 7 == 0 ? "群聊" : null));
        }

        var searchIndex = PinyinSearchIndex.Build(entries);
        var buffer = new int[entries.Count];
        foreach (var key in Keys)
        {
            var expectedIndices = new List<int>();
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                var expected = PinyinInitialMatcher.Matches(entry.PreviewText, key) ||
                    PinyinInitialMatcher.Matches(entry.TextContent, key) ||
                    PinyinInitialMatcher.Matches(entry.OcrText, key);
                Assert.Equal(expected, searchIndex.Matches(index, key));
                if (expected) expectedIndices.Add(index);
            }

            var written = searchIndex.FindMatches(key, buffer);
            Assert.Equal(expectedIndices, buffer.AsSpan(0, written).ToArray());
        }
    }

    [Fact]
    public void Index_handles_null_empty_and_out_of_range()
    {
        var entries = new[]
        {
            new ClipboardSearchEntry(Guid.NewGuid(), true, null, null, null),
            new ClipboardSearchEntry(Guid.NewGuid(), true, "", "", "")
        };
        var index = PinyinSearchIndex.Build(entries);
        Assert.False(index.Matches(0, "wx"));
        Assert.False(index.Matches(1, "wx"));
        Assert.False(index.Matches(1, ""));
        Assert.False(index.Matches(1, "  "));
        Assert.False(index.Matches(-1, "wx"));
        Assert.False(index.Matches(2, "wx"));
    }

    [Fact]
    public void Index_search_is_faster_than_per_item_matcher_scan()
    {
        var entries = BuildEntries();
        var index = PinyinSearchIndex.Build(entries);

        var matcher = Measure(() => CountMatches(entries, static (entry, key) =>
            PinyinInitialMatcher.Matches(entry.PreviewText, key) ||
            PinyinInitialMatcher.Matches(entry.TextContent, key) ||
            PinyinInitialMatcher.Matches(entry.OcrText, key)));
        var indexed = Measure(() => CountIndexMatches(entries, index));
        var nativeBuffer = new int[entries.Length];
        var native = Measure(() => CountNativeMatches(index, nativeBuffer));
        var build = Measure(() => PinyinSearchIndex.Build(entries));

        Assert.Equal(matcher.Results, indexed.Results);
        Assert.Equal(matcher.Results, LastNativeMatches);
        Assert.True(matcher.Results > 0);
        Assert.True(native.MinMilliseconds < matcher.MinMilliseconds);
        Assert.True(native.MinMilliseconds < indexed.MinMilliseconds);
        _output.WriteLine($"BENCH pinyin_index_build_ms min={build.MinMilliseconds:F3} median={build.MedianMilliseconds:F3}");
        _output.WriteLine($"BENCH pinyin_matcher_scan_ms min={matcher.MinMilliseconds:F3} median={matcher.MedianMilliseconds:F3}");
        _output.WriteLine($"BENCH pinyin_index_scan_ms min={indexed.MinMilliseconds:F3} median={indexed.MedianMilliseconds:F3}");
        _output.WriteLine($"BENCH pinyin_index_native_scan_ms min={native.MinMilliseconds:F3} median={native.MedianMilliseconds:F3}");
        _output.WriteLine($"BENCH pinyin_index_speedup median={matcher.MedianMilliseconds / indexed.MedianMilliseconds:F2}");
        _output.WriteLine($"BENCH pinyin_native_speedup median={matcher.MedianMilliseconds / native.MedianMilliseconds:F2}");
    }

    private static ClipboardSearchEntry[] BuildEntries()
    {
        var words = new[] { "微信", "支付宝", "你好世界", "会议纪要", "发送到微信", "群聊", "文件" };
        var entries = new ClipboardSearchEntry[DatasetSize];
        for (var index = 0; index < entries.Length; index++)
        {
            var text = string.Concat(words[index % words.Length], " ", index);
            entries[index] = new ClipboardSearchEntry(Guid.Empty, true, text, text, null);
        }
        return entries;
    }

    private static int CountMatches(
        IReadOnlyList<ClipboardSearchEntry> entries, Func<ClipboardSearchEntry, string, bool> matcher)
    {
        var matches = 0;
        foreach (var key in Keys)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                if (matcher(entries[index], key)) matches++;
            }
        }
        return matches;
    }

    private int CountNativeMatches(PinyinSearchIndex index, int[] buffer)
    {
        var matches = 0;
        foreach (var key in Keys)
        {
            matches += index.FindMatches(key, buffer);
        }
        LastNativeMatches = matches;
        return matches;
    }

    private int LastNativeMatches { get; set; }

    private static int CountIndexMatches(IReadOnlyList<ClipboardSearchEntry> entries, PinyinSearchIndex index)
    {
        var matches = 0;
        foreach (var key in Keys)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                if (index.Matches(i, key)) matches++;
            }
        }
        return matches;
    }

    private static Measurement Measure(Func<int> operation)
    {
        for (var i = 0; i < 2; i++) operation();
        var elapsed = new double[7];
        int results = 0;
        for (var i = 0; i < elapsed.Length; i++)
        {
            var watch = Stopwatch.StartNew();
            results = operation();
            elapsed[i] = watch.Elapsed.TotalMilliseconds;
        }
        Array.Sort(elapsed);
        return new Measurement(results, elapsed[0], elapsed[elapsed.Length / 2]);
    }

    private static Measurement Measure(Action operation)
    {
        for (var i = 0; i < 2; i++) operation();
        var elapsed = new double[7];
        for (var i = 0; i < elapsed.Length; i++)
        {
            var watch = Stopwatch.StartNew();
            operation();
            elapsed[i] = watch.Elapsed.TotalMilliseconds;
        }
        Array.Sort(elapsed);
        return new Measurement(0, elapsed[0], elapsed[elapsed.Length / 2]);
    }

    private readonly record struct Measurement(int Results, double MinMilliseconds, double MedianMilliseconds);
}
