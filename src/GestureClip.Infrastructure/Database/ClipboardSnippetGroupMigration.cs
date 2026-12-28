namespace GestureClip.Infrastructure.Database;

public static class ClipboardSnippetGroupMigration
{
    public const string Sql = """
ALTER TABLE ClipboardItems ADD COLUMN SnippetGroup TEXT;
""";
}
