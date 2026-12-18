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
}
