using Dapper;
using GestureClip.Core.Clipboard;
using GestureClip.Features.Clipboard;
using Xunit;

namespace GestureClip.Tests.Clipboard;

public sealed partial class ClipboardRepositoryTests
{
    [Fact]
    public async Task ReadSearchIndex_keeps_matching_text_without_image_payload_or_thumbnail_fields()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var text = CreateItem("index-text", "微信完整搜索正文", false, minutesAgo: 1);
        var image = CreateImageItem("index-image", "original-image-base64", new string('A', 200_000), minutesAgo: 2)
            with { OcrText = "invoice 483920", PreviewText = "截图" };
        await repository.InsertAsync(text, CancellationToken.None);
        await repository.InsertAsync(image, CancellationToken.None);

        var entries = await repository.ReadSearchIndexAsync(
            new ClipboardSearchIndexPage(10, 0, ClipboardContentFilter.All), CancellationToken.None);

        Assert.Equal([text.Id, image.Id], entries.Select(entry => entry.Id));
        Assert.Equal(text.TextContent, entries[0].TextContent);
        Assert.True(entries[0].IsText);
        Assert.Null(entries[1].TextContent);
        Assert.False(entries[1].IsText);
        Assert.Equal(image.OcrText, entries[1].OcrText);
        Assert.Equal(image.PreviewText, entries[1].PreviewText);
    }

    [Fact]
    public async Task ReadSearchIndex_filters_before_offset_and_retains_list_order()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var text = CreateItem("index-non-image", "text", false, minutesAgo: 1);
        var firstImage = CreateImageItem("index-first", "first-full", "first-thumb", minutesAgo: 2);
        var secondImage = CreateImageItem("index-second", "second-full", "second-thumb", minutesAgo: 3);
        foreach (var item in new[] { text, firstImage, secondImage })
        {
            await repository.InsertAsync(item, CancellationToken.None);
        }

        var entries = await repository.ReadSearchIndexAsync(
            new ClipboardSearchIndexPage(1, 1, ClipboardContentFilter.Images), CancellationToken.None);

        Assert.Equal(secondImage.Id, Assert.Single(entries).Id);
    }

    [Fact]
    public async Task ReadSearchIndex_allows_pages_larger_than_search_result_limit()
    {
        const int itemCount = 205;
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        for (var index = 0; index < itemCount; index++)
        {
            await repository.InsertAsync(
                CreateItem($"index-page-{index}", $"page text {index}", false, minutesAgo: index),
                CancellationToken.None);
        }

        var entries = await repository.ReadSearchIndexAsync(
            new ClipboardSearchIndexPage(itemCount, 0, ClipboardContentFilter.All), CancellationToken.None);

        Assert.Equal(itemCount, entries.Count);
    }

    [Fact]
    public async Task ReadSearchIndex_lean_pinyin_page_skips_modern_text_but_keeps_legacy_fallback()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var modern = CreateItem("lean-modern", "modern full text", false, minutesAgo: 1);
        var legacy = CreateItem("lean-legacy", "legacy full text", false, minutesAgo: 2);
        var image = CreateImageItem("lean-image", "image-full", "image-thumb", minutesAgo: 3) with
        {
            OcrText = "invoice 483920", PreviewText = "截图"
        };
        foreach (var item in new[] { modern, legacy, image })
        {
            await repository.InsertAsync(item, CancellationToken.None);
        }
        await using (var connection = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None))
        {
            await connection.ExecuteAsync(
                "UPDATE ClipboardItems SET PinyinInitials = NULL WHERE Id = @Id;", new { Id = legacy.Id.ToString() });
        }

        var entries = await repository.ReadSearchIndexAsync(
            new ClipboardSearchIndexPage(10, 0, ClipboardContentFilter.All, IncludeTextContent: false),
            CancellationToken.None);

        Assert.Equal([modern.Id, legacy.Id, image.Id], entries.Select(entry => entry.Id));
        Assert.Null(entries[0].TextContent);
        Assert.False(string.IsNullOrEmpty(entries[0].PinyinInitials));
        Assert.Equal(legacy.TextContent, entries[1].TextContent);
        Assert.Null(entries[2].TextContent);

        var fullEntries = await repository.ReadSearchIndexAsync(
            new ClipboardSearchIndexPage(10, 0, ClipboardContentFilter.All), CancellationToken.None);
        Assert.Equal(modern.TextContent, fullEntries[0].TextContent);
    }

    [Fact]
    public async Task GetDisplayItems_preserves_match_order_and_loads_thumbnail_without_full_image()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var first = CreateImageItem("display-first", "first-full", "first-thumb", minutesAgo: 1);
        var second = CreateImageItem("display-second", "second-full", "second-thumb", minutesAgo: 2);
        await repository.InsertAsync(first, CancellationToken.None);
        await repository.InsertAsync(second, CancellationToken.None);

        var results = await repository.GetDisplayItemsAsync([second.Id, first.Id], CancellationToken.None);

        Assert.Equal([second.Id, first.Id], results.Select(item => item.Id));
        Assert.Equal([second.ThumbnailContent, first.ThumbnailContent], results.Select(item => item.ThumbnailContent));
        Assert.All(results, item => Assert.Null(item.TextContent));
        var original = await repository.GetByIdAsync(first.Id, CancellationToken.None);
        Assert.Equal(first.TextContent, original!.TextContent);
    }

    [Fact]
    public async Task FindPinyinMatches_orders_pinned_then_activity_and_applies_filter()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var old = CreateItem("pinyin-old", "发送到微信", false, minutesAgo: 10);
        var recent = CreateItem("pinyin-recent", "微信通知", false, minutesAgo: 1);
        var pinned = CreateItem("pinyin-pinned", "微信置顶", true, minutesAgo: 20);
        var image = CreateImageItem("pinyin-image", "image-full", "image-thumb", minutesAgo: 5) with
        {
            PreviewText = "图片", OcrText = "微信截图"
        };
        foreach (var item in new[] { old, recent, pinned, image })
        {
            await repository.InsertAsync(item, CancellationToken.None);
        }

        var all = await repository.FindPinyinMatchesAsync("WX", ClipboardContentFilter.All, CancellationToken.None);
        Assert.Equal([pinned.Id, recent.Id, image.Id, old.Id], all);

        var text = await repository.FindPinyinMatchesAsync("wx", ClipboardContentFilter.Text, CancellationToken.None);
        Assert.Equal([pinned.Id, recent.Id, old.Id], text);

        var images = await repository.FindPinyinMatchesAsync("wx", ClipboardContentFilter.Images, CancellationToken.None);
        Assert.Equal(image.Id, Assert.Single(images!));
    }

    [Fact]
    public async Task FindPinyinMatches_falls_back_to_legacy_null_rows_and_backfill_moves_them_to_index()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var legacy = CreateItem("pinyin-legacy", "发送到微信", false, minutesAgo: 2);
        var existing = CreateItem("pinyin-existing", "支付宝", false, minutesAgo: 1);
        await repository.InsertAsync(legacy, CancellationToken.None);
        await repository.InsertAsync(existing, CancellationToken.None);
        await using (var connection = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None))
        {
            await connection.ExecuteAsync(
                "UPDATE ClipboardItems SET PinyinInitials = NULL WHERE Id = @Id;",
                new { Id = legacy.Id.ToString() });
            await connection.ExecuteAsync(
                "UPDATE ClipboardItems SET PinyinInitials = 'custom-value' WHERE Id = @Id;",
                new { Id = existing.Id.ToString() });
        }

        var beforeBackfill = await repository.FindPinyinMatchesAsync(
            "wx", ClipboardContentFilter.All, CancellationToken.None);
        Assert.Equal([legacy.Id], beforeBackfill);

        Assert.Equal(1, await repository.BackfillPinyinInitialsBatchAsync(10, CancellationToken.None));
        Assert.Equal(0, await repository.BackfillPinyinInitialsBatchAsync(10, CancellationToken.None));

        var afterBackfill = await repository.FindPinyinMatchesAsync(
            "wx", ClipboardContentFilter.All, CancellationToken.None);
        Assert.Equal([legacy.Id], afterBackfill);
        await using var verify = await database.ConnectionFactory.OpenConnectionAsync(CancellationToken.None);
        Assert.Equal(
            "custom-value",
            await verify.ExecuteScalarAsync<string>(
                "SELECT PinyinInitials FROM ClipboardItems WHERE Id = @Id;",
                new { Id = existing.Id.ToString() }));
    }

    [Fact]
    public async Task FindPinyinMatches_finds_literal_after_capped_initials_window()
    {
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var longText = new string('发', 2100) + " xyz";
        var item = CreateItem("pinyin-cap", longText, false, minutesAgo: 1);
        await repository.InsertAsync(item, CancellationToken.None);

        var matches = await repository.FindPinyinMatchesAsync(
            "xyz", ClipboardContentFilter.All, CancellationToken.None);

        Assert.Equal([item.Id], matches);
        Assert.Empty((await repository.FindPinyinMatchesAsync(
            "abc", ClipboardContentFilter.All, CancellationToken.None))!);
    }

    [Fact]
    public async Task GetDisplayItems_returns_all_matches_across_sql_parameter_batches()
    {
        const int itemCount = 905;
        using var database = await TestDatabase.CreateAsync();
        var repository = new ClipboardRepository(database.ConnectionFactory);
        var items = Enumerable.Range(0, itemCount)
            .Select(index => CreateItem($"batch-{index}", $"text {index}", false, minutesAgo: index)).ToArray();
        foreach (var item in items)
        {
            await repository.InsertAsync(item, CancellationToken.None);
        }
        var ids = items.Select(item => item.Id).Reverse().ToArray();

        var results = await repository.GetDisplayItemsAsync(ids, CancellationToken.None);

        Assert.Equal(ids, results.Select(item => item.Id));
    }
}
