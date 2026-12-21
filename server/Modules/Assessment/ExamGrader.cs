using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Pythagore.Module.Assessment;

internal static class ExamGrader
{
    public static async Task GradeAndSubmitAsync(
        AssessmentDbContext db,
        ExamAttempt attempt,
        AttemptContext context,
        bool autoSubmitted,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (attempt.Status == AttemptStatus.Submitted)
            return;

        var answers = await db.Answers
            .Where(a => a.AttemptId == attempt.Id)
            .ToListAsync(cancellationToken);
        var byKey = AttemptEngine.KeyMap(attempt, answers);

        var earned = 0m;
        var max = 0m;
        foreach (var (key, snapshot) in context.Questions)
        {
            var questionMax = ExamRules.MaxPoints(snapshot.Type);
            max += questionMax;

            if (!byKey.TryGetValue(key, out var answer))
                continue;

            var (correct, points) = ExamRules.Grade(snapshot, answer.Value);
            answer.IsCorrect = correct;
            answer.PointsEarned = points;
            answer.UpdatedAt = now;
            earned += points;
        }

        attempt.Score = ExamRules.ComputeScore(earned, max);
        attempt.Status = AttemptStatus.Submitted;
        attempt.SubmittedAt = now;
        attempt.AutoSubmitted = autoSubmitted;
        await db.SaveChangesAsync(cancellationToken);
    }

    public static async Task<int> SweepDueAsync(AssessmentDbContext db, DateTime now, ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var dueRooms = await db.Attempts
            .Include(a => a.Room)
            .ThenInclude(r => r!.Questions)
            .Where(a => a.Status == AttemptStatus.InProgress && a.RoomId != null &&
                        (a.DeadlineAt <= now || a.Room!.ClosesAt <= now))
            .ToListAsync(cancellationToken);

        var dueMocks = await db.Attempts
            .Where(a => a.Status == AttemptStatus.InProgress && a.RoomId == null &&
                        a.DeadlineAt <= now)
            .ToListAsync(cancellationToken);

        var swept = 0;
        foreach (var attempt in dueRooms)
        {
            await GradeAndSubmitAsync(db, attempt, AttemptEngine.FromRoom(attempt.Room!),
                autoSubmitted: true, now, cancellationToken);
            logger?.LogInformation("Tự nộp attempt {AttemptId} (room {RoomId}, HS {StudentName})",
                attempt.Id, attempt.RoomId, attempt.StudentName);
            swept++;
        }

        foreach (var attempt in dueMocks)
        {
            var context = await AttemptEngine.LoadContextAsync(db, attempt, cancellationToken);
            await GradeAndSubmitAsync(db, attempt, context, autoSubmitted: true, now, cancellationToken);
            logger?.LogInformation("Tự nộp thi thử {AttemptId} (HS {StudentName})",
                attempt.Id, attempt.StudentName);
            swept++;
        }

        return swept;
    }
}
