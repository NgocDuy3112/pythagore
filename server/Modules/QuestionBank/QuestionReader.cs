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

        return questions.Select(Map).ToList();
    }

    public async Task<Dictionary<string, int>> GetPublicCountsAsync(CancellationToken cancellationToken = default)
    {
        var groups = await db.Questions.AsNoTracking()
            .Where(q => q.Visibility == QuestionVisibility.Public)
            .GroupBy(q => q.Type)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return groups.ToDictionary(g => g.Type.ToString(), g => g.Count);
    }

    public async Task<List<QuestionSnapshotData>> GetPublicSnapshotsAsync(
        string type, CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<QuestionType>(type, out var parsed) || !Enum.IsDefined(parsed))
            return [];

        var questions = await db.Questions.AsNoTracking()
            .Include(q => q.Options)
            .Where(q => q.Visibility == QuestionVisibility.Public && q.Type == parsed)
            .ToListAsync(cancellationToken);
        return questions.Select(Map).ToList();
    }

    public async Task<Dictionary<int, QuestionDomain>> GetDomainsAsync(
        IEnumerable<int> questionIds, CancellationToken cancellationToken = default)
    {
        var ids = questionIds.Distinct().ToArray();
        if (ids.Length == 0)
            return [];
        return await db.Questions.AsNoTracking()
            .Where(q => ids.Contains(q.Id))
            .ToDictionaryAsync(q => q.Id, q => q.Domain, cancellationToken);
    }

    private static QuestionSnapshotData Map(Question q) => new(
        q.Id,
        q.Type.ToString(),
        q.Statement,
        q.Solution,
        q.CorrectValue,
        q.Options
            .OrderBy(o => o.Order)
            .Select(o => new QuestionOptionSnapshot(o.Order, o.Text, o.CorrectFlag))
            .ToArray());
}
