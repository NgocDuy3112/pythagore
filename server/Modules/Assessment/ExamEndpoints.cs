using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pythagore.BuildingBlocks;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Assessment;

public record ExamRoomDto(
    int Id, string Code, string Title, DateTime OpensAt, DateTime ClosesAt,
    int DurationMinutes, bool ShuffleQuestions, bool ShuffleOptions, string ShowResultPolicy,
    int QuestionCount, int AttemptCount, string Status, DateTime CreatedAt);

public record ExamQuestionSummary(int ExamQuestionId, int? QuestionId, int Order, string Type, string Statement);

public record ExamDetailDto(ExamRoomDto Room, ExamQuestionSummary[] Questions);

public record CreateExamRequest(
    string Title, string Password, DateTime OpensAt, DateTime ClosesAt,
    int DurationMinutes, bool ShuffleQuestions, bool ShuffleOptions,
    string ShowResultPolicy, int[] QuestionIds);

public record UpdateExamRequest(
    string Title, string? Password, DateTime OpensAt, DateTime ClosesAt,
    int DurationMinutes, bool ShuffleQuestions, bool ShuffleOptions,
    string ShowResultPolicy, int[]? QuestionIds);

public record StudentOptionDto(int Key, string Text);

public record StudentQuestionDto(
    int ExamQuestionId, string Type, string Statement, StudentOptionDto[] Options,
    string? YourValue, bool Answered, bool? IsCorrect, decimal? Points,
    string? CorrectText, string? CorrectFlags);

public record StudentAttemptDto(
    int AttemptId, int? RoomId, string RoomTitle, string Code,
    string Status, DateTime StartedAt, DateTime DeadlineAt, DateTime? SubmittedAt, bool AutoSubmitted,
    DateTime ServerTime, long RemainingSeconds, bool ResultVisible, decimal? Score,
    int AnsweredCount, int QuestionCount, StudentQuestionDto[] Questions);

public record SaveDraftRequest(DraftAnswerDto[] Answers);

public record DraftAnswerDto(int ExamQuestionId, string Value);

public record JoinRequest(string Password);

public record TeacherResultRow(
    int AttemptId, string StudentName, string Status, decimal? Score,
    int CorrectCount, int QuestionCount, bool AutoSubmitted,
    DateTime StartedAt, DateTime? SubmittedAt);

public record ExamResultsDto(ExamRoomDto Room, TeacherResultRow[] Attempts);

public static class ExamEndpoints
{
    public static IEndpointRouteBuilder MapAssessmentEndpoints(this IEndpointRouteBuilder app)
    {
        var exams = app.MapGroup("/api/exams").RequireAuthorization();

        exams.MapGet("", List).RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapPost("", Create).RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapGet("/{id:int}", Detail).RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapPut("/{id:int}", Update).RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapPost("/{id:int}/close", Close).RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapGet("/{id:int}/results", GetResults).RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapGet("/{id:int}/attempts/{attemptId:int}", StaffAttempt)
            .RequireAuthorization(Policies.TeacherOrAdmin);
        exams.MapPost("/{id:int}/attempts/{attemptId:int}/reset", Reset)
            .RequireAuthorization(Policies.TeacherOrAdmin);

        exams.MapPost("/join/{code}", Join).RequireRateLimiting("exam-join");
        exams.MapGet("/attempts/{attemptId:int}", GetAttempt);
        exams.MapPut("/attempts/{attemptId:int}/draft", SaveDraft);
        exams.MapPost("/attempts/{attemptId:int}/submit", Submit);

        app.MapMockEndpoints();

        return app;
    }

    private static string UserId(HttpContext http) =>
        http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    private static string DisplayName(HttpContext http) =>
        http.User.FindFirstValue("display_name")
        ?? http.User.FindFirstValue(ClaimTypes.Name)
        ?? "";

    private static bool IsStaff(HttpContext http) =>
        http.User.IsInRole(Roles.Teacher) || http.User.IsInRole(Roles.Admin);

    private static bool CanManage(ExamRoom room, HttpContext http) =>
        http.User.IsInRole(Roles.Admin) || room.CreatedBy == UserId(http);

    private static IResult Bad(string message) => Results.BadRequest(new { error = message });

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static string StatusOf(ExamRoom room, DateTime now) =>
        now < room.OpensAt ? "Upcoming" : now > room.ClosesAt ? "Closed" : "Open";

    private static ExamRoomDto RoomDto(ExamRoom room, int questionCount, int attemptCount, DateTime now) => new(
        room.Id, room.Code, room.Title, room.OpensAt, room.ClosesAt, room.DurationMinutes,
        room.ShuffleQuestions, room.ShuffleOptions, room.ShowResultPolicy.ToString(),
        questionCount, attemptCount, StatusOf(room, now), room.CreatedAt);

    private static (string? Text, string? Flags) CorrectAnswerInfo(QuestionSnapshotData data) =>
        data.Type switch
        {
            "SingleChoice" => (data.Options.FirstOrDefault(o => o.Correct)?.Text, null),
            "TrueFalse" => (null, string.Concat(
                data.Options.OrderBy(o => o.Order).Select(o => o.Correct ? "1" : "0"))),
            "NumberInput" => (data.CorrectValue, null),
            _ => (null, null)
        };

    internal static async Task<StudentAttemptDto> BuildAttemptDto(
        AssessmentDbContext db, ExamAttempt attempt, AttemptContext context, bool staff, DateTime now,
        CancellationToken cancellationToken)
    {
        var answers = await AttemptEngine.LoadAnswersAsync(db, attempt.Id, cancellationToken);
        var answerByKey = AttemptEngine.KeyMap(attempt, answers);
        var room = context.Room;

        var parsed = context.Questions;
        var seed = ExamRules.ShuffleSeed(room?.Id ?? attempt.Id, attempt.UserId);
        if (room?.ShuffleQuestions == true)
            parsed = ExamRules.Shuffle(seed, parsed);

        var policy = room?.ShowResultPolicy ?? ShowResultPolicy.Immediate;
        var resultVisible = staff ||
            (attempt.Status == AttemptStatus.Submitted && policy switch
            {
                ShowResultPolicy.AfterClose => room!.ClosesAt <= now,
                ShowResultPolicy.Never => false,
                _ => true
            });

        var questions = new List<StudentQuestionDto>(parsed.Count);
        foreach (var (key, data) in parsed)
        {
            var options = data.Options.OrderBy(o => o.Order).ToList();
            if (data.Type == "SingleChoice" && room?.ShuffleOptions == true)
                options = ExamRules.Shuffle(seed, options);

            answerByKey.TryGetValue(key, out var answer);
            var value = answer?.Value;

            bool? isCorrect = null;
            decimal? points = null;
            string? correctText = null;
            string? correctFlags = null;
            if (resultVisible && attempt.Status == AttemptStatus.Submitted)
            {
                isCorrect = answer?.IsCorrect ?? false;
                points = answer?.PointsEarned ?? 0m;
                (correctText, correctFlags) = CorrectAnswerInfo(data);
            }

            questions.Add(new StudentQuestionDto(
                key,
                data.Type,
                data.Statement,
                data.Type == "NumberInput"
                    ? []
                    : options.Select(o => new StudentOptionDto(o.Order, o.Text)).ToArray(),
                value,
                !string.IsNullOrEmpty(value),
                isCorrect,
                points,
                correctText,
                correctFlags));
        }

        return new StudentAttemptDto(
            attempt.Id,
            room?.Id,
            room?.Title ?? AttemptEngine.MockTitle,
            room?.Code ?? "",
            attempt.Status.ToString(),
            attempt.StartedAt,
            attempt.DeadlineAt,
            attempt.SubmittedAt,
            attempt.AutoSubmitted,
            now,
            (long)Math.Max(0, (attempt.DeadlineAt - now).TotalSeconds),
            resultVisible,
            resultVisible ? attempt.Score : null,
            answers.Count(a => !string.IsNullOrEmpty(a.Value)),
            parsed.Count,
            questions.ToArray());
    }

    private static async Task<IResult> List(AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var userId = UserId(http);
        var admin = http.User.IsInRole(Roles.Admin);

        var roomsQuery = db.Rooms.AsNoTracking();
        if (!admin)
            roomsQuery = roomsQuery.Where(r => r.CreatedBy == userId);
        var rooms = await roomsQuery.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        var roomIds = rooms.Select(r => (int?)r.Id).ToArray();

        var questionCounts = await db.ExamQuestions.AsNoTracking()
            .Where(q => roomIds.Contains(q.RoomId))
            .GroupBy(q => q.RoomId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var attemptCounts = await db.Attempts.AsNoTracking()
            .Where(a => a.RoomId != null && roomIds.Contains(a.RoomId))
            .GroupBy(a => a.RoomId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var questionCountByRoom = questionCounts.ToDictionary(x => x.Key, x => x.Count);
        var attemptCountByRoom = attemptCounts.ToDictionary(x => x.Key, x => x.Count);
        var now = DateTime.UtcNow;

        return Results.Ok(rooms.Select(r => RoomDto(
            r,
            questionCountByRoom.GetValueOrDefault(r.Id),
            attemptCountByRoom.GetValueOrDefault(r.Id),
            now)).ToArray());
    }

    private static async Task<IResult> Create(
        CreateExamRequest body, AssessmentDbContext db, IQuestionReader reader,
        HttpContext http, CancellationToken ct)
    {
        var error = ExamRules.ValidateRoom(
            new RoomDraft(body.Title, body.Password, Utc(body.OpensAt), Utc(body.ClosesAt),
                body.DurationMinutes, body.QuestionIds),
            requirePassword: true);
        if (error is not null)
            return Bad(error);
        if (!Enum.TryParse<ShowResultPolicy>(body.ShowResultPolicy, out var policy) || !Enum.IsDefined(policy))
            return Bad("Chính sách hiện điểm không hợp lệ");

        var userId = UserId(http);
        var questionIds = body.QuestionIds.Distinct().ToArray();
        var snapshots = await reader.GetSnapshotsForStaffAsync(userId, questionIds, ct);
        var byId = snapshots.ToDictionary(s => s.QuestionId);
        if (byId.Count != questionIds.Length)
            return Bad("Có câu hỏi không tồn tại hoặc bạn không có quyền dùng");

        var code = await NewCodeAsync(db, ct);
        var room = new ExamRoom
        {
            Code = code,
            Title = body.Title.Trim(),
            PasswordHash = ExamRules.HashPassword(body.Password),
            CreatedBy = userId,
            OpensAt = Utc(body.OpensAt),
            ClosesAt = Utc(body.ClosesAt),
            DurationMinutes = body.DurationMinutes,
            ShuffleQuestions = body.ShuffleQuestions,
            ShuffleOptions = body.ShuffleOptions,
            ShowResultPolicy = policy,
            CreatedAt = DateTime.UtcNow
        };
        var order = 0;
        foreach (var id in questionIds.OrderBy(id => ExamRules.TypeRank(byId[id].Type)))
        {
            room.Questions.Add(new ExamQuestion
            {
                Order = order++,
                QuestionId = id,
                Snapshot = SnapshotJson.Serialize(byId[id])
            });
        }

        db.Rooms.Add(room);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/exams/{room.Id}", new { room.Id, room.Code });
    }

    private static async Task<string> NewCodeAsync(AssessmentDbContext db, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = ExamRules.NewRoomCode();
            if (!await db.Rooms.AnyAsync(r => r.Code == code, ct))
                return code;
        }
        return ExamRules.NewRoomCode() + Guid.NewGuid().ToString("N")[..4];
    }

    private static async Task<IResult> Detail(int id, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var room = await db.Rooms.AsNoTracking()
            .Include(r => r.Questions)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null)
            return Results.NotFound();
        if (!CanManage(room, http))
            return Results.Forbid();

        var attemptCount = await db.Attempts.AsNoTracking().CountAsync(a => a.RoomId == id, ct);
        var now = DateTime.UtcNow;
        var summaries = room.Questions
            .OrderBy(q => q.Order)
            .Select(q =>
            {
                var data = SnapshotJson.Deserialize(q.Snapshot);
                return new ExamQuestionSummary(q.Id, q.QuestionId, q.Order, data.Type, data.Statement);
            })
            .ToArray();
        return Results.Ok(new ExamDetailDto(
            RoomDto(room, summaries.Length, attemptCount, now), summaries));
    }

    private static async Task<IResult> Update(
        int id, UpdateExamRequest body, AssessmentDbContext db, IQuestionReader reader,
        HttpContext http, CancellationToken ct)
    {
        var room = await db.Rooms.Include(r => r.Questions)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null)
            return Results.NotFound();
        if (!CanManage(room, http))
            return Results.Forbid();

        var newPassword = string.IsNullOrWhiteSpace(body.Password) ? null : body.Password;
        var error = ExamRules.ValidateRoom(
            new RoomDraft(body.Title, newPassword, Utc(body.OpensAt), Utc(body.ClosesAt),
                body.DurationMinutes, body.QuestionIds),
            requirePassword: false);
        if (error is not null)
            return Bad(error);
        if (!Enum.TryParse<ShowResultPolicy>(body.ShowResultPolicy, out var policy) || !Enum.IsDefined(policy))
            return Bad("Chính sách hiện điểm không hợp lệ");

        if (body.QuestionIds is not null)
        {
            var newIds = body.QuestionIds.Distinct().ToArray();
            var currentIds = room.Questions.Select(q => q.QuestionId ?? -1).ToArray();
            var sameSet = newIds.Length == currentIds.Length && newIds.ToHashSet().SetEquals(currentIds);
            var hasAttempts = await db.Attempts.AnyAsync(a => a.RoomId == id, ct);

            if (!sameSet)
            {
                if (hasAttempts)
                    return Bad("Phòng đã có bài làm — không thể đổi danh sách câu hỏi");

                var userId = UserId(http);
                var snapshots = await reader.GetSnapshotsForStaffAsync(userId, newIds, ct);
                var byId = snapshots.ToDictionary(s => s.QuestionId);
                if (byId.Count != newIds.Length)
                    return Bad("Có câu hỏi không tồn tại hoặc bạn không có quyền dùng");

                db.ExamQuestions.RemoveRange(room.Questions);
                room.Questions.Clear();
                var order = 0;
                foreach (var questionId in newIds.OrderBy(qid => ExamRules.TypeRank(byId[qid].Type)))
                {
                    room.Questions.Add(new ExamQuestion
                    {
                        RoomId = room.Id,
                        Order = order++,
                        QuestionId = questionId,
                        Snapshot = SnapshotJson.Serialize(byId[questionId])
                    });
                }
            }
        }

        room.Title = body.Title.Trim();
        if (newPassword is not null)
            room.PasswordHash = ExamRules.HashPassword(newPassword);
        room.OpensAt = Utc(body.OpensAt);
        room.ClosesAt = Utc(body.ClosesAt);
        room.DurationMinutes = body.DurationMinutes;
        room.ShuffleQuestions = body.ShuffleQuestions;
        room.ShuffleOptions = body.ShuffleOptions;
        room.ShowResultPolicy = policy;

        await db.SaveChangesAsync(ct);

        var attemptCount = await db.Attempts.AsNoTracking().CountAsync(a => a.RoomId == id, ct);
        var questionCount = await db.ExamQuestions.AsNoTracking().CountAsync(q => q.RoomId == id, ct);
        return Results.Ok(RoomDto(room, questionCount, attemptCount, DateTime.UtcNow));
    }

    private static async Task<IResult> Close(int id, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null)
            return Results.NotFound();
        if (!CanManage(room, http))
            return Results.Forbid();

        var now = DateTime.UtcNow;
        if (room.ClosesAt > now)
        {
            room.ClosesAt = now;
            await db.SaveChangesAsync(ct);
        }

        var openAttempts = await db.Attempts
            .Include(a => a.Room!)
            .ThenInclude(r => r.Questions)
            .Where(a => a.RoomId == id && a.Status == AttemptStatus.InProgress)
            .ToListAsync(ct);
        foreach (var attempt in openAttempts)
        {
            await ExamGrader.GradeAndSubmitAsync(db, attempt, AttemptEngine.FromRoom(attempt.Room!),
                autoSubmitted: true, now, ct);
        }

        var attemptCount = await db.Attempts.AsNoTracking().CountAsync(a => a.RoomId == id, ct);
        var questionCount = await db.ExamQuestions.AsNoTracking().CountAsync(q => q.RoomId == id, ct);
        return Results.Ok(RoomDto(room, questionCount, attemptCount, now));
    }

    private static async Task<IResult> GetResults(int id, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var room = await db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null)
            return Results.NotFound();
        if (!CanManage(room, http))
            return Results.Forbid();

        var attempts = await db.Attempts.AsNoTracking()
            .Where(a => a.RoomId == id)
            .ToListAsync(ct);
        var attemptIds = attempts.Select(a => a.Id).ToArray();
        var correctCounts = await db.Answers.AsNoTracking()
            .Where(a => attemptIds.Contains(a.AttemptId) && a.IsCorrect == true)
            .GroupBy(a => a.AttemptId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var correctByAttempt = correctCounts.ToDictionary(x => x.Key, x => x.Count);
        var questionCount = await db.ExamQuestions.AsNoTracking().CountAsync(q => q.RoomId == id, ct);

        var now = DateTime.UtcNow;
        var rows = attempts
            .Select(a => new TeacherResultRow(
                a.Id,
                a.StudentName,
                a.Status.ToString(),
                a.Status == AttemptStatus.Submitted ? a.Score : null,
                correctByAttempt.GetValueOrDefault(a.Id),
                questionCount,
                a.AutoSubmitted,
                a.StartedAt,
                a.SubmittedAt))
            .OrderByDescending(r => r.Status == "Submitted")
            .ThenByDescending(r => r.Score)
            .ThenBy(r => r.StartedAt)
            .ToArray();

        var questionCountForRoom = questionCount;
        return Results.Ok(new ExamResultsDto(
            RoomDto(room, questionCountForRoom, attempts.Count, now), rows));
    }

    private static async Task<IResult> StaffAttempt(
        int id, int attemptId, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var room = await db.Rooms.AsNoTracking()
            .Include(r => r.Questions)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null)
            return Results.NotFound();
        if (!CanManage(room, http))
            return Results.Forbid();

        var attempt = await db.Attempts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attemptId && a.RoomId == id, ct);
        if (attempt is null)
            return Results.NotFound();

        var dto = await BuildAttemptDto(db, attempt, AttemptEngine.FromRoom(room), staff: true, DateTime.UtcNow, ct);
        return Results.Ok(dto);
    }

    private static async Task<IResult> Reset(
        int id, int attemptId, AssessmentDbContext db, HttpContext http,
        ILoggerFactory loggerFactory, CancellationToken ct)
    {
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null)
            return Results.NotFound();
        if (!CanManage(room, http))
            return Results.Forbid();

        var attempt = await db.Attempts.FirstOrDefaultAsync(a => a.Id == attemptId && a.RoomId == id, ct);
        if (attempt is null)
            return Results.NotFound();

        db.Attempts.Remove(attempt);
        await db.SaveChangesAsync(ct);

        loggerFactory.CreateLogger("Assessment.Exams").LogInformation(
            "Cho làm lại: xoá attempt {AttemptId} của phòng {RoomId} bởi {UserId}",
            attemptId, id, UserId(http));
        return Results.NoContent();
    }

    private static async Task<IResult> Join(
        string code, JoinRequest body, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var room = await db.Rooms.AsNoTracking()
            .Include(r => r.Questions)
            .FirstOrDefaultAsync(r => r.Code == code.ToUpperInvariant(), ct);
        if (room is null)
            return Bad("Không tìm thấy phòng thi");
        if (!ExamRules.VerifyPassword(body.Password ?? "", room.PasswordHash))
            return Bad("Sai mật khẩu");

        var userId = UserId(http);
        var attempt = await db.Attempts
            .FirstOrDefaultAsync(a => a.RoomId == room.Id && a.UserId == userId, ct);
        if (attempt is null)
        {
            if (now < room.OpensAt)
                return Bad("Phòng chưa mở");
            if (now > room.ClosesAt)
                return Bad("Phòng đã đóng");

            var deadline = now.AddMinutes(room.DurationMinutes);
            if (deadline > room.ClosesAt)
                deadline = room.ClosesAt;

            attempt = new ExamAttempt
            {
                Kind = AttemptKind.Room,
                RoomId = room.Id,
                UserId = userId,
                StudentName = DisplayName(http),
                StartedAt = now,
                DeadlineAt = deadline,
                Status = AttemptStatus.InProgress
            };
            db.Attempts.Add(attempt);
            await db.SaveChangesAsync(ct);
        }

        var context = AttemptEngine.FromRoom(room);
        if (attempt.Status == AttemptStatus.InProgress && ExamRules.IsDue(attempt, room, now))
        {
            await ExamGrader.GradeAndSubmitAsync(db, attempt, context, autoSubmitted: true, now, ct);
        }

        var dto = await BuildAttemptDto(db, attempt, context, IsStaff(http), now, ct);
        return Results.Ok(dto);
    }

    private static async Task<IResult> GetAttempt(int attemptId, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var attempt = await db.Attempts
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt is null)
            return Results.NotFound();
        if (attempt.UserId != UserId(http) && !IsStaff(http))
            return Results.Forbid();

        var context = await AttemptEngine.LoadContextAsync(db, attempt, ct);
        if (attempt.Status == AttemptStatus.InProgress && ExamRules.IsDue(attempt, context.Room, now))
            await ExamGrader.GradeAndSubmitAsync(db, attempt, context, autoSubmitted: true, now, ct);

        var dto = await BuildAttemptDto(db, attempt, context, IsStaff(http), now, ct);
        return Results.Ok(dto);
    }

    private static async Task<IResult> SaveDraft(
        int attemptId, SaveDraftRequest body, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var attempt = await db.Attempts
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt is null)
            return Results.NotFound();
        if (attempt.UserId != UserId(http))
            return Results.Forbid();
        if (attempt.Status != AttemptStatus.InProgress)
            return Results.Conflict(new { error = "Bài đã nộp — không thể sửa đáp án" });

        var context = await AttemptEngine.LoadContextAsync(db, attempt, ct);
        if (ExamRules.IsPastCut(attempt, context.Room, now))
            return Results.Conflict(new { error = "Đã hết thời gian làm bài" });

        var snapshotByKey = context.Questions.ToDictionary(x => x.Key, x => x.Data);

        var incoming = new Dictionary<int, string>();
        foreach (var answer in body.Answers ?? [])
        {
            if (!snapshotByKey.TryGetValue(answer.ExamQuestionId, out var snapshot))
                return Bad("Câu hỏi không thuộc bài làm");
            var value = answer.Value ?? "";
            if (value.Length > 0)
            {
                var error = ExamRules.ValidateAnswerValue(snapshot.Type, value);
                if (error is not null)
                    return Bad(error);
            }
            incoming[answer.ExamQuestionId] = value;
        }

        var existingList = await db.Answers
            .Where(a => a.AttemptId == attempt.Id)
            .ToListAsync(ct);
        var existing = AttemptEngine.KeyMap(attempt, existingList);

        foreach (var (key, value) in incoming)
        {
            if (value.Length == 0)
            {
                if (existing.TryGetValue(key, out var cleared))
                    db.Answers.Remove(cleared);
                continue;
            }

            if (existing.TryGetValue(key, out var stored))
            {
                stored.Value = value;
                stored.UpdatedAt = now;
            }
            else
            {
                var created = new AttemptAnswer
                {
                    AttemptId = attempt.Id,
                    Value = value,
                    UpdatedAt = now
                };
                AttemptEngine.SetKey(created, attempt, key);
                db.Answers.Add(created);
            }
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { savedAt = now });
    }

    private static async Task<IResult> Submit(int attemptId, AssessmentDbContext db, HttpContext http, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var attempt = await db.Attempts
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt is null)
            return Results.NotFound();
        if (attempt.UserId != UserId(http))
            return Results.Forbid();
        if (attempt.Status == AttemptStatus.Submitted)
            return Results.Conflict(new { error = "Bài đã nộp" });

        var context = await AttemptEngine.LoadContextAsync(db, attempt, ct);
        var auto = ExamRules.IsPastCut(attempt, context.Room, now);
        await ExamGrader.GradeAndSubmitAsync(db, attempt, context, auto, now, ct);

        var dto = await BuildAttemptDto(db, attempt, context, IsStaff(http), now, ct);
        return Results.Ok(dto);
    }
}
