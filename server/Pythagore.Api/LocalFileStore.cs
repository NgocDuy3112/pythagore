using Pythagore.BuildingBlocks;

namespace Pythagore.Api;

public class LocalFileStore : IFileStore
{
    private readonly string _root;

    public LocalFileStore(IConfiguration configuration)
    {
        _root = Path.GetFullPath(configuration["Storage:Root"] ?? "_storage");
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(Stream content, string folder, string fileName, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName);
        var relative = $"{folder}/{Guid.NewGuid():N}{extension}";
        var full = Resolve(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using var output = File.Create(full);
        await content.CopyToAsync(output, ct);
        return relative;
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct = default) =>
        Task.FromResult<Stream>(File.OpenRead(Resolve(path)));

    public Task DeleteAsync(string path, CancellationToken ct = default)
    {
        var full = Resolve(path);
        if (File.Exists(full))
            File.Delete(full);
        return Task.CompletedTask;
    }

    private string Resolve(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relative));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Đường dẫn file ngoài storage root");
        return full;
    }
}
