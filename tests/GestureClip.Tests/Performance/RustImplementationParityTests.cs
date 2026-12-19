using System.Diagnostics;
using System.Globalization;
using System.Text;
using GestureClip.Features.Clipboard;
using Xunit;
using Xunit.Abstractions;

namespace GestureClip.Tests.Performance;

public sealed class RustImplementationParityTests
{
    private const int DatasetSize = 20000;
    private const int Iterations = 5;
    private const int WarmupRounds = 2;
    private const int MeasuredRounds = 5;
    private static readonly string[] Keys = ["wx", "zfb", "nhsj", "hyjy", "qq", "abc"];
    private readonly ITestOutputHelper _output;

    public RustImplementationParityTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Rust_matches_original_results_and_is_faster()
    {
        var texts = BuildSearchDataset();
        VerifyResults(texts);

        var baseline = Measure(() =>
        {
            var total = 0;
            for (var iteration = 0; iteration < Iterations; iteration++)
            {
                total += Search(texts, LegacyPinyinMatcher.Matches);
            }
            return total;
        });
        var optimized = Measure(() =>
        {
            var total = 0;
            for (var iteration = 0; iteration < Iterations; iteration++)
            {
                total += Search(texts, PinyinInitialMatcher.Matches);
            }
            return total;
        });

        Assert.True(baseline.MedianMilliseconds > 0);
        Assert.True(optimized.MedianMilliseconds > 0);
        Assert.True(optimized.MedianMilliseconds < baseline.MedianMilliseconds);

        WriteMetric("pinyin_legacy_median_ms", baseline);
        WriteMetric("pinyin_rust_median_ms", optimized);
        WriteMetric("pinyin_speedup", new Measurement(
            baseline.MinMilliseconds / optimized.MinMilliseconds,
            baseline.MedianMilliseconds / optimized.MedianMilliseconds,
            baseline.MaxMilliseconds / optimized.MaxMilliseconds));
    }

    private static void VerifyResults(string[] texts)
    {
        foreach (var key in Keys)
        {
            foreach (var text in texts)
            {
                Assert.Equal(
                    LegacyPinyinMatcher.Matches(text, key),
                    PinyinInitialMatcher.Matches(text, key));
            }
        }
    }

    private static int Search(string[] texts, Func<string, string, bool> matcher)
    {
        var matches = 0;
        foreach (var key in Keys)
        {
            foreach (var text in texts)
            {
                if (matcher(text, key)) matches++;
            }
        }
        return matches;
    }

    private static string[] BuildSearchDataset()
    {
        var words = new[] { "微信", "支付宝", "你好世界", "会议纪要", "发送到微信", "群聊", "文件" };
        var texts = new string[DatasetSize];
        for (var index = 0; index < texts.Length; index++)
        {
            texts[index] = string.Concat(words[index % words.Length], " ", index);
        }
        return texts;
    }

    private static Measurement Measure(Func<int> operation)
    {
        for (var index = 0; index < WarmupRounds; index++) operation();
        var elapsed = new double[MeasuredRounds];
        for (var index = 0; index < elapsed.Length; index++)
        {
            var watch = Stopwatch.StartNew();
            operation();
            elapsed[index] = watch.Elapsed.TotalMilliseconds;
        }
        Array.Sort(elapsed);
        return new Measurement(elapsed[0], elapsed[elapsed.Length / 2], elapsed[^1]);
    }

    private void WriteMetric(string name, Measurement measurement)
    {
        _output.WriteLine($"BENCH {name} min={measurement.MinMilliseconds:F3} median={measurement.MedianMilliseconds:F3} max={measurement.MaxMilliseconds:F3}");
    }

    private readonly record struct Measurement(double MinMilliseconds, double MedianMilliseconds, double MaxMilliseconds);
}
