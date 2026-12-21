using System.Text.Json;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Assessment;

internal static class SnapshotJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(QuestionSnapshotData snapshot) =>
        JsonSerializer.Serialize(snapshot, Options);

    public static QuestionSnapshotData Deserialize(string json) =>
        JsonSerializer.Deserialize<QuestionSnapshotData>(json, Options)
        ?? throw new InvalidOperationException("Snapshot câu hỏi hỏng");

    public static string SerializeSet(IReadOnlyList<QuestionSnapshotData> set) =>
        JsonSerializer.Serialize(set, Options);

    public static List<QuestionSnapshotData> DeserializeSet(string json) =>
        JsonSerializer.Deserialize<List<QuestionSnapshotData>>(json, Options)
        ?? throw new InvalidOperationException("QuestionSet của attempt hỏng");
}
