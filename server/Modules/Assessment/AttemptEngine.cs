using Microsoft.EntityFrameworkCore;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Assessment;

internal sealed record AttemptContext(
    ExamRoom? Room,
    List<(int Key, QuestionSnapshotData Data)> Questions);

internal static class AttemptEngine
{
    public const string MockTitle = "Thi thử tốt nghiệp THPT2025";

    public static AttemptContext FromRoom(ExamRoom room) => new(
        room,
        room.Questions
            .OrderBy(q => q.Order)
            .Select(q => (q.Id, SnapshotJson.Deserialize(q.Snapshot)))
            .ToList());

    public static AttemptContext FromMockSet(List<QuestionSnapshotData> set) => new(
        null,
        set.Select((data, index) => (index, data)).ToList());

    public static async Task<AttemptContext> LoadContextAsync(
        AssessmentDbContext db, ExamAttempt attempt, CancellationToken ct)
    {
        if (attempt.Kind == AttemptKind.Mock)
            return FromMockSet(SnapshotJson.DeserializeSet(attempt.QuestionSet!));

        var room = await db.Rooms.AsNoTracking()
            .Include(r => r.Questions)
            .FirstOrDefaultAsync(r => r.Id == attempt.RoomId, ct)
            ?? throw new InvalidOperationException($"Attempt {attempt.Id} thiếu phòng thi");
        return FromRoom(room);
    }

    public static async Task<List<AttemptAnswer>> LoadAnswersAsync(
        AssessmentDbContext db, int attemptId, CancellationToken ct) =>
        await db.Answers.AsNoTracking()
            .Where(a => a.AttemptId == attemptId)
            .ToListAsync(ct);

    public static Dictionary<int, AttemptAnswer> KeyMap(
        ExamAttempt attempt, IEnumerable<AttemptAnswer> answers) =>
        attempt.Kind == AttemptKind.Mock
            ? answers.Where(a => a.QuestionIndex is not null)
                .ToDictionary(a => a.QuestionIndex!.Value)
            : answers.Where(a => a.ExamQuestionId is not null)
                .ToDictionary(a => a.ExamQuestionId!.Value);

    public static void SetKey(AttemptAnswer answer, ExamAttempt attempt, int key)
    {
        if (attempt.Kind == AttemptKind.Mock)
        {
            answer.QuestionIndex = key;
            answer.ExamQuestionId = null;
        }
        else
        {
            answer.ExamQuestionId = key;
            answer.QuestionIndex = null;
        }
    }
}
