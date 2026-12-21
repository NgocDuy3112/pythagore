using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Pythagore.BuildingBlocks;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Assessment;

public record MockSummary(
    int AttemptsUsedToday, int Limit, int PoolTotal,
    int SingleChoice, int TrueFalse, int NumberInput, bool Enabled);

public static class MockEndpoints
{
    public static IEndpointRouteBuilder MapMockEndpoints(this IEndpointRouteBuilder app)
    {
        var mock = app.MapGroup("/api/mock").RequireAuthorization();
        mock.MapGet("/summary", Summary);
        mock.MapPost("/attempts", Start);
        return app;
    }

    private static string UserId(HttpContext http) =>
        http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    private static string DisplayName(HttpContext http) =>
        http.User.FindFirstValue("display_name")
        ?? http.User.FindFirstValue(ClaimTypes.Name)
        ?? "";

    private static IResult Bad(string message) => Results.BadRequest(new { error = message });

    private static int Limit(IConfiguration config) =>
        int.TryParse(config["Mock:AttemptsPerDay"], out var value) && value > 0
            ? value
            : ExamRules.MockAttemptsPerDayDefault;

    private static int DurationMinutes(IConfiguration config) =>
        int.TryParse(config["Mock:DurationMinutes"], out var value) && value >= 0
            ? value
            : ExamRules.MockDurationMinutes;

    private static async Task<int> UsedTodayAsync(AssessmentDbContext db, string userId, DateTime now, CancellationToken ct)
    {
        var dayStart = ExamRules.VnDayStartUtc(now);
        return await db.Attempts.AsNoTracking().CountAsync(
            a => a.Kind == AttemptKind.Mock && a.UserId == userId && a.StartedAt >= dayStart, ct);
    }

    private static async Task<IResult> Summary(
        AssessmentDbContext db, IQuestionReader reader, IConfiguration config,
        HttpContext http, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var used = await UsedTodayAsync(db, UserId(http), now, ct);
        var counts = await reader.GetPublicCountsAsync(ct);
        counts.TryGetValue("SingleChoice", out var sc);
        counts.TryGetValue("TrueFalse", out var tf);
        counts.TryGetValue("NumberInput", out var ni);
        var total = sc + tf + ni;
        var limit = Limit(config);
        return Results.Ok(new MockSummary(used, limit, total, sc, tf, ni, total > 0));
    }

    private static async Task<IResult> Start(
        AssessmentDbContext db, IQuestionReader reader, IConfiguration config,
        HttpContext http, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var userId = UserId(http);
        var limit = Limit(config);
        var used = await UsedTodayAsync(db, userId, now, ct);
        if (used >= limit)
            return Results.Conflict(new
            {
                error = $"Đã dùng hết {limit} lần thi thử hôm nay",
                attemptsUsedToday = used,
                limit
            });

        var set = new List<QuestionSnapshotData>();
        foreach (var (type, quota) in ExamRules.MockStructure)
        {
            var pool = await reader.GetPublicSnapshotsAsync(type, ct);
            if (pool.Count == 0)
                continue;
            var picked = ExamRules.Shuffle(Random.Shared.Next(), pool)
                .Take(Math.Min(quota, pool.Count));
            set.AddRange(picked);
        }
        if (set.Count == 0)
            return Bad("Chưa có câu hỏi Public trong ngân hàng");

        var attempt = new ExamAttempt
        {
            Kind = AttemptKind.Mock,
            RoomId = null,
            UserId = userId,
            StudentName = DisplayName(http),
            StartedAt = now,
            DeadlineAt = now.AddMinutes(DurationMinutes(config)),
            Status = AttemptStatus.InProgress,
            QuestionSet = SnapshotJson.SerializeSet(set)
        };
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync(ct);

        var context = AttemptEngine.FromMockSet(set);
        var dto = await ExamEndpoints.BuildAttemptDto(db, attempt, context, staff: false, now, ct);
        return Results.Ok(dto);
    }
}
