namespace GestureClip.Infrastructure.Database;

/// <summary>
/// Covering index for indexed pinyin-initial search: queries scan only this index
/// (PinyinInitials + implicit rowid) instead of the whole ClipboardItems table.
/// </summary>
public static class ClipboardPinyinIndexMigration
{
    public const string Sql = """
CREATE INDEX IF NOT EXISTS IX_ClipboardItems_PinyinInitials
ON ClipboardItems (PinyinInitials);
""";
}
