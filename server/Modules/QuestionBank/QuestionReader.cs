using Microsoft.EntityFrameworkCore;

namespace Pythagore.Module.QuestionBank;

public sealed class QuestionReader(QuestionBankDbContext db) : IQuestionReader
{
    public async Task<IReadOnlyList<QuestionSnapshotData>> GetSnapshotsForStaffAsync(
        string userId, IReadOnlyCollection<int> questionIds, CancellationToken cancellationToken = default)
    {
        var ids = questionIds.Distinct().ToArray();
        if (ids.Length == 0)
            return [];

        var questions = await db.Questions.AsNoTracking()
            .Include(q => q.Options)
            .Where(q => ids.Contains(q.Id) &&
                        (q.CreatedBy == userId || q.Visibility == QuestionVisibility.Public))
            .ToListAsync(cancellationToken);

        return questions
            .Select(q => new QuestionSnapshotData(
                q.Id,
                q.Type.ToString(),
                q.Statement,
                q.Solution,
                q.CorrectValue,
                q.Options
                    .OrderBy(o => o.Order)
                    .Select(o => new QuestionOptionSnapshot(o.Order, o.Text, o.CorrectFlag))
                    .ToArray()))
            .ToList();
    }
}
