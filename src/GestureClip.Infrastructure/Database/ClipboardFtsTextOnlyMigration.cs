namespace GestureClip.Infrastructure.Database;

/// <summary>
/// FTS5 索引只需要可搜索文本：图片行的 TextContent 是 base64/二进制文本，体积巨大但从不参与搜索。
/// 迁移 10 重建 FTS 表与触发器，只把 ContentType='text' 的 TextContent 写入索引，
/// 历史数据交给后台 <see cref="ClipboardFtsBackfillService"/> 分批补索引。
/// </summary>
public static class ClipboardFtsTextOnlyMigration
{
    public const string Sql = """
DROP TRIGGER IF EXISTS TR_ClipboardItems_FtsInsert;
DROP TRIGGER IF EXISTS TR_ClipboardItems_FtsDelete;
DROP TRIGGER IF EXISTS TR_ClipboardItems_FtsUpdate;

DROP TABLE IF EXISTS ClipboardItemsFts;

CREATE VIRTUAL TABLE ClipboardItemsFts USING fts5(
    TextContent,
    PreviewText,
    OcrText,
    content='ClipboardItems',
    content_rowid='rowid',
    tokenize='trigram'
);

CREATE TRIGGER TR_ClipboardItems_FtsInsert AFTER INSERT ON ClipboardItems BEGIN
    INSERT INTO ClipboardItemsFts(rowid, TextContent, PreviewText, OcrText)
    VALUES (
        new.rowid,
        CASE WHEN new.ContentType = 'text' THEN new.TextContent ELSE NULL END,
        new.PreviewText,
        new.OcrText
    );
END;

CREATE TRIGGER TR_ClipboardItems_FtsDelete AFTER DELETE ON ClipboardItems BEGIN
    INSERT INTO ClipboardItemsFts(ClipboardItemsFts, rowid, TextContent, PreviewText, OcrText)
    VALUES (
        'delete',
        old.rowid,
        CASE WHEN old.ContentType = 'text' THEN old.TextContent ELSE NULL END,
        old.PreviewText,
        old.OcrText
    );
END;

CREATE TRIGGER TR_ClipboardItems_FtsUpdate AFTER UPDATE OF ContentType, TextContent, PreviewText, OcrText ON ClipboardItems BEGIN
    INSERT INTO ClipboardItemsFts(ClipboardItemsFts, rowid, TextContent, PreviewText, OcrText)
    VALUES (
        'delete',
        old.rowid,
        CASE WHEN old.ContentType = 'text' THEN old.TextContent ELSE NULL END,
        old.PreviewText,
        old.OcrText
    );
    INSERT INTO ClipboardItemsFts(rowid, TextContent, PreviewText, OcrText)
    VALUES (
        new.rowid,
        CASE WHEN new.ContentType = 'text' THEN new.TextContent ELSE NULL END,
        new.PreviewText,
        new.OcrText
    );
END;

CREATE TABLE IF NOT EXISTS ClipboardFtsState (
    Id INTEGER PRIMARY KEY CHECK (Id = 1),
    Completed INTEGER NOT NULL
);

INSERT OR REPLACE INTO ClipboardFtsState (Id, Completed) VALUES (1, 0);
""";
}
