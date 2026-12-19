using System.Diagnostics;
using System.Text;
using GestureClip.Core.Gestures;
using GestureClip.Features.Clipboard;
using GestureClip.Features.Gestures;
using Xunit;
using Xunit.Abstractions;

namespace GestureClip.Tests.Performance;

public sealed class RustMigrationBaselineTests
{
    private const int DatasetSize = 20000;
    private const int WarmupRounds = 2;
    private const int MeasuredRounds = 5;
    private const int SampleSize = 32;
    private const int GestureIterations = 20000;

    private static readonly GestureOptions GestureOptions = new(20, 12, 2000, 3);
    private readonly ITestOutputHelper _output;

    public RustMigrationBaselineTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Record_candidate_hot_path_baseline()
    {
        var texts = BuildSearchDataset();
        var keys = new[] { "wx", "zfb", "nhsj", "hyjy", "qq", "abc" };
        var pinyin = Measure(() =>
        {
            var matches = 0;
            foreach (var key in keys)
            {
                foreach (var text in texts)
                {
                    if (PinyinInitialMatcher.Matches(text, key)) matches++;
                }
            }
            return matches;
        });
        Assert.True(pinyin.MedianMilliseconds > 0);

        var samples = BuildHashSamples();
        var hash = new ClipboardHashService();
        var hashing = Measure(() =>
        {
            var length = 0;
            foreach (var sample in samples)
            {
                length += hash.ComputeHash(sample).Length;
                length += hash.ComputePlainTextHash(sample).Length;
            }
            return length;
        });
        Assert.True(hashing.MedianMilliseconds > 0);

        var points = BuildChevronStroke();
        var recognizer = new DirectionGestureRecognizer();
        var gestures = Measure(() =>
        {
            var valid = 0;
            for (var index = 0; index < GestureIterations; index++)
            {
                if (recognizer.Recognize(points, GestureOptions).IsValid) valid++;
            }
            return valid;
        });
        Assert.True(gestures.MedianMilliseconds > 0);

        _output.WriteLine("BENCH dataset");
        WriteMetric("pinyin_search_full_scan_ms", pinyin);
        WriteMetric("clipboard_hash_ms", hashing);
        WriteMetric("gesture_recognition_ms", gestures);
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

    private static string[] BuildHashSamples()
    {
        var samples = new string[SampleSize];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = new string('x', 4096) + index;
        }
        return samples;
    }

    private static GesturePoint[] BuildChevronStroke()
    {
        return Enumerable.Range(0, 41)
            .Select(index =>
            {
                var y = index * 4;
                var x = Math.Abs(y - 80) + 40 + (index % 3 - 1) * 2;
                return new GesturePoint(x, y, DateTimeOffset.UnixEpoch.AddMilliseconds(index * 10));
            })
            .ToArray();
    }

    private static Measurement Measure<T>(Func<T> operation)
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



