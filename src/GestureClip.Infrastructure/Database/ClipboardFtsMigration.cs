namespace GestureClip.Infrastructure.Database;

public static class ClipboardFtsMigration
{
    public const string Sql = """
ALTER TABLE ClipboardItems ADD COLUMN PinyinInitials TEXT;

CREATE VIRTUAL TABLE IF NOT EXISTS ClipboardItemsFts USING fts5(
    TextContent,
    PreviewText,
    OcrText,
    content='ClipboardItems',
    content_rowid='rowid',
    tokenize='trigram'
);

CREATE TRIGGER IF NOT EXISTS TR_ClipboardItems_FtsInsert AFTER INSERT ON ClipboardItems BEGIN
    INSERT INTO ClipboardItemsFts(rowid, TextContent, PreviewText, OcrText)
    VALUES (new.rowid, new.TextContent, new.PreviewText, new.OcrText);
END;

CREATE TRIGGER IF NOT EXISTS TR_ClipboardItems_FtsDelete AFTER DELETE ON ClipboardItems BEGIN
    INSERT INTO ClipboardItemsFts(ClipboardItemsFts, rowid, TextContent, PreviewText, OcrText)
    VALUES ('delete', old.rowid, old.TextContent, old.PreviewText, old.OcrText);
END;

CREATE TRIGGER IF NOT EXISTS TR_ClipboardItems_FtsUpdate AFTER UPDATE OF TextContent, PreviewText, OcrText ON ClipboardItems BEGIN
    INSERT INTO ClipboardItemsFts(ClipboardItemsFts, rowid, TextContent, PreviewText, OcrText)
    VALUES ('delete', old.rowid, old.TextContent, old.PreviewText, old.OcrText);
    INSERT INTO ClipboardItemsFts(rowid, TextContent, PreviewText, OcrText)
    VALUES (new.rowid, new.TextContent, new.PreviewText, new.OcrText);
END;

CREATE TABLE IF NOT EXISTS ClipboardFtsState (
    Id INTEGER PRIMARY KEY CHECK (Id = 1),
    Completed INTEGER NOT NULL
);

INSERT OR IGNORE INTO ClipboardFtsState (Id, Completed) VALUES (1, 0);
""";
}
