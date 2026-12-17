using Pythagore.Module.QuestionBank;

namespace Pythagore.Tests;

public class QuestionRulesTests
{
    private static QuestionDraft Draft(
        string type = "SingleChoice",
        string? statement = "Cho hàm số y = x², đạo hàm là?",
        string? domain = "KhaoSatHamSo",
        string? correctValue = null,
        OptionDraft[]? options = null) =>
        new(type, domain, statement, null, correctValue, "Easy", "Private", null, options);

    private static readonly OptionDraft[] FourSingleChoice =
    [
        new("2x", true), new("x²", false), new("x", false), new("0", false)
    ];

    private static readonly OptionDraft[] FourTrueFalse =
    [
        new("Đạo hàm của x² là 2x", true),
        new("Hàm số luôn tăng", false),
        new("Đồ thị qua gốc toạ độ", false),
        new("Hàm số lũy thừa", true)
    ];

    [Fact]
    public void Valid_single_choice_passes()
    {
        Assert.Null(QuestionRules.Validate(Draft(options: FourSingleChoice)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Single_choice_requires_exactly_four_options(int count)
    {
        var options = Enumerable.Range(0, count)
            .Select(i => new OptionDraft($"phương án {i}", i == 0))
            .ToArray();
        Assert.Equal("Trắc nghiệm phải có đúng 4 phương án", QuestionRules.Validate(Draft(options: options)));
    }

    [Fact]
    public void Single_choice_requires_exactly_one_correct()
    {
        var options = new[]
        {
            new OptionDraft("a", true), new OptionDraft("b", true),
            new OptionDraft("c", false), new OptionDraft("d", false)
        };
        Assert.Equal("Trắc nghiệm phải có đúng 1 đáp án đúng", QuestionRules.Validate(Draft(options: options)));
    }

    [Fact]
    public void Single_choice_rejects_empty_option()
    {
        var options = new[]
        {
            new OptionDraft("a", true), new OptionDraft("  ", false),
            new OptionDraft("c", false), new OptionDraft("d", false)
        };
        Assert.Equal("Phương án không được để trống", QuestionRules.Validate(Draft(options: options)));
    }

    [Fact]
    public void True_false_requires_four_ideas()
    {
        var options = new[] { new OptionDraft("ý 1", true), new OptionDraft("ý 2", false) };
        Assert.Equal("Câu Đúng/Sai phải có đúng 4 ý", QuestionRules.Validate(Draft("TrueFalse", options: options)));
    }

    [Fact]
    public void Valid_true_false_passes()
    {
        Assert.Null(QuestionRules.Validate(Draft("TrueFalse", options: FourTrueFalse)));
    }

    [Fact]
    public void Number_input_requires_answer()
    {
        Assert.Equal("Thiếu đáp án", QuestionRules.Validate(Draft("NumberInput", correctValue: null)));
        Assert.Equal("Thiếu đáp án", QuestionRules.Validate(Draft("NumberInput", correctValue: "   ")));
    }

    [Fact]
    public void Number_input_rejects_overlong_answer()
    {
        Assert.Equal("Đáp án tối đa 50 ký tự", QuestionRules.Validate(Draft("NumberInput", correctValue: new string('a', 51))));
    }

    [Fact]
    public void Statement_is_required()
    {
        Assert.Equal("Thiếu nội dung câu hỏi", QuestionRules.Validate(Draft(statement: "  ")));
    }

    [Theory]
    [InlineData("0,5", "0.5")]
    [InlineData(" 1 000 ", "1000")]
    [InlineData("1/2", "1/2")]
    [InlineData("0.50", "0.50")]
    public void Normalize_answer_matches_spec(string input, string expected)
    {
        Assert.Equal(expected, QuestionRules.NormalizeAnswer(input));
    }

    [Theory]
    [InlineData("anh.png", 1000, null)]
    [InlineData("anh.webp", 1000, null)]
    [InlineData("doc.pdf", 1000, "Chỉ chấp nhận ảnh PNG/JPG/WebP")]
    [InlineData("anh.png", 3 * 1024 * 1024, "Ảnh vượt giới hạn 2MB")]
    public void Validate_image(string fileName, long size, string? expected)
    {
        Assert.Equal(expected, QuestionRules.ValidateImage(fileName, size));
    }
}
