using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Pythagore.Module.QuestionBank;

namespace Pythagore.Tests;

public class QuestionTypeTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public QuestionTypeTests(ApiFactory factory) => _factory = factory;

    private async Task<HttpClient> LoginAsync(string userName, string password)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { userName, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("accessToken").GetString());
        return client;
    }

    private static async Task<int> CreateAsync(HttpClient client, object payload)
    {
        var response = await client.PostAsJsonAsync("/api/questions", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, int id)
    {
        var response = await client.GetAsync($"/api/questions/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static object SingleChoice(string statement, int correctIndex = 0, string difficulty = "Easy", string visibility = "Public") => new
    {
        type = "SingleChoice",
        domain = "KhaoSatHamSo",
        statement,
        difficulty,
        visibility,
        options = Enumerable.Range(0, 4)
            .Select(i => new { text = $"phương án {i} — đáp án {i}", correct = i == correctIndex })
            .ToArray()
    };

    private static object TrueFalse(string statement, bool[] flags) => new
    {
        type = "TrueFalse",
        domain = "LuongGiac",
        statement,
        difficulty = "Medium",
        visibility = "Public",
        options = flags.Select((flag, i) => new { text = $"ý phát biểu {i}", correct = flag }).ToArray()
    };

    private static object NumberInput(string statement, string answer, string? difficulty = "Easy") => new
    {
        type = "NumberInput",
        domain = "CapSo",
        statement,
        correctValue = answer,
        difficulty,
        visibility = "Public"
    };

    private static bool[] CorrectFlags(JsonElement question) =>
        question.GetProperty("options").EnumerateArray()
            .Select(o => o.GetProperty("correct").GetBoolean())
            .ToArray();

    private static string[] OptionTexts(JsonElement question) =>
        question.GetProperty("options").EnumerateArray()
            .Select(o => o.GetProperty("text").GetString()!)
            .ToArray();

    [Fact]
    public async Task SingleChoice_preserves_order_and_correct_position()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, SingleChoice("Vị trí đáp án cuối", correctIndex: 3));

        var detail = await GetAsync(teacher, id);
        Assert.Equal(["phương án 0 — đáp án 0", "phương án 1 — đáp án 1", "phương án 2 — đáp án 2", "phương án 3 — đáp án 3"],
            OptionTexts(detail));
        Assert.Equal([false, false, false, true], CorrectFlags(detail));
    }

    [Fact]
    public async Task SingleChoice_update_moves_correct_answer_and_replaces_options()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, SingleChoice("Đổi đáp án", correctIndex: 0));

        var update = await teacher.PutAsJsonAsync($"/api/questions/{id}", SingleChoice("Đã đổi đáp án", correctIndex: 2));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var detail = await GetAsync(teacher, id);
        Assert.Equal("Đã đổi đáp án", detail.GetProperty("statement").GetString());
        Assert.Equal([false, false, true, false], CorrectFlags(detail));
        Assert.Equal(4, detail.GetProperty("options").GetArrayLength());
    }

    [Fact]
    public async Task SingleChoice_rejects_zero_and_multiple_correct()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var zeroCorrect = new
        {
            type = "SingleChoice",
            domain = "KhaoSatHamSo",
            statement = "Không có đáp án đúng",
            difficulty = "Easy",
            visibility = "Private",
            options = Enumerable.Range(0, 4).Select(i => new { text = $"a{i}", correct = false }).ToArray()
        };
        var response = await teacher.PostAsJsonAsync("/api/questions", zeroCorrect);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("đúng 1 đáp án", (await Body(response)).GetProperty("error").GetString());

        var twoCorrect = new
        {
            type = "SingleChoice",
            domain = "KhaoSatHamSo",
            statement = "Hai đáp án đúng",
            difficulty = "Easy",
            visibility = "Private",
            options = Enumerable.Range(0, 4).Select(i => new { text = $"a{i}", correct = i < 2 }).ToArray()
        };
        response = await teacher.PostAsJsonAsync("/api/questions", twoCorrect);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SingleChoice_roundtrips_unicode_and_katex_verbatim()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var statement = "Tính $$\\int_0^1 x^2\\,dx$$ — đáp án là $\\frac{1}{3}$ (số phức $z = 1 + i$)";

        var id = await CreateAsync(teacher, SingleChoice(statement));
        var detail = await GetAsync(teacher, id);

        Assert.Equal(statement, detail.GetProperty("statement").GetString());
    }

    [Theory]
    [InlineData(new[] { true, false, false, true })]
    [InlineData(new[] { false, false, false, false })]
    [InlineData(new[] { true, true, true, true })]
    [InlineData(new[] { false, true, true, false })]
    public async Task TrueFalse_preserves_any_truth_flags(bool[] flags)
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, TrueFalse($"Mẫu ý {Guid.NewGuid():N}", flags));

        var detail = await GetAsync(teacher, id);
        Assert.Equal("TrueFalse", detail.GetProperty("type").GetString());
        Assert.Equal(4, detail.GetProperty("options").GetArrayLength());
        Assert.Equal(flags, CorrectFlags(detail));
        Assert.Equal(flags.Length, OptionTexts(detail).Length);
    }

    [Fact]
    public async Task TrueFalse_update_replaces_not_appends()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, TrueFalse("Thay ý", [true, false, false, false]));

        var update = await teacher.PutAsJsonAsync($"/api/questions/{id}",
            TrueFalse("Đã thay ý", [false, false, false, false]));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var detail = await GetAsync(teacher, id);
        Assert.Equal(4, detail.GetProperty("options").GetArrayLength());
        Assert.Equal([false, false, false, false], CorrectFlags(detail));
    }

    [Fact]
    public async Task TrueFalse_rejects_wrong_idea_count()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var payload = new
        {
            type = "TrueFalse",
            domain = "LuongGiac",
            statement = "Chỉ 2 ý",
            difficulty = "Easy",
            visibility = "Private",
            options = new[]
            {
                new { text = "ý 1", correct = true },
                new { text = "ý 2", correct = false }
            }
        };

        var response = await teacher.PostAsJsonAsync("/api/questions", payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("4 ý", (await Body(response)).GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("0,5")]
    [InlineData("5050")]
    [InlineData("1/2")]
    [InlineData("5cm")]
    [InlineData("đúng")]
    public async Task NumberInput_stores_answer_verbatim(string answer)
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, NumberInput($"Đáp án {answer}", answer));

        var detail = await GetAsync(teacher, id);
        Assert.Equal(answer, detail.GetProperty("correctValue").GetString());
    }

    [Fact]
    public async Task NumberInput_trims_outer_whitespace_on_save()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, NumberInput("Có khoảng trắng", "  42  "));

        var detail = await GetAsync(teacher, id);
        Assert.Equal("42", detail.GetProperty("correctValue").GetString());
    }

    [Fact]
    public async Task NumberInput_rejects_empty_and_overlong_answers()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var whitespace = await teacher.PostAsJsonAsync("/api/questions",
            NumberInput("Chỉ khoảng trắng", "   "));
        Assert.Equal(HttpStatusCode.BadRequest, whitespace.StatusCode);

        var overlong = await teacher.PostAsJsonAsync("/api/questions",
            NumberInput("Quá dài", new string('9', 51)));
        Assert.Equal(HttpStatusCode.BadRequest, overlong.StatusCode);
    }

    [Fact]
    public async Task Overlong_statement_and_solution_are_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var longStatement = await teacher.PostAsJsonAsync("/api/questions",
            SingleChoice(new string('x', 20001)));
        Assert.Equal(HttpStatusCode.BadRequest, longStatement.StatusCode);
        Assert.Contains("quá dài", (await Body(longStatement)).GetProperty("error").GetString());

        var longSolution = await teacher.PostAsJsonAsync("/api/questions", new
        {
            type = "NumberInput",
            domain = "CapSo",
            statement = "Có lời giải dài",
            solution = new string('y', 20001),
            correctValue = "1",
            difficulty = "Easy",
            visibility = "Private"
        });
        Assert.Equal(HttpStatusCode.BadRequest, longSolution.StatusCode);
    }

    [Fact]
    public async Task Unknown_type_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var response = await teacher.PostAsJsonAsync("/api/questions", new
        {
            type = "MultipleChoice",
            domain = "KhaoSatHamSo",
            statement = "Kiểu sai",
            difficulty = "Easy",
            visibility = "Private",
            options = Enumerable.Range(0, 4).Select(i => new { text = $"a{i}", correct = i == 0 }).ToArray()
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Kiểu câu hỏi không hợp lệ", (await Body(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Unknown_domain_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var response = await teacher.PostAsJsonAsync("/api/questions", new
        {
            type = "SingleChoice",
            domain = "KhongTonTai",
            statement = "Mảng sai",
            difficulty = "Easy",
            visibility = "Private",
            options = Enumerable.Range(0, 4).Select(i => new { text = $"a{i}", correct = i == 0 }).ToArray()
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Mảng kiến thức không hợp lệ", (await Body(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Unknown_difficulty_or_visibility_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var difficulty = await teacher.PostAsJsonAsync("/api/questions",
            SingleChoice("Độ khó sai", difficulty: "SuperHard"));
        Assert.Equal(HttpStatusCode.BadRequest, difficulty.StatusCode);
        Assert.Contains("Độ khó", (await Body(difficulty)).GetProperty("error").GetString());

        var visibility = await teacher.PostAsJsonAsync("/api/questions",
            SingleChoice("Hiển thị sai", visibility: "Everyone"));
        Assert.Equal(HttpStatusCode.BadRequest, visibility.StatusCode);
        Assert.Contains("Hiển thị", (await Body(visibility)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Student_visibility_private_filter_does_not_leak()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");
        await CreateAsync(teacher, SingleChoice("Riêng tư cần giấu", visibility: "Private"));

        var filtered = await Body(await student.GetAsync("/api/questions?visibility=Private"));
        Assert.Equal(0, filtered.GetProperty("total").GetInt32());

        var all = await Body(await student.GetAsync("/api/questions?size=100"));
        Assert.All(all.GetProperty("items").EnumerateArray(),
            item => Assert.Equal("Public", item.GetProperty("visibility").GetString()));
    }

    [Fact]
    public async Task Teacher_private_filter_returns_only_own_private()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var admin = await LoginAsync("admin", "Admin@123");
        await CreateAsync(teacher, SingleChoice("Riêng của tôi", visibility: "Private"));
        await CreateAsync(admin, SingleChoice("Riêng của admin", visibility: "Private"));

        var filtered = await Body(await teacher.GetAsync("/api/questions?visibility=Private&size=100"));
        var statements = filtered.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("statement").GetString() ?? "")
            .ToArray();
        Assert.Contains(statements, s => s.Contains("của tôi"));
        Assert.DoesNotContain(statements, s => s.Contains("của admin"));
    }

    [Fact]
    public async Task Updated_question_moves_to_top_of_list()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var first = await CreateAsync(teacher, SingleChoice("Câu tạo trước"));
        await CreateAsync(teacher, SingleChoice("Câu tạo sau"));
        await Task.Delay(50);

        var update = await teacher.PutAsJsonAsync($"/api/questions/{first}",
            SingleChoice("Câu tạo trước — đã sửa"));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var list = await Body(await teacher.GetAsync("/api/questions?size=100"));
        var items = list.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(first, items[0].GetProperty("id").GetInt32());
        Assert.Equal("Câu tạo trước — đã sửa", items[0].GetProperty("statement").GetString());
    }

    [Fact]
    public async Task Folder_filter_returns_only_questions_in_folder()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var createFolder = await teacher.PostAsJsonAsync("/api/questions/folders", new { name = $"Ôn {Guid.NewGuid():N}"[..14] });
        Assert.Equal(HttpStatusCode.Created, createFolder.StatusCode);
        using var folderDoc = JsonDocument.Parse(await createFolder.Content.ReadAsStringAsync());
        var folderId = folderDoc.RootElement.GetProperty("id").GetInt32();

        object withFolder(string statement) => new
        {
            type = "SingleChoice",
            domain = "KhaoSatHamSo",
            statement,
            difficulty = "Easy",
            visibility = "Private",
            folderId,
            options = Enumerable.Range(0, 4).Select(i => new { text = $"a{i}", correct = i == 0 }).ToArray()
        };

        await CreateAsync(teacher, withFolder("Trong folder 1"));
        await CreateAsync(teacher, withFolder("Trong folder 2"));
        await CreateAsync(teacher, SingleChoice("Ngoài folder"));

        var inFolder = await Body(await teacher.GetAsync($"/api/questions?folderId={folderId}&size=100"));
        Assert.Equal(2, inFolder.GetProperty("total").GetInt32());

        var all = await Body(await teacher.GetAsync("/api/questions?size=100"));
        Assert.True(all.GetProperty("total").GetInt32() >= 3);
    }

    [Fact]
    public async Task Bulk_move_to_folder_and_clear()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var createFolder = await teacher.PostAsJsonAsync("/api/questions/folders", new { name = $"Gom {Guid.NewGuid():N}"[..14] });
        using var folderDoc = JsonDocument.Parse(await createFolder.Content.ReadAsStringAsync());
        var folderId = folderDoc.RootElement.GetProperty("id").GetInt32();

        var id1 = await CreateAsync(teacher, SingleChoice($"Gom 1 {Guid.NewGuid():N}"));
        var id2 = await CreateAsync(teacher, SingleChoice($"Gom 2 {Guid.NewGuid():N}"));

        var move = await teacher.PostAsJsonAsync("/api/questions/bulk",
            new { ids = new[] { id1, id2 }, folderId, delete = false });
        Assert.Equal(HttpStatusCode.NoContent, move.StatusCode);

        var moved = await GetAsync(teacher, id1);
        Assert.Equal(folderId, moved.GetProperty("folderId").GetInt32());

        var clear = await teacher.PostAsJsonAsync("/api/questions/bulk",
            new { ids = new[] { id1, id2 }, folderId = (int?)null, delete = false });
        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);

        var cleared = await GetAsync(teacher, id1);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("folderId").ValueKind);
    }
}
