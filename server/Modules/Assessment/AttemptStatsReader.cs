using Microsoft.EntityFrameworkCore;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Assessment;

public record FirstAttemptAnswer(int QuestionId, bool IsCorrect, DateTime AnsweredAt);

public interface IAttemptStatsReader
{
    Task<IReadOnlyList<FirstAttemptAnswer>> GetFirstAnswersAsync(
        string userId, CancellationToken cancellationToken = default);
}

public sealed class AttemptStatsReader(AssessmentDbContext db) : IAttemptStatsReader
{
    public async Task<IReadOnlyList<FirstAttemptAnswer>> GetFirstAnswersAsync(
        string userId, CancellationToken cancellationToken = default)
    {
        var attempts = await db.Attempts.AsNoTracking()
            .Include(a => a.Room)
            .ThenInclude(r => r!.Questions)
            .Where(a => a.UserId == userId && a.Status == AttemptStatus.Submitted)
            .OrderBy(a => a.StartedAt)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, FirstAttemptAnswer>();
        foreach (var attempt in attempts)
        {
            var graded = await db.Answers.AsNoTracking()
                .Where(a => a.AttemptId == attempt.Id && a.IsCorrect != null)
                .ToListAsync(cancellationToken);
            if (graded.Count == 0)
                continue;

            if (attempt.Kind == AttemptKind.Mock)
            {
                var set = SnapshotJson.DeserializeSet(attempt.QuestionSet!);
                var byIndex = graded
                    .Where(a => a.QuestionIndex != null)
                    .ToDictionary(a => a.QuestionIndex!.Value);
                for (var i = 0; i < set.Count; i++)
                {
                    if (byIndex.TryGetValue(i, out var answer))
                        result.TryAdd(set[i].QuestionId,
                            new FirstAttemptAnswer(set[i].QuestionId, answer.IsCorrect == true, answer.UpdatedAt));
                }
            }
            else if (attempt.Room is not null)
            {
                var byKey = graded
                    .Where(a => a.ExamQuestionId != null)
                    .ToDictionary(a => a.ExamQuestionId!.Value);
                foreach (var examQuestion in attempt.Room.Questions)
                {
                    if (examQuestion.QuestionId is not int questionId)
                        continue;
                    if (byKey.TryGetValue(examQuestion.Id, out var answer))
                        result.TryAdd(questionId,
                            new FirstAttemptAnswer(questionId, answer.IsCorrect == true, answer.UpdatedAt));
                }
            }
        }

        return result.Values.ToList();
    }
}
