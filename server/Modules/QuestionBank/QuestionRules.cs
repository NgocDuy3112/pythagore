using System.Text.RegularExpressions;

namespace Pythagore.Module.QuestionBank;

public record OptionDraft(string Text, bool Correct);

public record QuestionDraft(
    string? Type,
    string? Domain,
    string? Statement,
    string? Solution,
    string? CorrectValue,
    string? Difficulty,
    string? Visibility,
    int? FolderId,
    OptionDraft[]? Options);

public static class QuestionRules
{
    public static readonly string[] AllowedImageExtensions = [".png", ".jpg", ".jpeg", ".webp"];
    private const long MaxImageBytes = 2 * 1024 * 1024;

    private static readonly Dictionary<string, string> ImageMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp"
    };

    public static string NormalizeAnswer(string value) =>
        Regex.Replace(value.Trim(), @"\s+", "").Replace(",", ".");

    public static int TypeOrder(QuestionType type) => type switch
    {
        QuestionType.SingleChoice => 0,
        QuestionType.TrueFalse => 1,
        _ => 2
    };

    public static string? Validate(QuestionDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Statement))
            return "Thiếu nội dung câu hỏi";
        if (draft.Statement.Length > 20000)
            return "Nội dung câu hỏi quá dài";
        if (!Enum.TryParse<QuestionDomain>(draft.Domain, out var domain) || !Enum.IsDefined(domain))
            return "Mảng kiến thức không hợp lệ";
        if (!Enum.TryParse<QuestionType>(draft.Type, out var type) || !Enum.IsDefined(type))
            return "Kiểu câu hỏi không hợp lệ";
        if (!string.IsNullOrWhiteSpace(draft.Difficulty) &&
            (!Enum.TryParse<QuestionDifficulty>(draft.Difficulty, out var difficulty) || !Enum.IsDefined(difficulty)))
            return "Độ khó không hợp lệ";
        if (!string.IsNullOrWhiteSpace(draft.Visibility) &&
            (!Enum.TryParse<QuestionVisibility>(draft.Visibility, out var visibility) || !Enum.IsDefined(visibility)))
            return "Hiển thị không hợp lệ";

        if (!string.IsNullOrWhiteSpace(draft.Solution) && draft.Solution.Length > 20000)
            return "Lời giải quá dài";

        switch (type)
        {
            case QuestionType.SingleChoice:
                return ValidateSingleChoice(draft);
            case QuestionType.TrueFalse:
                return ValidateTrueFalse(draft);
            case QuestionType.NumberInput:
                return ValidateNumberInput(draft);
            default:
                return "Kiểu câu hỏi không hợp lệ";
        }
    }

    private static string? ValidateSingleChoice(QuestionDraft draft)
    {
        var options = draft.Options ?? [];
        if (options.Length != 4)
            return "Trắc nghiệm phải có đúng 4 phương án";
        if (options.Any(o => string.IsNullOrWhiteSpace(o.Text)))
            return "Phương án không được để trống";
        if (options.Count(o => o.Correct) != 1)
            return "Trắc nghiệm phải có đúng 1 đáp án đúng";
        return null;
    }

    private static string? ValidateTrueFalse(QuestionDraft draft)
    {
        var options = draft.Options ?? [];
        if (options.Length != 4)
            return "Câu Đúng/Sai phải có đúng 4 ý";
        if (options.Any(o => string.IsNullOrWhiteSpace(o.Text)))
            return "Ý không được để trống";
        return null;
    }

    private static string? ValidateNumberInput(QuestionDraft draft)
    {
        var answer = draft.CorrectValue ?? "";
        if (string.IsNullOrWhiteSpace(answer))
            return "Thiếu đáp án";
        if (answer.Length > 50)
            return "Đáp án tối đa 50 ký tự";
        if (NormalizeAnswer(answer).Length == 0)
            return "Đáp án không hợp lệ";
        return null;
    }

    public static string? ValidateImage(string fileName, long sizeBytes)
    {
        if (sizeBytes <= 0)
            return "File rỗng";
        if (sizeBytes > MaxImageBytes)
            return "Ảnh vượt giới hạn 2MB";
        var extension = Path.GetExtension(fileName);
        if (!AllowedImageExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            return "Chỉ chấp nhận ảnh PNG/JPG/WebP";
        return null;
    }

    public static string ImageContentType(string fileName) =>
        ImageMimeTypes.TryGetValue(Path.GetExtension(fileName), out var mime) ? mime : "application/octet-stream";
}
