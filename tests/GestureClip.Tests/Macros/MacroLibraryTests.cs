using System.Text;
using GestureClip.Core.Macros;
using GestureClip.Infrastructure.Macros;
using GestureClip.Infrastructure.Paths;
using Xunit;

namespace GestureClip.Tests.Macros;

public sealed class MacroLibraryTests
{
    private const int LargeEventCount = 100_000;
    private const int LongNameCharacterCount = 20_000;
    private static readonly DateTimeOffset RecordingTime = new(2026, 11, 17, 10, 23, 34, TimeSpan.FromHours(8));

    [Fact]
    public async Task Existing_files_display_the_recording_name_without_changing_the_file_path()
    {
        var store = CreateStore();
        var path = await store.SaveAsync(new RecordedMacro { Name = "  每日报表录制  ", CreatedAt = RecordingTime });
        var entry = Assert.Single(await store.ListEntriesAsync());
        Assert.Equal("每日报表录制", entry.DisplayName);
        Assert.Equal(path, entry.Path);
        Assert.True(File.Exists(path));
        Assert.Equal("  每日报表录制  ", (await store.LoadAsync(path)).Name);
    }

    [Fact]
    public async Task Library_metadata_reports_event_count_and_duration_without_hiding_messages()
    {
        var store = CreateStore();
        await store.SaveAsync(new RecordedMacro
        {
            Name = "报表导出",
            CreatedAt = RecordingTime,
            Events =
            [
                new MacroEvent { Kind = MacroEventKind.Move, X = 1, Y = 2, OffsetTicks = 0 },
                new MacroEvent { Kind = MacroEventKind.LeftDown, OffsetTicks = 5_000_000 },
                new MacroEvent { Kind = MacroEventKind.LeftUp, OffsetTicks = 15_000_000 }
            ]
        });
        await store.SaveAsync(new RecordedMacro { Name = "空录制", CreatedAt = RecordingTime });

        var entries = await store.ListEntriesAsync();
        var recorded = entries.Single(entry => entry.DisplayName == "报表导出");
        Assert.Equal(3, recorded.EventCount);
        Assert.Equal(TimeSpan.FromSeconds(1.5), recorded.Duration);
        Assert.Equal("3 项 · 1.5 秒", recorded.Details);
        Assert.Equal("录制于 2026-11-17 10:23:34 · 3 项 · 1.5 秒", recorded.Subtitle);

        var empty = entries.Single(entry => entry.DisplayName == "空录制");
        Assert.Equal(0, empty.EventCount);
        Assert.Equal("无事件", empty.Details);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Unnamed_recordings_use_their_saved_time_instead_of_guid(string name)
    {
        var store = CreateStore();
        await store.SaveAsync(new RecordedMacro { Name = name, CreatedAt = RecordingTime });
        var entry = Assert.Single(await store.ListEntriesAsync());
        Assert.Equal("录制 · 2026-11-17 10:23:34", entry.DisplayName);
        Assert.Equal(RecordingTime, entry.CreatedAt);
    }

    [Theory]
    [InlineData("{\"Version\":1,\"Name\":null,\"CreatedAt\":\"2026-11-17T10:23:34+08:00\"}")]
    [InlineData("{\"Version\":2,\"Name\":\"录制\",\"CreatedAt\":\"2026-11-17T10:23:34+08:00\"}")]
    [InlineData("{\"Version\":1,\"Name\":\"录制\",\"CreatedAt\":\"invalid\"}")]
    [InlineData("{\"Version\":1,\"Name\":\"录制\"}")]
    [InlineData("{\"Version\":1,\"Name\":\"录制\",\"CreatedAt\":\"2026-11-17T10:23:34+08:00\",\"Events\":[}")]
    public async Task Invalid_metadata_is_reported_with_the_file_path(string content)
    {
        var store = CreateStore();
        Directory.CreateDirectory(store.DirectoryPath);
        var path = Path.Combine(store.DirectoryPath, "macro-invalid.json");
        await File.WriteAllTextAsync(path, content);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => store.ListEntriesAsync());
        Assert.Contains(path, error.Message);
    }

    [Fact]
    public async Task Metadata_scan_crosses_buffer_boundaries_without_deserializing_event_objects()
    {
        var store = CreateStore();
        Directory.CreateDirectory(store.DirectoryPath);
        var path = Path.Combine(store.DirectoryPath, "macro-large-old.json");
        await using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
        {
            await writer.WriteAsync("{\"Events\":[");
            for (var index = 0; index < LargeEventCount; index++)
            {
                if (index > 0) await writer.WriteAsync(",");
                // Deliberately not a valid MacroEvent: the library reads metadata only.
                await writer.WriteAsync("{\"Unrelated\":12345}");
            }
            await writer.WriteAsync(",null],\"Version\":1,\"Name\":\"旧录制\",\"CreatedAt\":\"2026-11-17T10:23:34+08:00\"}");
        }
        var entry = Assert.Single(await store.ListEntriesAsync());
        Assert.Equal("旧录制", entry.DisplayName);
        Assert.Equal(path, entry.Path);
    }

    [Fact]
    public async Task Metadata_values_longer_than_the_read_buffer_are_preserved()
    {
        var store = CreateStore();
        var name = new string('录', LongNameCharacterCount);
        await store.SaveAsync(new RecordedMacro { Name = name, CreatedAt = RecordingTime });
        Assert.Equal(name, Assert.Single(await store.ListEntriesAsync()).DisplayName);
    }

    [Fact]
    public async Task Cancellation_is_not_converted_into_an_empty_library()
    {
        var store = CreateStore();
        await store.SaveAsync(new RecordedMacro { Name = "录制" });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ListEntriesAsync(cancellation.Token));
    }

    [Fact]
    public async Task Rename_preserves_events_and_updates_library_display_name()
    {
        var store = CreateStore();
        var path = await store.SaveAsync(new RecordedMacro
        {
            Name = "旧名字",
            CreatedAt = RecordingTime,
            Events = [new MacroEvent { Kind = MacroEventKind.Move, X = 12, Y = 34, OffsetTicks = 9 }]
        });
        await store.RenameAsync(path, "新名字");
        Assert.Equal("新名字", Assert.Single(await store.ListEntriesAsync()).DisplayName);
        var loaded = await store.LoadAsync(path);
        Assert.Equal("新名字", loaded.Name);
        Assert.Equal(12, Assert.Single(loaded.Events).X);
        Assert.Empty(Directory.GetFiles(store.DirectoryPath, "*.tmp"));
    }

    [Fact]
    public async Task Delete_removes_macro_and_rejects_paths_outside_library()
    {
        var store = CreateStore();
        var path = await store.SaveAsync(new RecordedMacro { Name = "待删除", CreatedAt = RecordingTime });
        store.Delete(path);
        Assert.Empty(await store.ListEntriesAsync());
        Assert.False(File.Exists(path));

        var outside = Path.Combine(Path.GetTempPath(), $"gestureclip-outside-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(outside, "{}");
        try
        {
            Assert.Throws<InvalidOperationException>(() => store.Delete(outside));
            Assert.True(File.Exists(outside));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public async Task Library_scan_skips_corrupt_files_and_reports_their_paths()
    {
        var store = CreateStore();
        var valid = await store.SaveAsync(new RecordedMacro { Name = "可用录制", CreatedAt = RecordingTime });
        Directory.CreateDirectory(store.DirectoryPath);
        var broken = Path.Combine(store.DirectoryPath, "macro-broken.json");
        await File.WriteAllTextAsync(broken, "{\"Version\":1,\"Events\":[}");

        var (entries, invalid) = await store.ListLibraryAsync();
        Assert.Equal(valid, Assert.Single(entries).Path);
        Assert.Equal(broken, Assert.Single(invalid));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ListEntriesAsync());
    }

    private static MacroFileStore CreateStore()
    {
        var root = Path.Combine(Path.GetTempPath(), "GestureClipMacroLibraryTests", Guid.NewGuid().ToString("N"));
        return new MacroFileStore(new AppPathProvider(root));
    }
}
