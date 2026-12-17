using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Pythagore.BuildingBlocks;

namespace Pythagore.Module.Documents;

public record FolderDto(int Id, string Name);

public record TagDto(int Id, string Name);

public record DocumentDto(
    int Id, string Name, string MimeType, long SizeBytes, string Visibility,
    int? FolderId, string? FolderName, string[] Tags, bool IsOwner, DateTime CreatedAt);

public record UpdateDocumentRequest(string? Name, int? FolderId, string? Visibility, string? Tags);

public record CreateNamedRequest(string Name);

public static class DocumentEndpoints
{
    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var documents = app.MapGroup("/api/documents").RequireAuthorization();
        documents.MapGet("", List);
        documents.MapPost("", Upload).RequireAuthorization(Policies.TeacherOrAdmin).DisableAntiforgery();
        documents.MapGet("/{id:int}", Get);
        documents.MapGet("/{id:int}/content", GetContent);
        documents.MapPut("/{id:int}", Update).RequireAuthorization(Policies.TeacherOrAdmin);
        documents.MapDelete("/{id:int}", Delete).RequireAuthorization(Policies.TeacherOrAdmin);

        var folders = app.MapGroup("/api/folders").RequireAuthorization();
        folders.MapGet("", ListFolders);
        folders.MapPost("", CreateFolder).RequireAuthorization(Policies.TeacherOrAdmin);
        folders.MapDelete("/{id:int}", DeleteFolder).RequireAuthorization(Policies.TeacherOrAdmin);

        var tags = app.MapGroup("/api/tags").RequireAuthorization();
        tags.MapGet("", ListTags);
        tags.MapPost("", CreateTag).RequireAuthorization(Policies.TeacherOrAdmin);

        return app;
    }

    private static string UserId(HttpContext http) =>
        http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    private static IResult Bad(string message) => Results.BadRequest(new { error = message });

    private static DocumentDto ToDto(Document document, string viewerId) => new(
        document.Id,
        document.Name,
        document.MimeType,
        document.SizeBytes,
        document.Visibility.ToString(),
        document.FolderId,
        document.Folder?.Name,
        document.Tags.Select(t => t.Name).OrderBy(n => n).ToArray(),
        document.OwnerId == viewerId,
        document.CreatedAt);

    private static async Task<IResult> List(
        string? q, int? folderId, string? visibility,
        DocumentsModuleDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var query = db.Documents.AsNoTracking()
            .Include(d => d.Folder)
            .Include(d => d.Tags)
            .Where(d => d.Visibility == DocumentVisibility.Public || d.OwnerId == userId);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(d => d.Name.ToLower().Contains(term));
        }
        if (folderId is int folder)
            query = query.Where(d => d.FolderId == folder);
        if (Enum.TryParse<DocumentVisibility>(visibility, out var parsed))
            query = query.Where(d => d.Visibility == parsed);

        var items = await query.OrderByDescending(d => d.CreatedAt).Take(200).ToListAsync();
        return Results.Ok(items.Select(d => ToDto(d, userId)).ToArray());
    }

    private static async Task<IResult> Get(int id, DocumentsModuleDbContext db, HttpContext http)
    {
        var document = await db.Documents.AsNoTracking()
            .Include(d => d.Folder)
            .Include(d => d.Tags)
            .FirstOrDefaultAsync(d => d.Id == id);
        if (document is null || !DocumentRules.CanView(document.Visibility, document.OwnerId, UserId(http)))
            return Results.NotFound();
        return Results.Ok(ToDto(document, UserId(http)));
    }

    private static async Task<IResult> GetContent(
        int id, DocumentsModuleDbContext db, IFileStore store, HttpContext http, bool download = false)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
        if (document is null || !DocumentRules.CanView(document.Visibility, document.OwnerId, UserId(http)))
            return Results.NotFound();

        var stream = await store.OpenReadAsync(document.StoredPath);
        if (download)
            return Results.File(stream, document.MimeType, document.Name);
        return Results.File(stream, document.MimeType, enableRangeProcessing: true);
    }

    private static async Task<IResult> Upload(
        IFormFile? file,
        [FromForm] string? name,
        [FromForm] int? folderId,
        [FromForm] string? visibility,
        [FromForm] string? tags,
        DocumentsModuleDbContext db, IFileStore store, IConfiguration configuration, HttpContext http)
    {
        if (file is null || file.Length == 0)
            return Bad("Chưa chọn file");

        var maxBytes = long.TryParse(configuration["Storage:MaxUploadBytes"], out var configured)
            ? configured
            : 50 * 1024 * 1024;

        var fileName = Path.GetFileName(file.FileName);
        var error = DocumentRules.ValidateFile(fileName, file.Length, maxBytes);
        if (error is not null)
            return Bad(error);

        var userId = UserId(http);

        Folder? folder = null;
        if (folderId is int fid)
        {
            folder = await db.Folders.FirstOrDefaultAsync(f => f.Id == fid && f.OwnerId == userId);
            if (folder is null)
                return Bad("Folder không tồn tại");
        }

        var storedPath = await store.SaveAsync(file.OpenReadStream(), "documents", fileName);

        var document = new Document
        {
            Name = string.IsNullOrWhiteSpace(name) ? fileName : name.Trim(),
            StoredPath = storedPath,
            MimeType = DocumentRules.MimeTypeFor(fileName),
            SizeBytes = file.Length,
            Visibility = Enum.TryParse<DocumentVisibility>(visibility, out var parsed)
                ? parsed
                : DocumentVisibility.Owner,
            FolderId = folder?.Id,
            OwnerId = userId,
            CreatedAt = DateTime.UtcNow
        };

        await ResolveTagsAsync(db, document, tags, userId);
        db.Documents.Add(document);
        await db.SaveChangesAsync();

        return Results.Created($"/api/documents/{document.Id}", new { document.Id });
    }

    private static async Task ResolveTagsAsync(
        DocumentsModuleDbContext db, Document document, string? tags, string ownerId)
    {
        if (string.IsNullOrWhiteSpace(tags))
            return;

        foreach (var raw in tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = raw.ToLowerInvariant();
            if (name.Length > 64)
                continue;
            var tag = await db.Tags.FirstOrDefaultAsync(t => t.OwnerId == ownerId && t.Name == name);
            if (tag is null)
            {
                tag = new Tag { Name = name, OwnerId = ownerId, CreatedAt = DateTime.UtcNow };
                db.Tags.Add(tag);
            }
            document.Tags.Add(tag);
        }
    }

    private static async Task<IResult> Update(
        int id, UpdateDocumentRequest body,
        DocumentsModuleDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == id);
        if (document is null)
            return Results.NotFound();
        if (!DocumentRules.CanModify(document.OwnerId, userId))
            return Results.Forbid();

        if (!string.IsNullOrWhiteSpace(body.Name))
            document.Name = body.Name.Trim();

        if (Enum.TryParse<DocumentVisibility>(body.Visibility, out var parsed))
            document.Visibility = parsed;

        if (body.FolderId is int fid)
        {
            var folder = await db.Folders.FirstOrDefaultAsync(f => f.Id == fid && f.OwnerId == userId);
            if (folder is null)
                return Bad("Folder không tồn tại");
            document.FolderId = folder.Id;
        }
        else if (body.FolderId is null && body.Visibility is not null)
        {
            document.FolderId = null;
        }

        if (body.Tags is not null)
        {
            document.Tags.Clear();
            await ResolveTagsAsync(db, document, body.Tags, userId);
        }

        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Delete(
        int id, DocumentsModuleDbContext db, IFileStore store, HttpContext http)
    {
        var userId = UserId(http);
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == id);
        if (document is null)
            return Results.NotFound();
        if (!DocumentRules.CanModify(document.OwnerId, userId))
            return Results.Forbid();

        db.Documents.Remove(document);
        await db.SaveChangesAsync();
        await store.DeleteAsync(document.StoredPath);
        return Results.NoContent();
    }

    private static async Task<IResult> ListFolders(DocumentsModuleDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var folders = await db.Folders.AsNoTracking()
            .Where(f => f.OwnerId == userId)
            .OrderBy(f => f.Name)
            .Select(f => new FolderDto(f.Id, f.Name))
            .ToListAsync();
        return Results.Ok(folders);
    }

    private static async Task<IResult> CreateFolder(
        CreateNamedRequest body, DocumentsModuleDbContext db, HttpContext http)
    {
        var name = body.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 128)
            return Bad("Tên folder 1–128 ký tự");

        var userId = UserId(http);
        if (await db.Folders.AnyAsync(f => f.OwnerId == userId && f.Name == name))
            return Bad("Folder đã tồn tại");

        var folder = new Folder { Name = name, OwnerId = userId, CreatedAt = DateTime.UtcNow };
        db.Folders.Add(folder);
        await db.SaveChangesAsync();
        return Results.Created($"/api/folders/{folder.Id}", new { folder.Id });
    }

    private static async Task<IResult> DeleteFolder(
        int id, DocumentsModuleDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var folder = await db.Folders.FirstOrDefaultAsync(f => f.Id == id && f.OwnerId == userId);
        if (folder is null)
            return Results.NotFound();

        var documents = await db.Documents.Where(d => d.FolderId == id).ToListAsync();
        foreach (var document in documents)
            document.FolderId = null;

        db.Folders.Remove(folder);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> ListTags(DocumentsModuleDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var tags = await db.Tags.AsNoTracking()
            .Where(t => t.OwnerId == userId)
            .OrderBy(t => t.Name)
            .Select(t => new TagDto(t.Id, t.Name))
            .ToListAsync();
        return Results.Ok(tags);
    }

    private static async Task<IResult> CreateTag(
        CreateNamedRequest body, DocumentsModuleDbContext db, HttpContext http)
    {
        var name = body.Name?.Trim().ToLowerInvariant() ?? "";
        if (name.Length is < 1 or > 64)
            return Bad("Tên tag 1–64 ký tự");

        var userId = UserId(http);
        if (await db.Tags.AnyAsync(t => t.OwnerId == userId && t.Name == name))
            return Bad("Tag đã tồn tại");

        var tag = new Tag { Name = name, OwnerId = userId, CreatedAt = DateTime.UtcNow };
        db.Tags.Add(tag);
        await db.SaveChangesAsync();
        return Results.Created($"/api/tags/{tag.Id}", new { tag.Id });
    }
}
