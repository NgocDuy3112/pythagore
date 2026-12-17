namespace Pythagore.Module.Documents;

public enum DocumentVisibility
{
    Public,
    Owner
}

public class Folder
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class Document
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public string MimeType { get; set; } = "";
    public long SizeBytes { get; set; }
    public DocumentVisibility Visibility { get; set; }
    public int? FolderId { get; set; }
    public Folder? Folder { get; set; }
    public string OwnerId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public ICollection<Tag> Tags { get; set; } = [];
}

public class DocumentTag
{
    public int DocumentId { get; set; }
    public int TagId { get; set; }
}
