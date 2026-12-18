using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pythagore.Tests;

public class ExamFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ExamFlowTests(ApiFactory factory) => _factory = factory;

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

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static object SingleChoice(string statement, int correctIndex) => new
    {
        type = "SingleChoice",
        domain = "KhaoSatHamSo",
        statement,
        difficulty = "Easy",
        visibility = "Public",
        options = Enumerable.Range(0, 4)
            .Select(i => new { text = $"phương án {i}", correct = i == correctIndex })
            .ToArray()
    };

    private static object TrueFalse(string statement, bool[] flags) => new
    {
        type = "TrueFalse",
        domain = "LuongGiac",
        statement,
        difficulty = "Medium",
        visibility = "Public",
        options = flags
            .Select((flag, i) => new { text = $"ý {i + 1}", correct = flag })
            .ToArray()
    };

    private static object NumberInput(string statement, string answer) => new
    {
        type = "NumberInput",
        domain = "CapSo",
        statement,
        correctValue = answer,
        difficulty = "Hard",
        visibility = "Public"
    };

    private static async Task<int[]> CreateQuestionsAsync(HttpClient teacher, params object[] payloads)
    {
        var ids = new List<int>();
        foreach (var payload in payloads)
        {
            var response = await teacher.PostAsJsonAsync("/api/questions", payload);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var body = await Body(response);
            ids.Add(body.GetProperty("id").GetInt32());
        }
        return ids.ToArray();
    }

    private static Dictionary<string, object> RoomPayload(int[] questionIds) => new()
    {
        ["title"] = "Phòng thi demo",
        ["password"] = "mat-khau-1",
        ["opensAt"] = DateTime.UtcNow.AddMinutes(-5),
        ["closesAt"] = DateTime.UtcNow.AddHours(2),
        ["durationMinutes"] = 30,
        ["shuffleQuestions"] = false,
        ["shuffleOptions"] = false,
        ["showResultPolicy"] = "Immediate",
        ["questionIds"] = questionIds
    };

    private static async Task<(int Id, string Code)> CreateRoomAsync(
        HttpClient teacher, Dictionary<string, object> payload)
    {
        var response = await teacher.PostAsJsonAsync("/api/exams", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await Body(response);
        return (body.GetProperty("id").GetInt32(), body.GetProperty("code").GetString()!);
    }

    private static async Task<JsonElement> JoinAsync(HttpClient student, string code, string password)
    {
        var response = await student.PostAsJsonAsync($"/api/exams/join/{code}", new { password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await Body(response);
    }

    private static int[] QuestionOrder(JsonElement attempt) =>
        attempt.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("examQuestionId").GetInt32())
            .ToArray();

    private static JsonElement QuestionOfType(JsonElement attempt, string type) =>
        attempt.GetProperty("questions").EnumerateArray()
            .Single(q => q.GetProperty("type").GetString() == type);

    [Fact]
    public async Task Full_flow__join_save_submit_scores_and_shows_result()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher,
            SingleChoice("câu 1", correctIndex: 1),
            TrueFalse("câu 2", [true, false, true, false]),
            NumberInput("câu 3", "0.5"));

        var payload = RoomPayload(questionIds);
        payload["shuffleQuestions"] = true;
        payload["shuffleOptions"] = true;
        var (roomId, code) = await CreateRoomAsync(teacher, payload);

        var attempt = await JoinAsync(student, code, "mat-khau-1");
        var attemptId = attempt.GetProperty("attemptId").GetInt32();
        Assert.Equal("InProgress", attempt.GetProperty("status").GetString());
        Assert.False(attempt.GetProperty("resultVisible").GetBoolean());
        Assert.Equal(3, attempt.GetProperty("questionCount").GetInt32());
        Assert.Equal(0, attempt.GetProperty("answeredCount").GetInt32());
        Assert.True(attempt.GetProperty("remainingSeconds").GetInt64() > 0);

        foreach (var question in attempt.GetProperty("questions").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.Null, question.GetProperty("yourValue").ValueKind);
            Assert.Equal(JsonValueKind.Null, question.GetProperty("isCorrect").ValueKind);
            Assert.Equal(JsonValueKind.Null, question.GetProperty("correctText").ValueKind);
            Assert.Equal(JsonValueKind.Null, question.GetProperty("correctFlags").ValueKind);
        }

        var sc = QuestionOfType(attempt, "SingleChoice");
        var tf = QuestionOfType(attempt, "TrueFalse");
        var ni = QuestionOfType(attempt, "NumberInput");
        Assert.Equal(4, sc.GetProperty("options").GetArrayLength());
        Assert.Equal(4, tf.GetProperty("options").GetArrayLength());
        Assert.Equal(0, ni.GetProperty("options").GetArrayLength());

        var draft = new
        {
            answers = new[]
            {
                new { examQuestionId = sc.GetProperty("examQuestionId").GetInt32(), value = "1" },
                new { examQuestionId = tf.GetProperty("examQuestionId").GetInt32(), value = "1010" },
                new { examQuestionId = ni.GetProperty("examQuestionId").GetInt32(), value = "0,5" }
            }
        };
        var save = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", draft);
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        var afterSave = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.Equal(3, afterSave.GetProperty("answeredCount").GetInt32());
        Assert.Equal("1", QuestionOfType(afterSave, "SingleChoice").GetProperty("yourValue").GetString());

        var submitResponse = await student.PostAsync($"/api/exams/attempts/{attemptId}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submitResponse.StatusCode);
        var result = await Body(submitResponse);
        Assert.Equal("Submitted", result.GetProperty("status").GetString());
        Assert.True(result.GetProperty("resultVisible").GetBoolean());
        Assert.Equal(10m, result.GetProperty("score").GetDecimal());

        var scResult = QuestionOfType(result, "SingleChoice");
        Assert.True(scResult.GetProperty("isCorrect").GetBoolean());
        Assert.Equal(0.25m, scResult.GetProperty("points").GetDecimal());
        Assert.Equal("phương án 1", scResult.GetProperty("correctText").GetString());
        var tfResult = QuestionOfType(result, "TrueFalse");
        Assert.True(tfResult.GetProperty("isCorrect").GetBoolean());
        Assert.Equal("1010", tfResult.GetProperty("correctFlags").GetString());
        var niResult = QuestionOfType(result, "NumberInput");
        Assert.True(niResult.GetProperty("isCorrect").GetBoolean());
        Assert.Equal("0.5", niResult.GetProperty("correctText").GetString());

        var reload = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.Equal(QuestionOrder(attempt), QuestionOrder(reload));

        var again = await student.PostAsync($"/api/exams/attempts/{attemptId}/submit", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var lateDraft = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[]
            {
                new { examQuestionId = sc.GetProperty("examQuestionId").GetInt32(), value = "0" }
            }
        });
        Assert.Equal(HttpStatusCode.Conflict, lateDraft.StatusCode);

        var results = await Body(await teacher.GetAsync($"/api/exams/{roomId}/results"));
        var row = results.GetProperty("attempts").EnumerateArray().Single();
        Assert.Equal("Submitted", row.GetProperty("status").GetString());
        Assert.Equal(10m, row.GetProperty("score").GetDecimal());
        Assert.Equal(3, row.GetProperty("correctCount").GetInt32());
        Assert.False(string.IsNullOrEmpty(row.GetProperty("studentName").GetString()));

        var staffView = await Body(await teacher.GetAsync($"/api/exams/{roomId}/attempts/{attemptId}"));
        Assert.True(staffView.GetProperty("resultVisible").GetBoolean());
        Assert.Equal("1", QuestionOfType(staffView, "SingleChoice").GetProperty("yourValue").GetString());
    }

    [Fact]
    public async Task Join_with_wrong_password_is_rejected()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher, NumberInput("câu", "1"));
        var (_, code) = await CreateRoomAsync(teacher, RoomPayload(questionIds));

        var response = await student.PostAsJsonAsync($"/api/exams/join/{code}", new { password = "sai-mat-khau" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Sai mật khẩu", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Join_respects_open_and_close_window()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");
        var questionIds = await CreateQuestionsAsync(teacher, NumberInput("câu", "1"));

        var future = RoomPayload(questionIds);
        future["opensAt"] = DateTime.UtcNow.AddHours(1);
        future["closesAt"] = DateTime.UtcNow.AddHours(2);
        var (_, futureCode) = await CreateRoomAsync(teacher, future);

        var tooEarly = await student.PostAsJsonAsync($"/api/exams/join/{futureCode}", new { password = "mat-khau-1" });
        Assert.Equal(HttpStatusCode.BadRequest, tooEarly.StatusCode);
        Assert.Contains("chưa mở", await tooEarly.Content.ReadAsStringAsync());

        var past = RoomPayload(questionIds);
        past["opensAt"] = DateTime.UtcNow.AddHours(-3);
        past["closesAt"] = DateTime.UtcNow.AddHours(-2);
        var (_, pastCode) = await CreateRoomAsync(teacher, past);

        var tooLate = await student.PostAsJsonAsync($"/api/exams/join/{pastCode}", new { password = "mat-khau-1" });
        Assert.Equal(HttpStatusCode.BadRequest, tooLate.StatusCode);
        Assert.Contains("đã đóng", await tooLate.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AfterClose_policy_hides_score_until_room_closes()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher, SingleChoice("câu", correctIndex: 0));
        var payload = RoomPayload(questionIds);
        payload["showResultPolicy"] = "AfterClose";
        var (roomId, code) = await CreateRoomAsync(teacher, payload);

        var attempt = await JoinAsync(student, code, "mat-khau-1");
        var attemptId = attempt.GetProperty("attemptId").GetInt32();
        var sc = QuestionOfType(attempt, "SingleChoice");

        var save = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[] { new { examQuestionId = sc.GetProperty("examQuestionId").GetInt32(), value = "0" } }
        });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        var submitted = await Body(await student.PostAsync($"/api/exams/attempts/{attemptId}/submit", null));
        Assert.False(submitted.GetProperty("resultVisible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, submitted.GetProperty("score").ValueKind);

        var closed = await teacher.PostAsync($"/api/exams/{roomId}/close", null);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var afterClose = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.True(afterClose.GetProperty("resultVisible").GetBoolean());
        Assert.Equal(10m, afterClose.GetProperty("score").GetDecimal());
    }

    [Fact]
    public async Task Never_policy_hides_result_from_student_but_shows_teacher()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher, NumberInput("câu", "đúng"));
        var payload = RoomPayload(questionIds);
        payload["showResultPolicy"] = "Never";
        var (roomId, code) = await CreateRoomAsync(teacher, payload);

        var attempt = await JoinAsync(student, code, "mat-khau-1");
        var attemptId = attempt.GetProperty("attemptId").GetInt32();
        var ni = QuestionOfType(attempt, "NumberInput");

        await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[] { new { examQuestionId = ni.GetProperty("examQuestionId").GetInt32(), value = "đúng" } }
        });
        var submitted = await Body(await student.PostAsync($"/api/exams/attempts/{attemptId}/submit", null));
        Assert.False(submitted.GetProperty("resultVisible").GetBoolean());

        await teacher.PostAsync($"/api/exams/{roomId}/close", null);

        var afterClose = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.False(afterClose.GetProperty("resultVisible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, afterClose.GetProperty("score").ValueKind);

        var staffView = await Body(await teacher.GetAsync($"/api/exams/{roomId}/attempts/{attemptId}"));
        Assert.True(staffView.GetProperty("resultVisible").GetBoolean());
        Assert.Equal(10m, staffView.GetProperty("score").GetDecimal());
    }

    [Fact]
    public async Task Past_deadline_attempt_is_auto_submitted_on_read()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher, NumberInput("câu", "1"));
        var payload = RoomPayload(questionIds);
        payload["closesAt"] = DateTime.UtcNow.AddSeconds(2);
        payload["durationMinutes"] = 30;
        var (_, code) = await CreateRoomAsync(teacher, payload);

        var attempt = await JoinAsync(student, code, "mat-khau-1");
        var attemptId = attempt.GetProperty("attemptId").GetInt32();

        await Task.Delay(2600);

        var afterDeadline = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.Equal("Submitted", afterDeadline.GetProperty("status").GetString());
        Assert.True(afterDeadline.GetProperty("autoSubmitted").GetBoolean());
        Assert.True(afterDeadline.GetProperty("resultVisible").GetBoolean());

        var draft = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[]
            {
                new { examQuestionId = QuestionOfType(afterDeadline, "NumberInput").GetProperty("examQuestionId").GetInt32(), value = "9" }
            }
        });
        Assert.Equal(HttpStatusCode.Conflict, draft.StatusCode);
    }

    [Fact]
    public async Task Questions_are_always_ordered_sc_tf_ni()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var qNa = (await CreateQuestionsAsync(teacher, NumberInput("câu trả lời ngắn", "1")))[0];
        var qTf = (await CreateQuestionsAsync(teacher, TrueFalse("câu đúng sai", [true, false, true, false])))[0];
        var qSc = (await CreateQuestionsAsync(teacher, SingleChoice("câu trắc nghiệm", 0)))[0];

        var payload = RoomPayload([qNa, qTf, qSc]);
        payload["shuffleQuestions"] = false;
        payload["shuffleOptions"] = false;
        var (roomId, code) = await CreateRoomAsync(teacher, payload);

        var attempt = await JoinAsync(student, code, "mat-khau-1");
        var types = attempt.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("type").GetString())
            .ToArray();
        Assert.Equal(new[] { "SingleChoice", "TrueFalse", "NumberInput" }, types);

        var detail = await Body(await teacher.GetAsync($"/api/exams/{roomId}"));
        var detailTypes = detail.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("type").GetString())
            .ToArray();
        Assert.Equal(new[] { "SingleChoice", "TrueFalse", "NumberInput" }, detailTypes);
    }

    [Fact]
    public async Task Draft_is_patch__missing_keys_kept_and_empty_value_clears()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher,
            NumberInput("câu 1", "a"),
            NumberInput("câu 2", "b"));
        var (_, code) = await CreateRoomAsync(teacher, RoomPayload(questionIds));

        var attempt = await JoinAsync(student, code, "mat-khau-1");
        var attemptId = attempt.GetProperty("attemptId").GetInt32();
        var qids = attempt.GetProperty("questions").EnumerateArray()
            .Select(q => q.GetProperty("examQuestionId").GetInt32())
            .ToArray();
        Assert.Equal(2, qids.Length);
        var firstId = qids[0];
        var secondId = qids[1];

        var saveFirst = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[] { new { examQuestionId = firstId, value = "a" } }
        });
        Assert.Equal(HttpStatusCode.OK, saveFirst.StatusCode);

        var saveSecond = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[] { new { examQuestionId = secondId, value = "b" } }
        });
        Assert.Equal(HttpStatusCode.OK, saveSecond.StatusCode);

        var afterPatch = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.Equal(2, afterPatch.GetProperty("answeredCount").GetInt32());
        var firstAfterPatch = afterPatch.GetProperty("questions").EnumerateArray()
            .Single(q => q.GetProperty("examQuestionId").GetInt32() == firstId);
        Assert.Equal("a", firstAfterPatch.GetProperty("yourValue").GetString());

        var clearFirst = await student.PutAsJsonAsync($"/api/exams/attempts/{attemptId}/draft", new
        {
            answers = new[] { new { examQuestionId = firstId, value = "" } }
        });
        Assert.Equal(HttpStatusCode.OK, clearFirst.StatusCode);

        var afterClear = await Body(await student.GetAsync($"/api/exams/attempts/{attemptId}"));
        Assert.Equal(1, afterClear.GetProperty("answeredCount").GetInt32());
        var firstAfterClear = afterClear.GetProperty("questions").EnumerateArray()
            .Single(q => q.GetProperty("examQuestionId").GetInt32() == firstId);
        Assert.Equal(JsonValueKind.Null, firstAfterClear.GetProperty("yourValue").ValueKind);
    }

    [Fact]
    public async Task Teacher_reset_lets_student_take_the_exam_again()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var student = await LoginAsync("student", "Student@123");

        var questionIds = await CreateQuestionsAsync(teacher, SingleChoice("câu", correctIndex: 2));
        var (roomId, code) = await CreateRoomAsync(teacher, RoomPayload(questionIds));

        var first = await JoinAsync(student, code, "mat-khau-1");
        var firstId = first.GetProperty("attemptId").GetInt32();
        var sc = QuestionOfType(first, "SingleChoice");
        await student.PutAsJsonAsync($"/api/exams/attempts/{firstId}/draft", new
        {
            answers = new[] { new { examQuestionId = sc.GetProperty("examQuestionId").GetInt32(), value = "2" } }
        });
        await student.PostAsync($"/api/exams/attempts/{firstId}/submit", null);

        var reset = await teacher.PostAsync($"/api/exams/{roomId}/attempts/{firstId}/reset", null);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        var second = await JoinAsync(student, code, "mat-khau-1");
        var secondId = second.GetProperty("attemptId").GetInt32();
        Assert.NotEqual(firstId, secondId);
        Assert.Equal("InProgress", second.GetProperty("status").GetString());
        Assert.Equal(0, second.GetProperty("answeredCount").GetInt32());

        var missing = await student.GetAsync($"/api/exams/attempts/{firstId}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Student_cannot_read_another_students_attempt()
    {
        var teacher = await LoginAsync("teacher", "Teacher@123");
        var studentA = await LoginAsync("student", "Student@123");
        var studentB = _factory.CreateClient();
        var register = await studentB.PostAsJsonAsync("/api/auth/register", new
        {
            email = "hs2@pythagore.test",
            password = "Student@123",
            displayName = "Học sinh 2"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var login = await studentB.PostAsJsonAsync("/api/auth/login", new
        {
            userName = "hs2@pythagore.test",
            password = "Student@123"
        });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using (var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync()))
        {
            studentB.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("accessToken").GetString());
        }

        var questionIds = await CreateQuestionsAsync(teacher, NumberInput("câu", "1"));
        var (_, code) = await CreateRoomAsync(teacher, RoomPayload(questionIds));

        var attemptA = await JoinAsync(studentA, code, "mat-khau-1");
        var attemptIdA = attemptA.GetProperty("attemptId").GetInt32();

        var forbidden = await studentB.GetAsync($"/api/exams/attempts/{attemptIdA}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var draft = await studentB.PutAsJsonAsync($"/api/exams/attempts/{attemptIdA}/draft", new
        {
            answers = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.Forbidden, draft.StatusCode);

        var submit = await studentB.PostAsync($"/api/exams/attempts/{attemptIdA}/submit", null);
        Assert.Equal(HttpStatusCode.Forbidden, submit.StatusCode);
    }

    [Fact]
    public async Task Other_teachers_cannot_manage_a_room_but_admin_can()
    {
        var admin = await LoginAsync("admin", "Admin@123");
        var teacher = await LoginAsync("teacher", "Teacher@123");

        var createTeacher2 = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "teacher2",
            password = "Teacher@123",
            displayName = "Giáo viên 2",
            roles = new[] { "Teacher" }
        });
        Assert.Equal(HttpStatusCode.Created, createTeacher2.StatusCode);
        var teacher2 = await LoginAsync("teacher2", "Teacher@123");

        var questionIds = await CreateQuestionsAsync(teacher, NumberInput("câu", "1"));
        var (roomId, _) = await CreateRoomAsync(teacher, RoomPayload(questionIds));

        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.GetAsync($"/api/exams/{roomId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.PostAsync($"/api/exams/{roomId}/close", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher2.GetAsync($"/api/exams/{roomId}/results")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/exams/{roomId}")).StatusCode);

        var teacher2Rooms = await Body(await teacher2.GetAsync("/api/exams"));
        Assert.Empty(teacher2Rooms.EnumerateArray());
        var teacherRooms = await Body(await teacher.GetAsync("/api/exams"));
        Assert.Contains(teacherRooms.EnumerateArray(), r => r.GetProperty("id").GetInt32() == roomId);
    }
}
