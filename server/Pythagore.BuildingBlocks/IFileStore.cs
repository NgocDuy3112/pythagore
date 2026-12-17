namespace Pythagore.BuildingBlocks;

/// <summary>Abstraction over file storage (local disk in MVP; S3/MinIO later).</summary>
public interface IFileStore
{
    Task<string> SaveAsync(Stream content, string folder, string fileName, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string path, CancellationToken ct = default);
    Task DeleteAsync(string path, CancellationToken ct = default);
}
