using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Pythagore.Tests;

public class QuestionFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public QuestionFlowTests(ApiFactory factory) => _factory = factory;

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

    private static object SingleChoice(string statement, string visibility = "Public") => new
    {
        type = "SingleChoice",
        domain = "KhaoSatHamSo",
        statement,
        difficulty = "Easy",
        visibility,
        options = new[]
        {
            new { text = "đáp án A", correct = true },
            new { text = "đáp án B", correct = false },
            new { text = "đáp án C", correct = false },
            new { text = "đáp án D", correct = false }
        }
    };

    private static object TrueFalse(string statement, string visibility = "Public") => new
    {
        type = "TrueFalse",
        domain = "LuongGiac",
        statement,
        difficulty = "Medium",
        visibility,
        options = new[]
        {
            new { text = "ý 1 đúng", correct = true },
            new { text = "ý 2 sai", correct = false },
            new { text = "ý 3 sai", correct = false },
            new { text = "ý 4 đúng", correct = true }
        }
    };

    private static object NumberInput(string statement, string answer, string visibility = "Public") => new
    {
        type = "NumberInput",
        domain = "CapSo",
        statement,
        correctValue = answer,
        difficulty = "Hard",
        visibility
    };

    private static async Task<int> CreateAsync(HttpClient client, object payload)
    {
        var response = await client.PostAsJsonAsync("/api/questions", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    [Fact]
    public async Task Teacher_creates_single_choice_and_sees_answers()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var id = await CreateAsync(teacher, SingleChoice($"Đạo hàm {Guid.NewGuid():N}"));

        var detail = await Body(await teacher.GetAsync($"/api/questions/{id}"));
        Assert.Equal("SingleChoice", detail.GetProperty("type").GetString());
        Assert.True(detail.GetProperty("answersVisible").GetBoolean());
        Assert.Equal(4, detail.GetProperty("options").GetArrayLength());
        Assert.True(detail.GetProperty("options")[0].GetProperty("correct").GetBoolean());
        Assert.False(detail.GetProperty("options")[1].GetProperty("correct").GetBoolean());
        Assert.Equal("KhaoSatHamSo", detail.GetProperty("domain").GetString());
    }

    [Fact]
    public async Task Student_sees_public_question_redacted()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");
        var id = await CreateAsync(teacher, NumberInput($"Cộng dồn {Guid.NewGuid():N}", "42"));

        var detail = await Body(await student.GetAsync($"/api/questions/{id}"));
        Assert.Equal("NumberInput", detail.GetProperty("type").GetString());
        Assert.False(detail.GetProperty("answersVisible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("correctValue").ValueKind);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("solution").ValueKind);
    }

    [Fact]
    public async Task Student_cannot_see_private_question()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");
        var id = await CreateAsync(teacher, SingleChoice($"Riêng {Guid.NewGuid():N}", visibility: "Private"));

        var list = await Body(await student.GetAsync("/api/questions"));
        Assert.DoesNotContain(list.GetProperty("items").EnumerateArray(),
            x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/questions/{id}")).StatusCode);
    }

    [Fact]
    public async Task Student_cannot_create_question()
    {
        var student = await LoginAsync("student", "Student@123");
        var response = await student.PostAsJsonAsync("/api/questions", SingleChoice("hack"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_single_choice_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var payload = new
        {
            type = "SingleChoice",
            domain = "KhaoSatHamSo",
            statement = "Câu sai cấu trúc",
            difficulty = "Easy",
            visibility = "Private",
            options = new[]
            {
                new { text = "a", correct = true },
                new { text = "b", correct = true },
                new { text = "c", correct = false }
            }
        };

        var response = await teacher.PostAsJsonAsync("/api/questions", payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await Body(response);
        Assert.Contains("4 phương án", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task True_false_and_number_input_are_creatable()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var tfId = await CreateAsync(teacher, TrueFalse($"Đúng/Sai {Guid.NewGuid():N}"));
        var tf = await Body(await teacher.GetAsync($"/api/questions/{tfId}"));
        Assert.Equal("TrueFalse", tf.GetProperty("type").GetString());
        Assert.Equal(4, tf.GetProperty("options").GetArrayLength());

        var naId = await CreateAsync(teacher, NumberInput($"Số ngắn {Guid.NewGuid():N}", "0,5"));
        var na = await Body(await teacher.GetAsync($"/api/questions/{naId}"));
        Assert.Equal("0,5", na.GetProperty("correctValue").GetString());
    }

    [Fact]
    public async Task Only_owner_can_edit_and_delete()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var other = await LoginAsync("admin", "Admin@123");
        var id = await CreateAsync(teacher, SingleChoice($"Sửa {Guid.NewGuid():N}"));

        Assert.Equal(HttpStatusCode.Forbidden,
            (await other.PutAsJsonAsync($"/api/questions/{id}", SingleChoice("hack"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await other.DeleteAsync($"/api/questions/{id}")).StatusCode);

        var update = await teacher.PutAsJsonAsync($"/api/questions/{id}",
            NumberInput($"Đã đổi {Guid.NewGuid():N}", "7", visibility: "Private"));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await teacher.DeleteAsync($"/api/questions/{id}")).StatusCode);
    }

    [Fact]
    public async Task Filters_by_type_and_domain_work()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var suffix = $"{Guid.NewGuid():N}";
        await CreateAsync(teacher, SingleChoice($"A {suffix}"));
        await CreateAsync(teacher, NumberInput($"B {suffix}", "1"));

        var byType = await Body(await teacher.GetAsync("/api/questions?type=NumberInput&q=B " + suffix[..8]));
        Assert.Single(byType.GetProperty("items").EnumerateArray());

        var byDomain = await Body(await teacher.GetAsync("/api/questions?domain=LuongGiac&q=" + suffix[..8]));
        Assert.Equal(0, byDomain.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Image_upload_and_fetch_work()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var form = new MultipartFormDataContent();
        var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3 };
        var content = new ByteArrayContent(png);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(content, "file", "hinh.png");

        var upload = await teacher.PostAsync("/api/question-images", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var body = await Body(upload);
        var url = body.GetProperty("url").GetString();
        Assert.StartsWith("/api/question-images/", url);

        var anonymous = _factory.CreateClient();
        var image = await anonymous.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Image_upload_rejects_non_image()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(new byte[] { 1, 2, 3 });
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "doc.pdf");

        var response = await teacher.PostAsync("/api/question-images", form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Bulk_delete_only_affects_own_questions()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var admin = await LoginAsync("admin", "Admin@123");
        var own1 = await CreateAsync(teacher, SingleChoice($"Bulk {Guid.NewGuid():N}"));
        var own2 = await CreateAsync(teacher, SingleChoice($"Bulk {Guid.NewGuid():N}"));
        var foreign = await CreateAsync(admin, SingleChoice($"Bulk khác {Guid.NewGuid():N}"));

        var mixed = await teacher.PostAsJsonAsync("/api/questions/bulk",
            new { ids = new[] { own1, foreign }, delete = true });
        Assert.Equal(HttpStatusCode.Forbidden, mixed.StatusCode);

        var allOwn = await teacher.PostAsJsonAsync("/api/questions/bulk",
            new { ids = new[] { own1, own2 }, delete = true });
        Assert.Equal(HttpStatusCode.NoContent, allOwn.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync($"/api/questions/{own1}")).StatusCode);
    }

    [Fact]
    public async Task Question_folder_flow()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var name = $"Ôn thi {Guid.NewGuid():N}"[..16];

        var create = await teacher.PostAsJsonAsync("/api/questions/folders", new { name });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var folderDoc = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var folderId = folderDoc.RootElement.GetProperty("id").GetInt32();

        var questionId = await CreateAsync(teacher, new
        {
            type = "SingleChoice",
            domain = "KhaoSatHamSo",
            statement = $"Trong folder {Guid.NewGuid():N}",
            difficulty = "Easy",
            visibility = "Private",
            folderId,
            options = new[]
            {
                new { text = "a", correct = true },
                new { text = "b", correct = false },
                new { text = "c", correct = false },
                new { text = "d", correct = false }
            }
        });

        var detail = await Body(await teacher.GetAsync($"/api/questions/{questionId}"));
        Assert.Equal(folderId, detail.GetProperty("folderId").GetInt32());
        Assert.Equal(name, detail.GetProperty("folderName").GetString());

        var deleteFolder = await teacher.DeleteAsync($"/api/questions/folders/{folderId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteFolder.StatusCode);
        var afterDelete = await Body(await teacher.GetAsync($"/api/questions/{questionId}"));
        Assert.Equal(JsonValueKind.Null, afterDelete.GetProperty("folderId").ValueKind);
    }
}
