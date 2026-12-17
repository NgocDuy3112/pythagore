namespace Pythagore.Module.Documents;

public static class DocumentRules
{
    public static readonly string[] AllowedExtensions =
    [
        ".pdf", ".png", ".jpg", ".jpeg", ".webp", ".gif",
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".zip", ".txt"
    ];

    private static readonly Dictionary<string, string> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".ppt"] = "application/vnd.ms-powerpoint",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".zip"] = "application/zip",
        [".txt"] = "text/plain"
    };

    public static bool CanView(DocumentVisibility visibility, string ownerId, string viewerId) =>
        visibility == DocumentVisibility.Public || ownerId == viewerId;

    public static bool CanModify(string ownerId, string userId) => ownerId == userId;

    public static string? ValidateFile(string fileName, long sizeBytes, long maxBytes)
    {
        if (sizeBytes <= 0)
            return "File rỗng";
        if (sizeBytes > maxBytes)
            return $"File vượt giới hạn {maxBytes / (1024 * 1024)}MB";
        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrEmpty(extension) || !AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            return "Loại file không được phép";
        return null;
    }

    public static string MimeTypeFor(string fileName) =>
        MimeTypes.TryGetValue(Path.GetExtension(fileName), out var mime) ? mime : "application/octet-stream";
}
