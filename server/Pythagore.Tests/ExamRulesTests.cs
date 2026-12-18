using Pythagore.Module.Assessment;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Tests;

public class ExamRulesTests
{
    private static QuestionSnapshotData ScSnapshot(int correctOrder) => new(
        1, "SingleChoice", "statement", null, null,
        [
            new QuestionOptionSnapshot(0, "A", correctOrder == 0),
            new QuestionOptionSnapshot(1, "B", correctOrder == 1),
            new QuestionOptionSnapshot(2, "C", correctOrder == 2),
            new QuestionOptionSnapshot(3, "D", correctOrder == 3)
        ]);

    private static QuestionSnapshotData TfSnapshot(string flags) => new(
        2, "TrueFalse", "ngữ cảnh", null, null,
        flags.Select((c, i) => new QuestionOptionSnapshot(i, $"ý {i + 1}", c == '1')).ToArray());

    private static QuestionSnapshotData NiSnapshot(string answer) =>
        new(3, "NumberInput", "câu điền số", null, answer, []);

    [Fact]
    public void SingleChoice_correct_scores_quarter_and_wrong_scores_zero()
    {
        var question = ScSnapshot(correctOrder: 2);

        var correct = ExamRules.Grade(question, "2");
        var wrong = ExamRules.Grade(question, "1");
        var empty = ExamRules.Grade(question, null);

        Assert.Equal((true, 0.25m), correct);
        Assert.Equal((false, 0m), wrong);
        Assert.Equal((false, 0m), empty);
    }

    [Theory]
    [InlineData("1111", 4, true, 1)]
    [InlineData("1110", 3, false, 0.5)]
    [InlineData("1100", 2, false, 0.25)]
    [InlineData("1000", 1, false, 0.1)]
    [InlineData("0000", 0, false, 0)]
    [InlineData("1---", 1, false, 0.1)]
    [InlineData("--1-", 1, false, 0.1)]
    public void TrueFalse_scores_nonlinear_by_correct_count(
        string value, int hits, bool fullyCorrect, decimal expected)
    {
        var question = TfSnapshot("1111");

        var (correct, points) = ExamRules.Grade(question, value);

        Assert.Equal(fullyCorrect, correct);
        Assert.Equal(expected, points);
        Assert.Equal(hits, value.Zip("1111").Count(p => p.First == p.Second));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("111")]
    [InlineData("11101")]
    [InlineData("1112")]
    [InlineData("11-2")]
    [InlineData("--")]
    public void TrueFalse_rejects_malformed_values(string? value)
    {
        var (correct, points) = ExamRules.Grade(TfSnapshot("1111"), value);

        Assert.False(correct);
        Assert.Equal(0m, points);
    }

    [Theory]
    [InlineData("0,5", "0.5", true)]
    [InlineData(" 1 000 ", "1000", true)]
    [InlineData("0.50", "0.5", false)]
    [InlineData("1/2", "0.5", false)]
    [InlineData("1 / 2", "1/2", true)]
    public void NumberInput_compares_normalized_strings(string value, string expected, bool ok)
    {
        var question = NiSnapshot(expected);

        var (correct, points) = ExamRules.Grade(question, value);

        Assert.Equal(ok, correct);
        Assert.Equal(ok ? 0.5m : 0m, points);
    }

    [Fact]
    public void NumberInput_empty_value_is_wrong()
    {
        var (correct, points) = ExamRules.Grade(NiSnapshot("0.5"), null);

        Assert.False(correct);
        Assert.Equal(0m, points);
    }

    [Theory]
    [InlineData(1.75, 1.75, 10)]
    [InlineData(1.25, 1.75, 7.14)]
    [InlineData(1, 3, 3.33)]
    [InlineData(0, 1.75, 0)]
    [InlineData(0, 0, 0)]
    public void Score_is_ratio_times_ten_rounded_to_two_decimals(decimal earned, decimal max, decimal expected)
    {
        Assert.Equal(expected, ExamRules.ComputeScore(earned, max));
    }

    [Theory]
    [InlineData("SingleChoice", 0.25)]
    [InlineData("TrueFalse", 1)]
    [InlineData("NumberInput", 0.5)]
    [InlineData("Unknown", 0)]
    public void MaxPoints_follows_question_bank_scale(string type, decimal expected)
    {
        Assert.Equal(expected, ExamRules.MaxPoints(type));
    }

    [Fact]
    public void Shuffle_is_deterministic_per_seed()
    {
        var items = Enumerable.Range(1, 12).ToArray();

        var first = ExamRules.Shuffle(12345, items);
        var second = ExamRules.Shuffle(12345, items);

        Assert.Equal(first, second);
        Assert.Equal(items.OrderBy(x => x), first.OrderBy(x => x));
    }

    [Fact]
    public void Different_students_get_different_seeds_and_orders()
    {
        var seedA = ExamRules.ShuffleSeed(7, "user-a");
        var seedB = ExamRules.ShuffleSeed(7, "user-b");
        var items = Enumerable.Range(1, 12).ToArray();

        Assert.Equal(seedA, ExamRules.ShuffleSeed(7, "user-a"));
        Assert.NotEqual(seedA, seedB);
        Assert.NotEqual(ExamRules.Shuffle(seedA, items), ExamRules.Shuffle(seedB, items));
    }

    [Theory]
    [InlineData("SingleChoice", "0", true)]
    [InlineData("SingleChoice", "3", true)]
    [InlineData("SingleChoice", "4", false)]
    [InlineData("SingleChoice", "A", false)]
    [InlineData("TrueFalse", "1010", true)]
    [InlineData("TrueFalse", "101", false)]
    [InlineData("TrueFalse", "10101", false)]
    [InlineData("TrueFalse", "10a0", false)]
    [InlineData("NumberInput", "42", true)]
    [InlineData("NumberInput", "", false)]
    [InlineData("NumberInput", "   ", false)]
    public void Answer_value_validation_by_type(string type, string value, bool ok)
    {
        Assert.Equal(ok, ExamRules.ValidateAnswerValue(type, value) is null);
    }

    [Fact]
    public void NumberInput_rejects_over_50_chars()
    {
        var value = new string('9', 51);

        Assert.NotNull(ExamRules.ValidateAnswerValue("NumberInput", value));
        Assert.Null(ExamRules.ValidateAnswerValue("NumberInput", new string('9', 50)));
    }

    [Fact]
    public void Password_hash_roundtrips_and_rejects_wrong_password()
    {
        var hash = ExamRules.HashPassword("mat-khau-mạnh");

        Assert.True(ExamRules.VerifyPassword("mat-khau-mạnh", hash));
        Assert.False(ExamRules.VerifyPassword("sai", hash));
        Assert.False(ExamRules.VerifyPassword("mat-khau-mạnh", "không-phai-hash"));
        Assert.False(ExamRules.VerifyPassword("mat-khau-mạnh", "pbkdf2$1$bad$bad"));
    }

    [Fact]
    public void Room_validation_catches_bad_input()
    {
        var ids = new[] { 1, 2 };
        var valid = new RoomDraft("Đề thi giữa kỳ", "mat-khau",
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Utc), 45, ids);

        Assert.Null(ExamRules.ValidateRoom(valid, requirePassword: true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { Title = "" }, true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { Title = new string('x', 201) }, true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { Password = null }, true));
        Assert.Null(ExamRules.ValidateRoom(valid with { Password = null }, false));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { Password = new string('x', 129) }, false));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { OpensAt = valid.ClosesAt }, true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { DurationMinutes = 0 }, true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { DurationMinutes = 481 }, true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { QuestionIds = [] }, true));
        Assert.NotNull(ExamRules.ValidateRoom(valid with { QuestionIds = [1, 1] }, true));
    }
}
