using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pythagore.Tests;

public class StatsFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public StatsFlowTests(ApiFactory factory) => _factory = factory;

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

    private async Task<HttpClient> NewStudentAsync()
    {
        var client = _factory.CreateClient();
        var email = $"stats{Guid.NewGuid():N}@pythagore.test";
        var register = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password = "Student@123", displayName = "HS Stats" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { userName = email, password = "Student@123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("accessToken").GetString());
        return client;
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static object SingleChoice(string statement, string domain, int correctIndex) => new
    {
        type = "SingleChoice",
        domain,
        statement,
        difficulty = "Easy",
        visibility = "Public",
        options = Enumerable.Range(0, 4)
            .Select(i => new { text = $"phương án {i}", correct = i == correctIndex })
            .ToArray()
    };

    private static object NumberInput(string statement, string domain, string answer) => new
    {
        type = "NumberInput",
        domain,
        statement,
        correctValue = answer,
        difficulty = "Easy",
        visibility = "Public"
    };

    private async Task<int> CreateQuestionAsync(HttpClient teacher, object payload)
    {
        var response = await teacher.PostAsJsonAsync("/api/questions", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Body(response)).GetProperty("id").GetInt32();
    }

    private static Dictionary<string, object> RoomPayload(int[] questionIds) => new()
    {
        ["title"] = "Phòng stats",
        ["password"] = "mat-khau-1",
        ["opensAt"] = DateTime.UtcNow.AddMinutes(-5),
        ["closesAt"] = DateTime.UtcNow.AddHours(2),
        ["durationMinutes"] = 30,
        ["shuffleQuestions"] = false,
        ["shuffleOptions"] = false,
        ["showResultPolicy"] = "Immediate",
        ["questionIds"] = questionIds
    };

    private async Task<(int RoomId, string Code)> CreateRoomAsync(HttpClient teacher, int[] questionIds)
    {
        var response = await teacher.PostAsJsonAsync("/api/exams", RoomPayload(questionIds));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await Body(response);
        return (body.GetProperty("id").GetInt32(), body.GetProperty("code").GetString()!);
    }

    private async Task<Dictionary<int, int>> ExamQuestionKeysAsync(HttpClient teacher, int roomId)
    {
        var detail = await Body(await teacher.GetAsync($"/api/exams/{roomId}"));
        return detail.GetProperty("questions").EnumerateArray()
            .ToDictionary(
                q => q.GetProperty("questionId").GetInt32(),
                q => q.GetProperty("examQuestionId").GetInt32());
    }

    private async Task<int> JoinAsync(HttpClient student, string code)
    {
        var response = await student.PostAsJsonAsync($"/api/exams/join/{code}",
            new { password = "mat-khau-1" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await Body(response)).GetProperty("attemptId").GetInt32();
    }

    private async Task SubmitAsync(HttpClient student, int attemptId, params (int ExamQuestionId, string Value)[] answers)
    {
        var payload = answers
            .Select(a => new { examQuestionId = a.ExamQuestionId, value = a.Value })
            .ToArray();
        var draft = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft",
            new { answers = payload });
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var submit = await student.PostAsync($"/api/exams/attempts/{attemptId}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
    }

    private static string ExpectedVnMonday()
    {
        var vn = DateTime.UtcNow.AddHours(7);
        var day = DateOnly.FromDateTime(vn);
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return monday.ToString("yyyy-MM-dd");
    }

    [Fact]
    public async Task Stats_group_by_domain_with_weekly_series_and_mastery()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await NewStudentAsync();

        var q1 = await CreateQuestionAsync(teacher, SingleChoice("stats câu 1", "KhaoSatHamSo", 0));
        var q2 = await CreateQuestionAsync(teacher, NumberInput("stats câu 2", "CapSo", "42"));
        var q3 = await CreateQuestionAsync(teacher, SingleChoice("stats câu 3", "CapSo", 1));

        var (roomId, code) = await CreateRoomAsync(teacher, [q1, q2, q3]);
        var keys = await ExamQuestionKeysAsync(teacher, roomId);

        var attemptId = await JoinAsync(student, code);
        await SubmitAsync(student, attemptId,
            (keys[q1], "0"),
            (keys[q2], "sai"),
            (keys[q3], "1"));

        var stats = await Body(await student.GetAsync("/api/me/stats"));

        var overall = stats.GetProperty("overall");
        Assert.Equal(3, overall.GetProperty("total").GetInt32());
        Assert.Equal(2, overall.GetProperty("correct").GetInt32());
        Assert.Equal(67, overall.GetProperty("percent").GetInt32());

        var domains = stats.GetProperty("domains").EnumerateArray()
            .ToDictionary(d => d.GetProperty("domain").GetString()!, d => d);

        var hamSo = domains["KhaoSatHamSo"];
        Assert.Equal(1, hamSo.GetProperty("total").GetInt32());
        Assert.Equal(1, hamSo.GetProperty("correct").GetInt32());
        Assert.Equal(100, hamSo.GetProperty("percent").GetInt32());
        Assert.Equal("Mastered", hamSo.GetProperty("mastery").GetString());

        var capSo = domains["CapSo"];
        Assert.Equal(2, capSo.GetProperty("total").GetInt32());
        Assert.Equal(1, capSo.GetProperty("correct").GetInt32());
        Assert.Equal(50, capSo.GetProperty("percent").GetInt32());
        Assert.Equal("Progressing", capSo.GetProperty("mastery").GetString());

        var weekly = stats.GetProperty("weekly").EnumerateArray().ToArray();
        Assert.Equal(8, weekly.Length);
        var thisWeek = weekly.Single(w =>
            w.GetProperty("weekStart").GetString() == ExpectedVnMonday());
        Assert.Equal(3, thisWeek.GetProperty("total").GetInt32());
        Assert.Equal(2, thisWeek.GetProperty("correct").GetInt32());
    }

    [Fact]
    public async Task Stats_first_answer_wins_across_attempts()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await NewStudentAsync();

        var question = await CreateQuestionAsync(teacher, SingleChoice("câu đếm lần đầu", "LuongGiac", 0));
        var (room1, code1) = await CreateRoomAsync(teacher, [question]);
        var (room2, code2) = await CreateRoomAsync(teacher, [question]);
        var keys1 = await ExamQuestionKeysAsync(teacher, room1);
        var keys2 = await ExamQuestionKeysAsync(teacher, room2);

        var firstAttempt = await JoinAsync(student, code1);
        await SubmitAsync(student, firstAttempt, (keys1[question], "0"));

        var secondAttempt = await JoinAsync(student, code2);
        await SubmitAsync(student, secondAttempt, (keys2[question], "1"));

        var stats = await Body(await student.GetAsync("/api/me/stats"));
        var domain = stats.GetProperty("domains").EnumerateArray()
            .Single(d => d.GetProperty("domain").GetString() == "LuongGiac");

        Assert.Equal(1, domain.GetProperty("total").GetInt32());
        Assert.Equal(1, domain.GetProperty("correct").GetInt32());
        Assert.Equal(100, domain.GetProperty("percent").GetInt32());
    }

    [Fact]
    public async Task Stats_requires_auth()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/me/stats");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
