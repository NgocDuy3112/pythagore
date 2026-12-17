using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Pythagore.Tests;

public class SmallUploadApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Storage:MaxUploadBytes", "100");
    }
}

public class DocumentFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DocumentFlowTests(ApiFactory factory) => _factory = factory;

    private static MultipartFormDataContent UploadForm(
        string fileName, string? visibility = null, string? tags = null, int? folderId = null, int bytes = 64)
    {
        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(new byte[bytes]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", fileName);
        if (visibility is not null) form.Add(new StringContent(visibility), "visibility");
        if (tags is not null) form.Add(new StringContent(tags), "tags");
        if (folderId is not null) form.Add(new StringContent(folderId.Value.ToString()), "folderId");
        return form;
    }

    private async Task<HttpClient> LoginAsync(string userName, string password)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { userName, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<int> UploadAsync(HttpClient client, MultipartFormDataContent form)
    {
        var response = await client.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    [Fact]
    public async Task Teacher_upload_public_document_is_visible_to_student()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");
        var name = $"public-{Guid.NewGuid():N}.pdf";

        var id = await UploadAsync(teacher, UploadForm(name, visibility: "Public", tags: "toán,luyện tập"));

        var list = await Body(await student.GetAsync("/api/documents"));
        var item = list.EnumerateArray().First(d => d.GetProperty("id").GetInt32() == id);
        Assert.Equal(name, item.GetProperty("name").GetString());
        Assert.False(item.GetProperty("isOwner").GetBoolean());
        Assert.Contains("toán", item.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));

        var content = await student.GetAsync($"/api/documents/{id}/content");
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
        Assert.Equal("application/pdf", content.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Private_document_is_hidden_from_other_users()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");
        var id = await UploadAsync(teacher, UploadForm($"rieng-{Guid.NewGuid():N}.pdf"));

        var list = await Body(await student.GetAsync("/api/documents"));
        Assert.DoesNotContain(list.EnumerateArray(), d => d.GetProperty("id").GetInt32() == id);

        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/documents/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/documents/{id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PutAsJsonAsync($"/api/documents/{id}",
            new { name = "hack" })).StatusCode);
    }

    [Fact]
    public async Task Student_cannot_upload()
    {
        var student = await LoginAsync("student", "Student@123");
        var response = await student.PostAsync("/api/documents", UploadForm("x.pdf"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Blocked_extension_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var response = await teacher.PostAsync("/api/documents", UploadForm("virus.exe"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await Body(response);
        Assert.Contains("không được phép", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Owner_can_delete_document()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await UploadAsync(teacher, UploadForm($"xoa-{Guid.NewGuid():N}.pdf"));

        var delete = await teacher.DeleteAsync($"/api/documents/{id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync($"/api/documents/{id}/content")).StatusCode);
    }

    [Fact]
    public async Task Folder_create_assign_and_delete_keeps_documents()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var createFolder = await teacher.PostAsJsonAsync("/api/folders", new { name = $"Lớp 10A {Guid.NewGuid():N}"[..16] });
        Assert.Equal(HttpStatusCode.Created, createFolder.StatusCode);
        using var folderDoc = JsonDocument.Parse(await createFolder.Content.ReadAsStringAsync());
        var folderId = folderDoc.RootElement.GetProperty("id").GetInt32();

        var docId = await UploadAsync(teacher, UploadForm($"foldered-{Guid.NewGuid():N}.pdf", folderId: folderId));
        var detail = await Body(await teacher.GetAsync($"/api/documents/{docId}"));
        Assert.Equal(folderId, detail.GetProperty("folderId").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await teacher.DeleteAsync($"/api/folders/{folderId}")).StatusCode);
        var afterDelete = await Body(await teacher.GetAsync($"/api/documents/{docId}"));
        Assert.Equal(JsonValueKind.Null, afterDelete.GetProperty("folderId").ValueKind);
    }

    [Fact]
    public async Task Duplicate_folder_name_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var name = $"Trùng {Guid.NewGuid():N}"[..14];

        var first = await teacher.PostAsJsonAsync("/api/folders", new { name });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await teacher.PostAsJsonAsync("/api/folders", new { name });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }
}

public class UploadLimitTests : IClassFixture<SmallUploadApiFactory>
{
    private readonly SmallUploadApiFactory _factory;

    public UploadLimitTests(SmallUploadApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Upload_over_size_limit_returns_400()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { userName = "teacher", password = "Teacher@123" });
        using var loginDoc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", loginDoc.RootElement.GetProperty("accessToken").GetString());

        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(new byte[500]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "qua-lon.pdf");

        var response = await client.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains("vượt giới hạn", body.RootElement.GetProperty("error").GetString());
    }
}
