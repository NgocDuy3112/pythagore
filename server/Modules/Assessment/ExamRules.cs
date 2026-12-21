using System.Security.Cryptography;
using System.Text;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Module.Assessment;

public record RoomDraft(
    string? Title,
    string? Password,
    DateTime OpensAt,
    DateTime ClosesAt,
    int DurationMinutes,
    int[]? QuestionIds);

public static class ExamRules
{
    public const int SubmitGraceSeconds = 10;
    public const int JoinRateLimitPerMinute = 5;

    private static readonly decimal[] TrueFalseTable = [0m, 0.1m, 0.25m, 0.5m, 1m];

    public static string NormalizeAnswer(string value) =>
        QuestionRules.NormalizeAnswer(value);

    public static int TypeRank(string type) =>
        Enum.TryParse<QuestionType>(type, out var parsed) && Enum.IsDefined(parsed)
            ? QuestionRules.TypeOrder(parsed)
            : int.MaxValue;

    public static decimal MaxPoints(string type) => type switch
    {
        "SingleChoice" => 0.25m,
        "TrueFalse" => 1m,
        "NumberInput" => 0.5m,
        _ => 0m
    };

    public static (bool Correct, decimal Points) Grade(QuestionSnapshotData question, string? value)
    {
        var max = MaxPoints(question.Type);
        if (string.IsNullOrEmpty(value))
            return (false, 0m);

        switch (question.Type)
        {
            case "SingleChoice":
            {
                var correct = question.Options.FirstOrDefault(o => o.Correct);
                var ok = correct is not null &&
                         int.TryParse(value, out var selected) &&
                         selected == correct.Order;
                return (ok, ok ? max : 0m);
            }
            case "TrueFalse":
            {
                if (value.Length != 4 || value.Any(c => c is not ('0' or '1' or '-')))
                    return (false, 0m);
                var options = question.Options.OrderBy(o => o.Order).ToArray();
                if (options.Length != 4)
                    return (false, 0m);
                var hits = 0;
                for (var i = 0; i < 4; i++)
                {
                    var answered = value[i] is '0' or '1';
                    if (answered && (value[i] == '1') == options[i].Correct)
                        hits++;
                }
                var points = TrueFalseTable[hits];
                return (hits == 4, points);
            }
            case "NumberInput":
            {
                var expected = question.CorrectValue ?? "";
                var ok = NormalizeAnswer(value) == NormalizeAnswer(expected);
                return (ok, ok ? max : 0m);
            }
            default:
                return (false, 0m);
        }
    }

    public static decimal ComputeScore(decimal earned, decimal max) =>
        max <= 0 ? 0m : Math.Round(earned / max * 10m, 2, MidpointRounding.AwayFromZero);

    public static string? ValidateAnswerValue(string type, string value) => type switch
    {
        "SingleChoice" =>
            int.TryParse(value, out var key) && key is >= 0 and <= 3
                ? null
                : "Đáp án trắc nghiệm không hợp lệ",
        "TrueFalse" =>
            value.Length == 4 && value.All(c => c is '0' or '1' or '-')
                ? null
                : "Đáp án Đúng/Sai không hợp lệ",
        "NumberInput" =>
            value.Trim().Length is >= 1 and <= 50
                ? null
                : "Trả lời ngắn tối đa 50 ký tự",
        _ => "Kiểu câu hỏi không hợp lệ"
    };

    public static string? ValidateRoom(RoomDraft draft, bool requirePassword)
    {
        var title = draft.Title?.Trim() ?? "";
        if (title.Length is < 1 or > 200)
            return "Tên phòng 1–200 ký tự";
        if (requirePassword && string.IsNullOrEmpty(draft.Password))
            return "Phòng thi phải có mật khẩu";
        if (draft.Password is { Length: > 128 })
            return "Mật khẩu tối đa 128 ký tự";
        if (draft.ClosesAt <= draft.OpensAt)
            return "Giờ đóng phải sau giờ mở";
        if (draft.DurationMinutes is < 1 or > 480)
            return "Thời lượng 1–480 phút";
        if (draft.QuestionIds is not { Length: > 0 })
            return "Phòng thi phải có ít nhất 1 câu";
        if (draft.QuestionIds.Length > 200)
            return "Tối đa 200 câu mỗi phòng";
        if (draft.QuestionIds.Distinct().Count() != draft.QuestionIds.Length)
            return "Danh sách câu hỏi có câu trùng";
        return null;
    }

    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 16);
        return $"pbkdf2$100000${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public static bool VerifyPassword(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2")
            return false;
        if (!int.TryParse(parts[1], out var iterations) || iterations < 1)
            return false;
        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static int ShuffleSeed(int roomId, string userId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{roomId}:{userId}"));
        return BitConverter.ToInt32(hash, 0);
    }

    public static List<T> Shuffle<T>(int seed, IEnumerable<T> items)
    {
        var list = items.ToList();
        var rng = new Random(seed);
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    public const int MockDurationMinutes = 90;
    public const int MockAttemptsPerDayDefault = 2;

    public static readonly (string Type, int Quota)[] MockStructure =
    [
        ("SingleChoice", 12),
        ("TrueFalse", 4),
        ("NumberInput", 6)
    ];

    public static DateTime VnDayStartUtc(DateTime utcNow) =>
        utcNow.AddHours(7).Date.AddHours(-7);

    public static bool IsDue(ExamAttempt attempt, ExamRoom? room, DateTime now) =>
        attempt.DeadlineAt <= now || (room is not null && room.ClosesAt <= now);

    public static bool IsPastCut(ExamAttempt attempt, ExamRoom? room, DateTime now) =>
        attempt.DeadlineAt + TimeSpan.FromSeconds(SubmitGraceSeconds) <= now ||
        (room is not null && room.ClosesAt + TimeSpan.FromSeconds(SubmitGraceSeconds) <= now);

    public static string NewRoomCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var bytes = RandomNumberGenerator.GetBytes(6);
        var chars = bytes.Select(b => alphabet[b % alphabet.Length]).ToArray();
        return new string(chars);
    }
}
