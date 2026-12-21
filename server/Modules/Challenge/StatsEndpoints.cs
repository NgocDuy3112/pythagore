using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pythagore.Module.Assessment;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Challenge;

public record OverallStatDto(int Total, int Correct, int Percent);

public record DomainStatDto(string Domain, int Total, int Correct, int Percent, string Mastery);

public record WeekStatDto(string WeekStart, int Total, int Correct);

public record StatsDto(OverallStatDto Overall, DomainStatDto[] Domains, WeekStatDto[] Weekly);

public static class StatsEndpoints
{
    public static IEndpointRouteBuilder MapChallengeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/me/stats", GetStats).RequireAuthorization();
        return app;
    }

    private static DateOnly VnMondayOf(DateTime utc)
    {
        var vn = utc.AddHours(7);
        var day = DateOnly.FromDateTime(vn);
        return day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
    }

    private static async Task<IResult> GetStats(
        ChallengeDbContext db, IAttemptStatsReader attemptReader, IQuestionReader questionReader,
        HttpContext http, CancellationToken ct)
    {
        var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        var now = DateTime.UtcNow;

        var attemptRows = await attemptReader.GetFirstAnswersAsync(userId, ct);
        var challengeRows = await db.Answers.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => new FirstAttemptAnswer(a.QuestionId, a.IsCorrect, a.AnsweredAt))
            .ToListAsync(ct);

        var merged = new Dictionary<int, FirstAttemptAnswer>();
        foreach (var row in attemptRows.Concat(challengeRows).OrderBy(r => r.AnsweredAt))
            merged.TryAdd(row.QuestionId, row);

        var domains = await questionReader.GetDomainsAsync(merged.Keys, ct);
        var known = merged.Values.Where(r => domains.ContainsKey(r.QuestionId)).ToList();

        var overall = new OverallStatDto(
            known.Count,
            known.Count(r => r.IsCorrect),
            known.Count == 0 ? 0 : (int)Math.Round(known.Count(r => r.IsCorrect) * 100.0 / known.Count));

        var domainStats = known
            .GroupBy(r => domains[r.QuestionId])
            .Select(g =>
            {
                var total = g.Count();
                var correct = g.Count(r => r.IsCorrect);
                var percent = (int)Math.Round(correct * 100.0 / total);
                var mastery = percent >= 80 ? "Mastered" : percent >= 50 ? "Progressing" : "Practice";
                return new DomainStatDto(g.Key.ToString(), total, correct, percent, mastery);
            })
            .OrderBy(d => d.Domain, StringComparer.Ordinal)
            .ToArray();

        var thisMonday = VnMondayOf(now);
        var weekStarts = Enumerable.Range(0, 8).Select(i => thisMonday.AddDays(-7 * i)).ToArray();
        var weekIndex = weekStarts.Select((w, i) => (w, i)).ToDictionary(x => x.w, x => x.i);
        var weekTotal = new int[8];
        var weekCorrect = new int[8];
        foreach (var row in known)
        {
            if (weekIndex.TryGetValue(VnMondayOf(row.AnsweredAt), out var index))
            {
                weekTotal[index]++;
                if (row.IsCorrect)
                    weekCorrect[index]++;
            }
        }
        var weekly = Enumerable.Range(0, 8)
            .Select(i => new WeekStatDto(weekStarts[i].ToString("yyyy-MM-dd"), weekTotal[i], weekCorrect[i]))
            .ToArray();

        return Results.Ok(new StatsDto(overall, domainStats, weekly));
    }
}
