namespace GestureClip.Core.Clipboard;

public sealed record ClipboardItem(
    Guid Id,
    string ContentType,
    string? TextContent,
    string? PreviewText,
    string Hash,
    string? PlainTextHash,
    string? SourceApp,
    string? SourceProcess,
    bool IsPinned,
    bool IsFavorite,
    bool IsSensitive,
    int UseCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? LastUsedAt,
    string? ThumbnailContent = null,
    string? OcrText = null,
    /// <summary>
    /// UI-only: marked when user copied this item from the overlay this session.
    /// Not persisted; used so multi-select copy can show which rows were already handled.
    /// </summary>
    bool IsSessionCopied = false,
    /// <summary>Optional user-defined group label for favorite snippets; null means ungrouped.</summary>
    string? SnippetGroup = null)
{
    public bool IsText => string.Equals(ContentType, "text", StringComparison.OrdinalIgnoreCase);

    public bool IsImage => ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    public bool IsLink => IsText &&
        ((TextContent ?? PreviewText ?? "").Contains("://", StringComparison.Ordinal) ||
         (TextContent ?? PreviewText ?? "").StartsWith("www.", StringComparison.OrdinalIgnoreCase));

    public string ContentTypeLabel => IsImage
        ? "图片"
        : IsText
            ? "文本"
            : ContentType;

    /// <summary>True when this image record has locally recognized OCR text.</summary>
    public bool HasOcrText => IsImage && !string.IsNullOrWhiteSpace(OcrText);

    /// <summary>Short one-line preview used for image rows: OCR text when available, otherwise a placeholder.</summary>
    public string ImagePreviewText
    {
        get
        {
            if (!HasOcrText)
            {
                return "图片记录";
            }

            var collapsed = string.Join(' ', OcrText!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            const int maxLength = 48;
            return collapsed.Length <= maxLength
                ? $"OCR：{collapsed}"
                : $"OCR：{collapsed[..maxLength]}…";
        }
    }
}
