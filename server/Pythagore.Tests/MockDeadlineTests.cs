using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Pythagore.Tests;

public class MockDeadlineApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Pythagore", $"InMemory:pythagore-deadline-{Guid.NewGuid()}");
        builder.UseSetting("Jwt:Secret", "unit-test-jwt-secret-0123456789abcdef-unit");
        builder.UseSetting("Seed:AdminPassword", "Admin@123");
        builder.UseSetting("Seed:TeacherPassword", "Teacher@123");
        builder.UseSetting("Seed:StudentPassword", "Student@123");
        builder.UseSetting("Mock:DurationMinutes", "0");
    }
}

public class MockDeadlineTests : IClassFixture<MockDeadlineApiFactory>
{
    private readonly MockDeadlineApiFactory _factory;

    public MockDeadlineTests(MockDeadlineApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Past_deadline_mock_attempt_is_auto_submitted_with_result()
    {
        var client = _factory.CreateClient();
        var email = $"deadline{Guid.NewGuid():N}@pythagore.test";
        var register = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password = "Student@123", displayName = "HS Quá giờ" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { userName = email, password = "Student@123" });
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("accessToken").GetString());

        var teacherClient = _factory.CreateClient();
        var teacherLogin = await teacherClient.PostAsJsonAsync("/api/auth/login",
            new { userName = "teacher", password = "Teacher@123" });
        using var teacherDoc = JsonDocument.Parse(await teacherLogin.Content.ReadAsStringAsync());
        teacherClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", teacherDoc.RootElement.GetProperty("accessToken").GetString());
        var question = await teacherClient.PostAsJsonAsync("/api/questions", new
        {
            type = "NumberInput",
            domain = "CapSo",
            statement = "câu quá giờ",
            correctValue = "1",
            difficulty = "Easy",
            visibility = "Public"
        });
        Assert.Equal(HttpStatusCode.Created, question.StatusCode);

        var start = await client.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var attempt = await Body(start);
        var attemptId = attempt.GetProperty("attemptId").GetInt32();
        Assert.Equal("InProgress", attempt.GetProperty("status").GetString());
        Assert.Equal(0, attempt.GetProperty("remainingSeconds").GetInt64());

        var afterDeadline = await Body(await client.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.Equal("Submitted", afterDeadline.GetProperty("status").GetString());
        Assert.True(afterDeadline.GetProperty("autoSubmitted").GetBoolean());
        Assert.True(afterDeadline.GetProperty("resultVisible").GetBoolean());
        Assert.True(afterDeadline.GetProperty("score").GetDecimal() >= 0);

        var lateDraft = await client.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.Conflict, lateDraft.StatusCode);
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}
