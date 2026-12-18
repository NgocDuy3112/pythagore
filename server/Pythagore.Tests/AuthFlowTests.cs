using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Pythagore.Module.Identity;

namespace Pythagore.Tests;

public class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Pythagore", $"InMemory:pythagore-tests-{Guid.NewGuid()}");
        builder.UseSetting("Jwt:Secret", "unit-test-jwt-secret-0123456789abcdef-unit");
        builder.UseSetting("Seed:AdminPassword", "Admin@123");
        builder.UseSetting("Seed:TeacherPassword", "Teacher@123");
        builder.UseSetting("Seed:StudentPassword", "Student@123");
    }
}

public class AuthFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AuthFlowTests(ApiFactory factory) => _factory = factory;

    private static async Task<string> ReadToken(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<JsonElement> ReadBody(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private async Task<HttpClient> LoginAsAsync(string userName, string password)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { userName, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ReadToken(response));
        return client;
    }

    private static string UniqueName(string prefix) =>
        $"{prefix}{Guid.NewGuid():N}"[..14];

    [Fact]
    public async Task Admin_login_returns_token_and_me_shows_roles()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "Admin@123" });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ReadToken(login));
        var me = await client.GetAsync("/api/auth/me");
        var body = await ReadBody(me);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("admin", body.GetProperty("userName").GetString());
        Assert.Contains("Admin", body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task Wrong_password_returns_401()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "sai-mat-khau" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Teacher_cannot_list_users()
    {
        var client = await LoginAsAsync("teacher", "Teacher@123");
        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_create_user_and_new_user_can_login()
    {
        var admin = await LoginAsAsync("admin", "Admin@123");
        var userName = UniqueName("gv");

        var created = await admin.PostAsJsonAsync("/api/users", new
        {
            userName,
            password = "Gv@12345",
            email = $"{userName}@test.local",
            displayName = "Giáo viên test",
            roles = new[] { "Teacher" }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { userName, password = "Gv@12345" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ReadToken(login));
        var body = await ReadBody(await client.GetAsync("/api/auth/me"));
        Assert.Contains("Teacher", body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task Create_user_without_roles_returns_400()
    {
        var admin = await LoginAsAsync("admin", "Admin@123");
        var response = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = UniqueName("xx"),
            password = "Abc@12345",
            roles = Array.Empty<string>()
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ReadBody(response);
        Assert.Contains("role", body.GetProperty("error").GetString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Locked_account_cannot_login_until_unlocked()
    {
        var admin = await LoginAsAsync("admin", "Admin@123");
        var userName = UniqueName("hs");
        await admin.PostAsJsonAsync("/api/users", new
        {
            userName,
            password = "Hs@12345",
            roles = new[] { "Student" }
        });

        var list = await ReadBody(await admin.GetAsync($"/api/users?q={userName}"));
        var id = list.GetProperty("items")[0].GetProperty("id").GetString();

        var lockResponse = await admin.PostAsJsonAsync($"/api/users/{id}/lock", new { locked = true });
        Assert.Equal(HttpStatusCode.NoContent, lockResponse.StatusCode);

        var client = _factory.CreateClient();
        var lockedLogin = await client.PostAsJsonAsync("/api/auth/login", new { userName, password = "Hs@12345" });
        Assert.Equal(HttpStatusCode.Locked, lockedLogin.StatusCode);

        var unlockResponse = await admin.PostAsJsonAsync($"/api/users/{id}/lock", new { locked = false });
        Assert.Equal(HttpStatusCode.NoContent, unlockResponse.StatusCode);

        var unlockedLogin = await client.PostAsJsonAsync("/api/auth/login", new { userName, password = "Hs@12345" });
        Assert.Equal(HttpStatusCode.OK, unlockedLogin.StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_lock_self()
    {
        var admin = await LoginAsAsync("admin", "Admin@123");
        var me = await ReadBody(await admin.GetAsync("/api/auth/me"));
        var id = me.GetProperty("id").GetString();

        var response = await admin.PostAsJsonAsync($"/api/users/{id}/lock", new { locked = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ReadBody(response);
        Assert.Contains("chính mình", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Admin_cannot_change_own_roles()
    {
        var admin = await LoginAsAsync("admin", "Admin@123");
        var me = await ReadBody(await admin.GetAsync("/api/auth/me"));
        var id = me.GetProperty("id").GetString();

        var response = await admin.PutAsJsonAsync($"/api/users/{id}", new
        {
            email = "admin@pythagore.local",
            displayName = "admin",
            roles = new[] { "Student" }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ReadBody(response);
        Assert.Contains("chính mình", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Refresh_rotates_session_and_new_token_works()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "Admin@123" });
        var firstToken = await ReadToken(login);

        var refresh = await client.PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var secondToken = await ReadToken(refresh);
        Assert.NotEqual(firstToken, secondToken);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secondToken);
        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_cookie_returns_401()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsync("/api/auth/refresh", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

public class RegistrationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public RegistrationTests(ApiFactory factory) => _factory = factory;

    private static async Task<string> ReadToken(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<JsonElement> ReadBody(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@test.local";

    [Fact]
    public async Task Student_can_self_register_and_login()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        var register = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Sv@12345",
            displayName = "Học sinh mới"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login", new { userName = email, password = "Sv@12345" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ReadToken(login));
        var body = await ReadBody(await client.GetAsync("/api/auth/me"));
        var roles = body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray();

        Assert.Contains("Student", roles);
        Assert.DoesNotContain("Admin", roles);
        Assert.DoesNotContain("Teacher", roles);
        Assert.Equal("Học sinh mới", body.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Register_ignores_roles_in_payload()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        var register = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Sv@12345",
            roles = new[] { "Admin", "Teacher" }
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login", new { userName = email, password = "Sv@12345" });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ReadToken(login));
        var body = await ReadBody(await client.GetAsync("/api/auth/me"));
        var roles = body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray();

        Assert.Equal(new[] { "Student" }, roles);
    }

    [Fact]
    public async Task Register_with_invalid_email_returns_400()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "khong-phai-email",
            password = "Sv@12345"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_duplicate_email_returns_400()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        var first = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "Sv@12345" });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "Sv@12345" });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }
}
