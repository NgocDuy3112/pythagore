using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pythagore.BuildingBlocks;

namespace Pythagore.Module.QuestionBank;

public record OptionDto(int Id, int Order, string Text, bool? Correct);

public record QuestionDto(
    int Id, string Type, string Domain, string Statement, string? Solution,
    string? CorrectValue, string Difficulty, string Visibility,
    int? FolderId, string? FolderName, OptionDto[] Options,
    bool AnswersVisible, bool IsOwner, DateTime CreatedAt, DateTime UpdatedAt);

public record QuestionListResponse(int Total, int Page, int Size, QuestionDto[] Items);

public record SaveQuestionRequest(
    string Type, string Domain, string Statement, string? Solution, string? CorrectValue,
    string Difficulty, string? Visibility, int? FolderId, OptionDraft[]? Options);

public record BulkRequest(int[] Ids, int? FolderId, bool Delete);

public record QuestionFolderDto(int Id, string Name);

public record CreateFolderRequest(string Name);

public record UploadedImage(string Url);

public static class QuestionEndpoints
{
    public static IEndpointRouteBuilder MapQuestionEndpoints(this IEndpointRouteBuilder app)
    {
        var questions = app.MapGroup("/api/questions").RequireAuthorization();
        questions.MapGet("", List);
        questions.MapGet("/folders", ListFolders);
        questions.MapPost("/folders", CreateFolder).RequireAuthorization(Policies.TeacherOrAdmin);
        questions.MapDelete("/folders/{id:int}", DeleteFolder).RequireAuthorization(Policies.TeacherOrAdmin);
        questions.MapGet("/{id:int}", Get);
        questions.MapPost("", Create).RequireAuthorization(Policies.TeacherOrAdmin);
        questions.MapPut("/{id:int}", Update).RequireAuthorization(Policies.TeacherOrAdmin);
        questions.MapDelete("/{id:int}", Delete).RequireAuthorization(Policies.TeacherOrAdmin);
        questions.MapPost("/bulk", Bulk).RequireAuthorization(Policies.TeacherOrAdmin);

        app.MapPost("/api/question-images", UploadImage).RequireAuthorization(Policies.TeacherOrAdmin).DisableAntiforgery();
        app.MapGet("/api/question-images/{file}", GetImage).AllowAnonymous();

        return app;
    }

    private static string UserId(HttpContext http) =>
        http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    private static bool IsStaff(HttpContext http) =>
        http.User.IsInRole(Roles.Teacher) || http.User.IsInRole(Roles.Admin);

    private static IResult Bad(string message) => Results.BadRequest(new { error = message });

    private static QuestionDto ToDto(Question question, bool staff, string viewerId) => new(
        question.Id,
        question.Type.ToString(),
        question.Domain.ToString(),
        question.Statement,
        staff ? question.Solution : null,
        staff ? question.CorrectValue : null,
        question.Difficulty.ToString(),
        question.Visibility.ToString(),
        question.FolderId,
        question.Folder?.Name,
        question.Options
            .OrderBy(o => o.Order)
            .Select(o => new OptionDto(o.Id, o.Order, o.Text, staff ? o.CorrectFlag : null))
            .ToArray(),
        staff,
        question.CreatedBy == viewerId,
        question.CreatedAt,
        question.UpdatedAt);

    private static IQueryable<Question> VisibleQuery(QuestionBankDbContext db, HttpContext http)
    {
        var query = db.Questions.AsNoTracking().Include(q => q.Folder).Include(q => q.Options);
        if (IsStaff(http))
        {
            var userId = UserId(http);
            return query.Where(q => q.CreatedBy == userId || q.Visibility == QuestionVisibility.Public);
        }
        return query.Where(q => q.Visibility == QuestionVisibility.Public);
    }

    private static async Task<IResult> List(
        string? type, string? domain, int? folderId, string? q, string? difficulty, string? visibility,
        QuestionBankDbContext db, HttpContext http, int page = 1, int size = 20)
    {
        page = Math.Max(1, page);
        size = Math.Clamp(size, 1, 100);

        var query = VisibleQuery(db, http);

        if (Enum.TryParse<QuestionType>(type, out var typeParsed) && Enum.IsDefined(typeParsed))
            query = query.Where(x => x.Type == typeParsed);
        if (Enum.TryParse<QuestionDomain>(domain, out var domainParsed) && Enum.IsDefined(domainParsed))
            query = query.Where(x => x.Domain == domainParsed);
        if (folderId is int folder)
            query = query.Where(x => x.FolderId == folder);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(x => x.Statement.ToLower().Contains(term));
        }
        if (Enum.TryParse<QuestionDifficulty>(difficulty, out var difficultyParsed) && Enum.IsDefined(difficultyParsed))
            query = query.Where(x => x.Difficulty == difficultyParsed);
        if (Enum.TryParse<QuestionVisibility>(visibility, out var visibilityParsed) && Enum.IsDefined(visibilityParsed))
            query = query.Where(x => x.Visibility == visibilityParsed);

        var total = await query.CountAsync();
        var items = await query
            .OrderBy(x => x.Type == QuestionType.SingleChoice ? 0 : x.Type == QuestionType.TrueFalse ? 1 : 2)
            .ThenByDescending(x => x.UpdatedAt)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync();

        var staff = IsStaff(http);
        var userId = UserId(http);
        return Results.Ok(new QuestionListResponse(
            total, page, size, items.Select(x => ToDto(x, staff, userId)).ToArray()));
    }

    private static async Task<IResult> Get(int id, QuestionBankDbContext db, HttpContext http)
    {
        var question = await VisibleQuery(db, http).FirstOrDefaultAsync(x => x.Id == id);
        if (question is null)
            return Results.NotFound();
        return Results.Ok(ToDto(question, IsStaff(http), UserId(http)));
    }

    private static async Task<IResult> Create(
        SaveQuestionRequest body, QuestionBankDbContext db, HttpContext http)
    {
        var error = QuestionRules.Validate(new QuestionDraft(
            body.Type, body.Domain, body.Statement, body.Solution, body.CorrectValue,
            body.Difficulty, body.Visibility, body.FolderId, body.Options));
        if (error is not null)
            return Bad(error);

        var userId = UserId(http);

        int? folderId = null;
        if (body.FolderId is int fid)
        {
            var folder = await db.QuestionFolders.FirstOrDefaultAsync(f => f.Id == fid && f.OwnerId == userId);
            if (folder is null)
                return Bad("Folder không tồn tại");
            folderId = folder.Id;
        }

        var question = BuildQuestion(body, userId, folderId);
        db.Questions.Add(question);
        await db.SaveChangesAsync();

        return Results.Created($"/api/questions/{question.Id}", new { question.Id });
    }

    private static Question BuildQuestion(SaveQuestionRequest body, string userId, int? folderId)
    {
        var now = DateTime.UtcNow;
        var question = new Question
        {
            Type = Enum.Parse<QuestionType>(body.Type),
            Domain = Enum.Parse<QuestionDomain>(body.Domain),
            Statement = body.Statement.Trim(),
            Solution = string.IsNullOrWhiteSpace(body.Solution) ? null : body.Solution.Trim(),
            CorrectValue = string.IsNullOrWhiteSpace(body.CorrectValue) ? null : body.CorrectValue.Trim(),
            Difficulty = Enum.TryParse<QuestionDifficulty>(body.Difficulty, out var d) && Enum.IsDefined(d)
                ? d
                : QuestionDifficulty.Easy,
            Visibility = Enum.TryParse<QuestionVisibility>(body.Visibility, out var v) && Enum.IsDefined(v)
                ? v
                : QuestionVisibility.Private,
            FolderId = folderId,
            CreatedBy = userId,
            CreatedAt = now,
            UpdatedAt = now
        };

        var order = 0;
        foreach (var option in body.Options ?? [])
        {
            question.Options.Add(new QuestionOption
            {
                Order = order++,
                Text = option.Text.Trim(),
                CorrectFlag = option.Correct
            });
        }

        return question;
    }

    private static async Task<IResult> Update(
        int id, SaveQuestionRequest body, QuestionBankDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var question = await db.Questions.Include(q => q.Options).FirstOrDefaultAsync(q => q.Id == id);
        if (question is null)
            return Results.NotFound();
        if (question.CreatedBy != userId)
            return Results.Forbid();

        var error = QuestionRules.Validate(new QuestionDraft(
            body.Type, body.Domain, body.Statement, body.Solution, body.CorrectValue,
            body.Difficulty, body.Visibility, body.FolderId, body.Options));
        if (error is not null)
            return Bad(error);

        int? folderId = null;
        if (body.FolderId is int fid)
        {
            var folder = await db.QuestionFolders.FirstOrDefaultAsync(f => f.Id == fid && f.OwnerId == userId);
            if (folder is null)
                return Bad("Folder không tồn tại");
            folderId = folder.Id;
        }

        question.Type = Enum.Parse<QuestionType>(body.Type);
        question.Domain = Enum.Parse<QuestionDomain>(body.Domain);
        question.Statement = body.Statement.Trim();
        question.Solution = string.IsNullOrWhiteSpace(body.Solution) ? null : body.Solution.Trim();
        question.CorrectValue = string.IsNullOrWhiteSpace(body.CorrectValue) ? null : body.CorrectValue.Trim();
        question.Difficulty = Enum.TryParse<QuestionDifficulty>(body.Difficulty, out var d) && Enum.IsDefined(d)
            ? d
            : QuestionDifficulty.Easy;
        question.Visibility = Enum.TryParse<QuestionVisibility>(body.Visibility, out var v) && Enum.IsDefined(v)
            ? v
            : QuestionVisibility.Private;
        question.FolderId = folderId;
        question.UpdatedAt = DateTime.UtcNow;

        db.QuestionOptions.RemoveRange(question.Options);
        question.Options.Clear();
        var order = 0;
        foreach (var option in body.Options ?? [])
        {
            question.Options.Add(new QuestionOption
            {
                QuestionId = question.Id,
                Order = order++,
                Text = option.Text.Trim(),
                CorrectFlag = option.Correct
            });
        }

        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Delete(int id, QuestionBankDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var question = await db.Questions.FirstOrDefaultAsync(q => q.Id == id);
        if (question is null)
            return Results.NotFound();
        if (question.CreatedBy != userId)
            return Results.Forbid();

        db.Questions.Remove(question);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Bulk(
        BulkRequest body, QuestionBankDbContext db, HttpContext http)
    {
        if (body.Ids is not { Length: > 0 } || body.Ids.Length > 200)
            return Bad("Danh sách câu hỏi không hợp lệ");

        var userId = UserId(http);
        var questions = await db.Questions.Where(x => body.Ids.Contains(x.Id)).ToListAsync();
        if (questions.Count != body.Ids.Length || questions.Any(x => x.CreatedBy != userId))
            return Results.Forbid();

        if (body.Delete)
        {
            db.Questions.RemoveRange(questions);
        }
        else
        {
            int? folderId = null;
            if (body.FolderId is int fid)
            {
                var folder = await db.QuestionFolders.FirstOrDefaultAsync(f => f.Id == fid && f.OwnerId == userId);
                if (folder is null)
                    return Bad("Folder không tồn tại");
                folderId = folder.Id;
            }
            foreach (var question in questions)
                question.FolderId = folderId;
        }

        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> ListFolders(QuestionBankDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var folders = await db.QuestionFolders.AsNoTracking()
            .Where(f => f.OwnerId == userId)
            .OrderBy(f => f.Name)
            .Select(f => new QuestionFolderDto(f.Id, f.Name))
            .ToListAsync();
        return Results.Ok(folders);
    }

    private static async Task<IResult> CreateFolder(
        CreateFolderRequest body, QuestionBankDbContext db, HttpContext http)
    {
        var name = body.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 128)
            return Bad("Tên folder 1–128 ký tự");

        var userId = UserId(http);
        if (await db.QuestionFolders.AnyAsync(f => f.OwnerId == userId && f.Name == name))
            return Bad("Folder đã tồn tại");

        var folder = new QuestionFolder { Name = name, OwnerId = userId, CreatedAt = DateTime.UtcNow };
        db.QuestionFolders.Add(folder);
        await db.SaveChangesAsync();
        return Results.Created($"/api/questions/folders/{folder.Id}", new { folder.Id });
    }

    private static async Task<IResult> DeleteFolder(
        int id, QuestionBankDbContext db, HttpContext http)
    {
        var userId = UserId(http);
        var folder = await db.QuestionFolders.FirstOrDefaultAsync(f => f.Id == id && f.OwnerId == userId);
        if (folder is null)
            return Results.NotFound();

        var questions = await db.Questions.Where(x => x.FolderId == id).ToListAsync();
        foreach (var question in questions)
            question.FolderId = null;

        db.QuestionFolders.Remove(folder);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> UploadImage(
        IFormFile? file, IFileStore store)
    {
        if (file is null || file.Length == 0)
            return Bad("Chưa chọn ảnh");

        var error = QuestionRules.ValidateImage(file.FileName, file.Length);
        if (error is not null)
            return Bad(error);

        var storedPath = await store.SaveAsync(file.OpenReadStream(), "question-images", file.FileName);
        var fileName = storedPath.Split('/').Last();
        return Results.Ok(new UploadedImage($"/api/question-images/{fileName}"));
    }

    private static async Task<IResult> GetImage(string file, IFileStore store)
    {
        if (Path.GetFileName(file) != file)
            return Results.NotFound();
        if (!QuestionRules.AllowedImageExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            return Results.NotFound();

        try
        {
            var stream = await store.OpenReadAsync($"question-images/{file}");
            return Results.File(stream, QuestionRules.ImageContentType(file));
        }
        catch (FileNotFoundException)
        {
            return Results.NotFound();
        }
        catch (DirectoryNotFoundException)
        {
            return Results.NotFound();
        }
    }
}
