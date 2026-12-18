using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Pythagore.Tests;

public class ExternalAuthTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ExternalAuthTests(ApiFactory factory) => _factory = factory;

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    [Fact]
    public async Task Providers_report_disabled_when_not_configured()
    {
        var client = _factory.CreateClient();
        var body = await Body(await client.GetAsync("/api/auth/external-providers"));

        Assert.False(body.GetProperty("google").GetBoolean());
        Assert.False(body.GetProperty("microsoft").GetBoolean());
    }

    [Theory]
    [InlineData("google")]
    [InlineData("microsoft")]
    public async Task Start_returns_400_when_provider_not_configured(string provider)
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync($"/api/auth/external/{provider}", HttpCompletionOption.ResponseHeadersRead);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await Body(response);
        Assert.Contains("chưa được cấu hình", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Complete_without_external_cookie_redirects_with_error()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/api/auth/external-callback");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.Contains("/auth-callback?error=", location);
    }

    [Fact]
    public async Task Exchange_with_invalid_code_returns_400()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/external/exchange", new { code = "ma-khong-ton-tai" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await Body(response);
        Assert.Contains("không hợp lệ", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Exchange_code_is_single_use()
    {
        var client = _factory.CreateClient();

        var first = await client.PostAsJsonAsync("/api/auth/external/exchange", new { code = "single-use-test" });
        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);

        var second = await client.PostAsJsonAsync("/api/auth/external/exchange", new { code = "single-use-test" });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task Login_still_works_alongside_external_endpoints()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { userName = "student", password = "Student@123" });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrEmpty(doc.RootElement.GetProperty("accessToken").GetString()));
    }
}
