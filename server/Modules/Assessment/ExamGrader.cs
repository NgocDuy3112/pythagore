using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Pythagore.Module.Assessment;

internal static class ExamGrader
{
    public static async Task GradeAndSubmitAsync(
        AssessmentDbContext db,
        ExamAttempt attempt,
        ExamRoom room,
        bool autoSubmitted,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (attempt.Status == AttemptStatus.Submitted)
            return;

        var answers = await db.Answers
            .Where(a => a.AttemptId == attempt.Id)
            .ToListAsync(cancellationToken);
        var byQuestion = answers.ToDictionary(a => a.ExamQuestionId);

        var earned = 0m;
        var max = 0m;
        foreach (var examQuestion in room.Questions)
        {
            var snapshot = SnapshotJson.Deserialize(examQuestion.Snapshot);
            var questionMax = ExamRules.MaxPoints(snapshot.Type);
            max += questionMax;

            if (!byQuestion.TryGetValue(examQuestion.Id, out var answer))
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
        var due = await db.Attempts
            .Include(a => a.Room!)
            .ThenInclude(r => r.Questions)
            .Where(a => a.Status == AttemptStatus.InProgress &&
                        (a.DeadlineAt <= now || a.Room!.ClosesAt <= now))
            .ToListAsync(cancellationToken);

        foreach (var attempt in due)
        {
            await GradeAndSubmitAsync(db, attempt, attempt.Room!, autoSubmitted: true, now, cancellationToken);
            logger?.LogInformation("Tự nộp attempt {AttemptId} (room {RoomId}, HS {StudentName})",
                attempt.Id, attempt.RoomId, attempt.StudentName);
        }
        return due.Count;
    }
}
