namespace Pythagore.Module.QuestionBank;

public sealed record QuestionOptionSnapshot(int Order, string Text, bool Correct);

public sealed record QuestionSnapshotData(
    int QuestionId,
    string Type,
    string Statement,
    string? Solution,
    string? CorrectValue,
    QuestionOptionSnapshot[] Options);

public interface IQuestionReader
{
    Task<IReadOnlyList<QuestionSnapshotData>> GetSnapshotsForStaffAsync(
        string userId, IReadOnlyCollection<int> questionIds, CancellationToken cancellationToken = default);

    Task<Dictionary<string, int>> GetPublicCountsAsync(CancellationToken cancellationToken = default);

    Task<List<QuestionSnapshotData>> GetPublicSnapshotsAsync(
        string type, CancellationToken cancellationToken = default);

    Task<Dictionary<int, QuestionDomain>> GetDomainsAsync(
        IEnumerable<int> questionIds, CancellationToken cancellationToken = default);
}
