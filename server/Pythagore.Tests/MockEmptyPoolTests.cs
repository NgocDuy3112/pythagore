using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pythagore.Tests;

public class MockEmptyPoolTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public MockEmptyPoolTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Start_with_empty_pool_is_rejected()
    {
        var client = _factory.CreateClient();
        var email = $"empty{Guid.NewGuid():N}@pythagore.test";
        var register = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password = "Student@123", displayName = "HS Rỗng" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { userName = email, password = "Student@123" });
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("accessToken").GetString());

        var summary = JsonDocument.Parse(await (await client.GetAsync("/api/mock/summary")).Content.ReadAsStringAsync());
        Assert.Equal(0, summary.RootElement.GetProperty("poolTotal").GetInt32());
        Assert.False(summary.RootElement.GetProperty("enabled").GetBoolean());

        var start = await client.PostAsync("/api/mock/attempts", null);
        Assert.Equal(HttpStatusCode.BadRequest, start.StatusCode);
        var error = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        Assert.Contains("Chưa có câu hỏi", error.RootElement.GetProperty("error").GetString());
    }
}
