using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pythagore.Tests;

public class MockFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public MockFlowTests(ApiFactory factory) => _factory = factory;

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

    private async Task<string> RegisterStudentAsync()
    {
        var client = _factory.CreateClient();
        var email = $"mock{Guid.NewGuid():N}@pythagore.test";
        var register = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password = "Student@123", displayName = "HS Mock" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        return email;
    }

    private async Task<HttpClient> LoginAsAsync(string email)
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { userName = email, password = "Student@123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("accessToken").GetString());
        return client;
    }

    private async Task<HttpClient> NewStudentAsync() => await LoginAsAsync(await RegisterStudentAsync());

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

    private static object TrueFalse(string statement, string domain) => new
    {
        type = "TrueFalse",
        domain,
        statement,
        difficulty = "Easy",
        visibility = "Public",
        options = new[]
        {
            new { text = "ý 1", correct = true },
            new { text = "ý 2", correct = false },
            new { text = "ý 3", correct = true },
            new { text = "ý 4", correct = false }
        }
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

    private async Task CreateAsync(HttpClient teacher, int count, Func<int, object> factory)
    {
        for (var i = 0; i < count; i++)
        {
            var response = await teacher.PostAsJsonAsync("/api/questions", factory(i));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    [Fact]
    public async Task Summary_reports_limit_and_pool()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await NewStudentAsync();

        await CreateAsync(teacher, 3, i => SingleChoice($"pool câu {i}", "KhaoSatHamSo", 0));

        var summary = await Body(await student.GetAsync("/api/mock/summary"));

        Assert.Equal(2, summary.GetProperty("limit").GetInt32());
        Assert.Equal(0, summary.GetProperty("attemptsUsedToday").GetInt32());
        Assert.True(summary.GetProperty("poolTotal").GetInt32() >= 3);
        Assert.True(summary.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Start_builds_structured_22_question_set_and_completes()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await NewStudentAsync();

        var before = await Body(await student.GetAsync("/api/mock/summary"));
        var scBefore = before.GetProperty("singleChoice").GetInt32();
        var tfBefore = before.GetProperty("trueFalse").GetInt32();
        var niBefore = before.GetProperty("numberInput").GetInt32();

        await CreateAsync(teacher, 13, i => SingleChoice($"đủ SC {i}", "KhaoSatHamSo", i % 4));
        await CreateAsync(teacher, 5, i => TrueFalse($"đủ TF {i}", "LuongGiac"));
        await CreateAsync(teacher, 7, i => NumberInput($"đủ NI {i}", "CapSo", "8"));

        var after = await Body(await student.GetAsync("/api/mock/summary"));
        Assert.Equal(13, after.GetProperty("singleChoice").GetInt32() - scBefore);
        Assert.Equal(5, after.GetProperty("trueFalse").GetInt32() - tfBefore);
        Assert.Equal(7, after.GetProperty("numberInput").GetInt32() - niBefore);

        var startResponse = await student.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        var attempt = await Body(startResponse);
        var attemptId = attempt.GetProperty("attemptId").GetInt32();

        Assert.Equal("InProgress", attempt.GetProperty("status").GetString());
        Assert.Equal(22, attempt.GetProperty("questionCount").GetInt32());
        Assert.Equal("Thi thử tốt nghiệp THPT2025", attempt.GetProperty("roomTitle").GetString());
        Assert.Equal("", attempt.GetProperty("code").GetString());
        Assert.False(attempt.GetProperty("resultVisible").GetBoolean());

        var startedAt = DateTime.Parse(attempt.GetProperty("startedAt").GetString()!);
        var deadlineAt = DateTime.Parse(attempt.GetProperty("deadlineAt").GetString()!);
        Assert.Equal(90, (deadlineAt - startedAt).TotalMinutes, precision: 1);

        var types = attempt.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("type").GetString())
            .ToArray();
        Assert.Equal(22, types.Length);
        Assert.All(types.Take(12), t => Assert.Equal("SingleChoice", t));
        Assert.All(types.Skip(12).Take(4), t => Assert.Equal("TrueFalse", t));
        Assert.All(types.Skip(16), t => Assert.Equal("NumberInput", t));

        foreach (var question in attempt.GetProperty("questions").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.Null, question.GetProperty("isCorrect").ValueKind);
            Assert.Equal(JsonValueKind.Null, question.GetProperty("correctText").ValueKind);
            Assert.Equal(JsonValueKind.Null, question.GetProperty("correctFlags").ValueKind);
        }

        var answers = attempt.GetProperty("questions").EnumerateArray()
            .Select(q => new
            {
                examQuestionId = q.GetProperty("examQuestionId").GetInt32(),
                value = q.GetProperty("type").GetString() switch
                {
                    "SingleChoice" => "1",
                    "TrueFalse" => "1111",
                    _ => "8"
                }
            })
            .ToArray();
        var draft = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft",
            new { answers });
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);

        var submitted = await Body(await student.PostAsync($"/api/exams/attempts/{attemptId}/submit", null));
        Assert.Equal("Submitted", submitted.GetProperty("status").GetString());
        Assert.True(submitted.GetProperty("resultVisible").GetBoolean());
        Assert.True(submitted.GetProperty("score").GetDecimal() >= 0);
        Assert.Equal(22, submitted.GetProperty("answeredCount").GetInt32());

        foreach (var question in submitted.GetProperty("questions").EnumerateArray())
        {
            Assert.False(question.GetProperty("isCorrect").ValueKind == JsonValueKind.Null);
            Assert.True(question.GetProperty("points").GetDecimal() >= 0);
            if (question.GetProperty("type").GetString() == "TrueFalse")
                Assert.Equal(4, question.GetProperty("correctFlags").GetString()!.Length);
        }

        var summary = await Body(await student.GetAsync("/api/mock/summary"));
        Assert.Equal(1, summary.GetProperty("attemptsUsedToday").GetInt32());
    }

    [Fact]
    public async Task Resume_after_disconnect_keeps_answers_in_new_session()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var email = await RegisterStudentAsync();
        await CreateAsync(teacher, 2, i => SingleChoice($"resume câu {i}", "KhaoSatHamSo", 0));

        var session1 = await LoginAsAsync(email);
        var start = await session1.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var attempt = await Body(start);
        var attemptId = attempt.GetProperty("attemptId").GetInt32();
        var order = attempt.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("examQuestionId").GetInt32())
            .ToArray();

        var firstQuestion = attempt.GetProperty("questions").EnumerateArray().First();
        var save = await session1.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[]
            {
                new
                {
                    examQuestionId = firstQuestion.GetProperty("examQuestionId").GetInt32(),
                    value = firstQuestion.GetProperty("type").GetString() == "TrueFalse" ? "1111" : "1"
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        var session2 = await LoginAsAsync(email);
        var resumed = await Body(await session2.GetAsync($"/api/exams/attempts/{attemptId}"));

        Assert.Equal("InProgress", resumed.GetProperty("status").GetString());
        Assert.Equal(1, resumed.GetProperty("answeredCount").GetInt32());
        var resumedOrder = resumed.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("examQuestionId").GetInt32())
            .ToArray();
        Assert.Equal(order, resumedOrder);
        Assert.Equal("1", resumed.GetProperty("questions").EnumerateArray().First()
            .GetProperty("yourValue").GetString());

        var submit = await session2.PostAsync($"/api/exams/attempts/{attemptId}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        var result = await Body(submit);
        Assert.Equal("Submitted", result.GetProperty("status").GetString());
        Assert.True(result.GetProperty("score").GetDecimal() >= 0);
    }

    [Fact]
    public async Task Daily_limit_two_attempts_then_409()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await NewStudentAsync();
        await CreateAsync(teacher, 1, i => SingleChoice($"limit câu {i}", "KhaoSatHamSo", 0));

        var first = await student.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await student.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var third = await student.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
        var error = await Body(third);
        Assert.Contains("hôm nay", error.GetProperty("error").GetString());

        var summary = await Body(await student.GetAsync("/api/mock/summary"));
        Assert.Equal(2, summary.GetProperty("attemptsUsedToday").GetInt32());
    }
}
