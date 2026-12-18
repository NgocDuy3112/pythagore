import http.cookiejar
import json
import sys
import urllib.error
import urllib.request
import uuid
from datetime import datetime, timedelta, timezone

BASE = "http://localhost:8088"
results = []


def check(name, condition, detail=""):
    results.append((name, bool(condition)))
    mark = "✓" if condition else "✗"
    extra = f" — {detail}" if detail and not condition else ""
    print(f"  [{mark}] {name}{extra}")


def opener():
    return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))


def req(op, method, path, token=None, body=None, ctype="application/json", raw=None):
    request = urllib.request.Request(BASE + path, method=method)
    if token:
        request.add_header("Authorization", f"Bearer {token}")
    data = None
    if raw is not None:
        data = raw
        request.add_header("Content-Type", ctype)
    elif body is not None:
        data = json.dumps(body).encode()
        request.add_header("Content-Type", ctype)
    try:
        with op.open(request, data, timeout=15) as response:
            payload = response.read()
            status = response.status
            headers = dict(response.headers)
    except urllib.error.HTTPError as error:
        payload = error.read()
        status = error.code
        headers = dict(error.headers)
    try:
        parsed = json.loads(payload) if "json" in headers.get("Content-Type", "") else payload
    except Exception:
        parsed = payload
    return status, parsed, headers


def login(op, user, password):
    status, data, _ = req(op, "POST", "/api/auth/login", body={"userName": user, "password": password})
    if status != 200:
        return None, status
    return data["accessToken"], status


def me(op, token):
    status, data, _ = req(op, "GET", "/api/auth/me", token=token)
    return status, data


print("=== A. AUTH ===")
op = opener()
admin_token, status = login(op, "admin", "Admin@123")
check("admin đăng nhập", status == 200 and admin_token)
status, admin_me = me(op, admin_token)
check("me trả về roles", status == 200 and "Admin" in admin_me["roles"], str(admin_me))

status, _, _ = req(op, "POST", "/api/auth/login", body={"userName": "admin", "password": "sai"})
check("sai mật khẩu → 401", status == 401)

status, _, _ = req(op, "GET", "/api/auth/me")
check("không token → 401", status == 401)

student_token, status = login(op, "student", "Student@123")
status, student_me = me(op, student_token)
check("student chỉ có role Student", status == 200 and student_me["roles"] == ["Student"])

test_email = f"e2e{uuid.uuid4().hex[:10]}@test.local"
status, _, _ = req(op, "POST", "/api/auth/register",
                   body={"email": test_email, "password": "Sv@12345", "displayName": "E2E SV"})
check("tự đăng ký Student → 201", status == 201)
reg_token, status = login(op, test_email, "Sv@12345")
status, reg_me = me(op, reg_token)
check("user mới đăng nhập, role Student", status == 200 and reg_me["roles"] == ["Student"])

status, _, _ = req(op, "POST", "/api/auth/register", body={"email": test_email, "password": "Sv@12345"})
check("email trùng → 400", status == 400)

jar_op = opener()
login(jar_op, "admin", "Admin@123")
first_token = login(jar_op, "admin", "Admin@123")[0]
_, refresh_body, _ = req(jar_op, "POST", "/api/auth/refresh")
second_token = refresh_body.get("accessToken") if isinstance(refresh_body, dict) else None
check("refresh xoay token (cookie)", second_token and second_token != first_token)

teacher_token, _ = login(op, "teacher", "Teacher@123")
status, _, _ = req(op, "GET", "/api/users", token=teacher_token)
check("teacher gọi /api/users → 403", status == 403)

status, users, _ = req(op, "GET", "/api/users", token=admin_token)
e2e_user = next((u for u in users["items"] if u["userName"] == test_email), None)
check("admin list thấy user E2E", e2e_user is not None)

status, _, _ = req(op, "PUT", f"/api/users/{e2e_user['id']}", token=admin_token,
                   body={"email": test_email, "displayName": "E2E Đổi tên", "roles": ["Student"]})
check("admin sửa user → 204", status == 204)

status, _, _ = req(op, "POST", f"/api/users/{e2e_user['id']}/password", token=admin_token,
                   body={"password": "Moi@12345"})
check("reset mật khẩu → 204", status == 204)
_, status = login(op, test_email, "Moi@12345")
check("login mật khẩu mới → 200", status == 200)

status, admin_info, _ = req(op, "GET", "/api/auth/me", token=admin_token)
status, _, _ = req(op, "POST", f"/api/users/{admin_info['id']}/lock", token=admin_token,
                   body={"locked": True})
check("admin tự khoá → 400", status == 400)

status, _, _ = req(op, "POST", f"/api/users/{e2e_user['id']}/lock", token=admin_token,
                   body={"locked": True})
check("khoá user E2E → 204", status == 204)
status, _, _ = req(op, "POST", "/api/auth/login", body={"userName": test_email, "password": "Moi@12345"})
check("user đã khoá login → 423", status == 423)
status, _, _ = req(op, "POST", f"/api/users/{e2e_user['id']}/lock", token=admin_token,
                   body={"locked": False})
check("mở khoá → login lại 200", status == 204 and login(op, test_email, "Moi@12345")[1] == 200)

print("=== B. TÀI LIỆU ===")
pdf_bytes = b"%PDF-1.4 e2e-test-content"
boundary = uuid.uuid4().hex


def multipart(fields, file_field, file_name, file_bytes, content_type="application/pdf"):
    parts = []
    for key, value in fields.items():
        parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"{key}\"\r\n\r\n{value}\r\n".encode())
    parts.append(
        f"--{boundary}\r\nContent-Disposition: form-data; name=\"{file_field}\"; filename=\"{file_name}\"\r\n"
        f"Content-Type: {content_type}\r\n\r\n".encode()
    )
    parts.append(file_bytes)
    parts.append(f"\r\n--{boundary}--\r\n".encode())
    return b"".join(parts)


status, data, _ = req(op, "POST", "/api/documents", token=teacher_token,
                      raw=multipart({"visibility": "Public", "tags": "toan,e2e", "name": "Tài liệu E2E"},
                                    "file", "e2e.pdf", pdf_bytes),
                      ctype=f"multipart/form-data; boundary={boundary}")
public_doc_id = data.get("id") if status == 201 else None
check("teacher upload public → 201", status == 201)

status, doc_list, _ = req(op, "GET", "/api/documents", token=student_token)
public_doc = next((d for d in doc_list if d["id"] == public_doc_id), None)
check("student thấy doc public", public_doc is not None)
check("tags đúng", public_doc and public_doc["tags"] == ["e2e", "toan"], str(public_doc and public_doc["tags"]))

status, content, headers = req(op, "GET", f"/api/documents/{public_doc_id}/content", token=student_token)
check("student tải content → 200 pdf", status == 200 and content == pdf_bytes
      and headers.get("Content-Type") == "application/pdf")

boundary = uuid.uuid4().hex
status, data, _ = req(op, "POST", "/api/documents", token=teacher_token,
                      raw=multipart({"visibility": "Owner", "name": "Tài liệu riêng"},
                                    "file", "rieng.pdf", pdf_bytes),
                      ctype=f"multipart/form-data; boundary={boundary}")
private_doc_id = data.get("id") if status == 201 else None
check("teacher upload riêng tư → 201", status == 201)

status, doc_list, _ = req(op, "GET", "/api/documents", token=student_token)
check("student KHÔNG thấy doc riêng", all(d["id"] != private_doc_id for d in doc_list))
status, _, _ = req(op, "GET", f"/api/documents/{private_doc_id}", token=student_token)
check("student GET doc riêng → 404", status == 404)

status, _, _ = req(op, "POST", "/api/documents", token=student_token,
                   raw=multipart({}, "file", "hs.pdf", pdf_bytes),
                   ctype=f"multipart/form-data; boundary={boundary}")
check("student upload → 403", status == 403)

status, data, _ = req(op, "POST", "/api/documents", token=teacher_token,
                         raw=multipart({}, "file", "virus.exe", b"MZ..."),
                         ctype=f"multipart/form-data; boundary={boundary}")
check("upload .exe → 400", status == 400 and "không được phép" in data.get("error", ""))

status, data, _ = req(op, "POST", "/api/folders", token=teacher_token,
                         body={"name": f"E2E {uuid.uuid4().hex[:8]}"})
folder_id = data.get("id") if status == 201 else None
check("tạo folder → 201", status == 201)

boundary = uuid.uuid4().hex
status, data, _ = req(op, "POST", "/api/documents", token=teacher_token,
                         raw=multipart({"folderId": str(folder_id), "visibility": "Owner"},
                                       "file", "trong-folder.pdf", pdf_bytes),
                         ctype=f"multipart/form-data; boundary={boundary}")
foldered_id = data.get("id") if status == 201 else None
status, detail, _ = req(op, "GET", f"/api/documents/{foldered_id}", token=teacher_token)
check("doc nằm trong folder", status == 200 and detail["folderId"] == folder_id)

status, _, _ = req(op, "DELETE", f"/api/documents/{foldered_id}", token=teacher_token)
check("chủ xoá doc → 204", status == 204)
status, _, _ = req(op, "GET", f"/api/documents/{foldered_id}/content", token=teacher_token)
check("content sau xoá → 404", status == 404)

print("=== C. CÂU HỎI ===")
sc_payload = {
    "type": "SingleChoice", "domain": "KhaoSatHamSo",
    "statement": "E2E: đạo hàm của $x^2$ ?", "difficulty": "Easy", "visibility": "Public",
    "options": [{"text": "$2x$", "correct": True}, {"text": "$x$", "correct": False},
                {"text": "$0$", "correct": False}, {"text": "$1$", "correct": False}],
}
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=sc_payload)
sc_id = data.get("id") if status == 201 else None
check("tạo Trắc nghiệm → 201", status == 201)

tf_payload = {
    "type": "TrueFalse", "domain": "LuongGiac", "statement": "E2E: các ý đúng/sai?",
    "difficulty": "Medium", "visibility": "Public",
    "options": [{"text": "ý 1", "correct": True}, {"text": "ý 2", "correct": False},
                {"text": "ý 3", "correct": False}, {"text": "ý 4", "correct": True}],
}
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=tf_payload)
tf_id = data.get("id") if status == 201 else None
check("tạo Đúng/Sai → 201", status == 201)

na_payload = {"type": "NumberInput", "domain": "CapSo", "statement": "E2E: 1+2+...+10?",
              "correctValue": "55", "difficulty": "Easy", "visibility": "Public"}
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=na_payload)
na_id = data.get("id") if status == 201 else None
check("tạo Trả lời ngắn → 201", status == 201)

priv_payload = dict(sc_payload, statement="E2E: câu riêng tư", visibility="Private")
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=priv_payload)
priv_q_id = data.get("id") if status == 201 else None

status, sc_detail, _ = req(op, "GET", f"/api/questions/{sc_id}", token=teacher_token)
check("teacher thấy đáp án SC", status == 200 and sc_detail["answersVisible"]
      and [i for i, o in enumerate(sc_detail["options"]) if o["correct"]] == [0])

status, q_list, _ = req(op, "GET", "/api/questions?size=100", token=student_token)
e2e_q = [q for q in q_list["items"] if q["id"] in (sc_id, tf_id, na_id)]
check("student thấy 3 câu public", len(e2e_q) == 3)
check("student redacted (không đáp án)", all(
    not q["answersVisible"] and q["correctValue"] is None
    and all(o["correct"] is None for o in q["options"]) for q in e2e_q))
check("student không thấy câu riêng", all(q["id"] != priv_q_id for q in q_list["items"]))

status, _, _ = req(op, "GET", f"/api/questions/{priv_q_id}", token=student_token)
check("student GET câu riêng → 404", status == 404)

status, _, _ = req(op, "POST", "/api/questions", token=student_token, body=sc_payload)
check("student tạo câu → 403", status == 403)

bad_payload = dict(sc_payload, options=sc_payload["options"][:3])
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=bad_payload)
check("SC 3 phương án → 400", status == 400 and "4 phương án" in data.get("error", ""))

status, tf_list, _ = req(op, "GET", "/api/questions?domain=LuongGiac&size=100", token=student_token)
check("filter domain=LuongGiac", any(q["id"] == tf_id for q in tf_list["items"]))

boundary = uuid.uuid4().hex
png_bytes = bytes([137, 80, 78, 71, 13, 10, 26, 10]) + b"e2e"
status, data, _ = req(op, "POST", "/api/question-images", token=teacher_token,
                         raw=multipart({}, "file", "e2e.png", png_bytes, "image/png"),
                         ctype=f"multipart/form-data; boundary={boundary}")
img_url = data.get("url") if status == 200 else None
check("upload ảnh câu hỏi → url", status == 200 and img_url and img_url.startswith("/api/question-images/"))

anon = opener()
status, img_bytes, headers = req(anon, "GET", img_url)
check("fetch ảnh anonymous → 200", status == 200 and img_bytes == png_bytes
      and headers.get("Content-Type") == "image/png")

status, _, _ = req(op, "POST", "/api/questions/bulk", token=teacher_token,
                   body={"ids": [sc_id, tf_id, na_id, priv_q_id], "delete": True})
check("bulk xoá 4 câu → 204", status == 204)
status, _, _ = req(op, "GET", f"/api/questions/{sc_id}", token=teacher_token)
check("câu đã xoá → 404", status == 404)

status, filtered, _ = req(op, "GET", "/api/questions?visibility=Private&size=100", token=student_token)
check("student lọc Private → 0", filtered.get("total") == 0)

print("=== D. DỌN DỮ LIỆU ===")
status, _, _ = req(op, "DELETE", f"/api/documents/{public_doc_id}", token=teacher_token)
check("xoá doc public", status == 204)
status, _, _ = req(op, "DELETE", f"/api/documents/{private_doc_id}", token=teacher_token)
check("xoá doc riêng", status == 204)
status, _, _ = req(op, "DELETE", f"/api/folders/{folder_id}", token=teacher_token)
check("xoá folder", status == 204)
status, _, _ = req(op, "POST", f"/api/users/{e2e_user['id']}/lock", token=admin_token,
                   body={"locked": True})
check("khoá user E2E (dọn)", status == 204)

print("=== E. PHÒNG THI ===")
e_sc_payload = {
    "type": "SingleChoice", "domain": "KhaoSatHamSo",
    "statement": "E2E đề thi: 1+1 = ?", "difficulty": "Easy", "visibility": "Public",
    "options": [{"text": "1", "correct": False}, {"text": "2", "correct": True},
                {"text": "3", "correct": False}, {"text": "4", "correct": False}],
}
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=e_sc_payload)
e_sc_id = data.get("id") if status == 201 else None

e_tf_payload = {
    "type": "TrueFalse", "domain": "CapSo", "statement": "E2E đề thi: các ý đúng/sai?",
    "difficulty": "Easy", "visibility": "Public",
    "options": [{"text": "ý 1", "correct": True}, {"text": "ý 2", "correct": False},
                {"text": "ý 3", "correct": True}, {"text": "ý 4", "correct": False}],
}
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=e_tf_payload)
e_tf_id = data.get("id") if status == 201 else None

e_na_payload = {"type": "NumberInput", "domain": "DaySo", "statement": "E2E đề thi: 2^3 = ?",
                "correctValue": "8", "difficulty": "Easy", "visibility": "Public"}
status, data, _ = req(op, "POST", "/api/questions", token=teacher_token, body=e_na_payload)
e_na_id = data.get("id") if status == 201 else None
check("tạo 3 câu cho đề thi", all(x is not None for x in (e_sc_id, e_tf_id, e_na_id)))

now = datetime.now(timezone.utc)
status, data, _ = req(op, "POST", "/api/exams", token=teacher_token, body={
    "title": "E2E: Phòng thi demo", "password": "e2e-pass-1",
    "opensAt": (now - timedelta(minutes=5)).isoformat(),
    "closesAt": (now + timedelta(hours=2)).isoformat(),
    "durationMinutes": 30, "shuffleQuestions": True, "shuffleOptions": True,
    "showResultPolicy": "Immediate",
    "questionIds": [e_sc_id, e_tf_id, e_na_id],
})
check("tạo phòng thi → 201 + mã phòng", status == 201 and len(data.get("code", "")) >= 6)
room_id, room_code = data.get("id"), data.get("code")

status, data, _ = req(op, "POST", f"/api/exams/join/{room_code}", token=student_token,
                      body={"password": "sai-mat-khau"})
check("vào phòng sai mật khẩu → 400", status == 400 and "Sai mật khẩu" in data.get("error", ""))

status, attempt, _ = req(op, "POST", f"/api/exams/join/{room_code}", token=student_token,
                         body={"password": "e2e-pass-1"})
check("vào phòng đúng mật khẩu → InProgress",
      status == 200 and attempt.get("status") == "InProgress")
attempt_id = attempt.get("attemptId")
check("attempt đủ 3 câu", attempt.get("questionCount") == 3)
check("ẩn đáp án khi đang làm bài", all(
    q.get("correctText") is None and q.get("correctFlags") is None and q.get("isCorrect") is None
    for q in attempt.get("questions", [])))

order1 = [q["examQuestionId"] for q in attempt["questions"]]
status, attempt2, _ = req(op, "GET", f"/api/exams/attempts/{attempt_id}", token=student_token)
order2 = [q["examQuestionId"] for q in attempt2["questions"]]
check("xáo trộn cố định qua nhiều lần đọc", status == 200 and len(order1) == 3 and order1 == order2)

sc_q = next(q for q in attempt["questions"] if q["type"] == "SingleChoice")
tf_q = next(q for q in attempt["questions"] if q["type"] == "TrueFalse")
na_q = next(q for q in attempt["questions"] if q["type"] == "NumberInput")
status, _, _ = req(op, "PUT", f"/api/exams/attempts/{attempt_id}/draft", token=student_token,
                   body={"answers": [
                       {"examQuestionId": sc_q["examQuestionId"], "value": "1"},
                       {"examQuestionId": tf_q["examQuestionId"], "value": "1010"},
                       {"examQuestionId": na_q["examQuestionId"], "value": "8"}]})
check("autosave draft → 200", status == 200)

status, _, _ = req(op, "PUT", f"/api/exams/attempts/{attempt_id}/draft", token=student_token,
                   body={"answers": [{"examQuestionId": na_q["examQuestionId"], "value": "8"}]})
status, attempt_p, _ = req(op, "GET", f"/api/exams/attempts/{attempt_id}", token=student_token)
check("draft là patch — câu thiếu không bị xoá",
      status == 200 and attempt_p.get("answeredCount") == 3)

status, _, _ = req(op, "PUT", f"/api/exams/attempts/{attempt_id}/draft", token=student_token,
                   body={"answers": [{"examQuestionId": sc_q["examQuestionId"], "value": ""}]})
status, attempt_c, _ = req(op, "GET", f"/api/exams/attempts/{attempt_id}", token=student_token)
sc_after_clear = next(q for q in attempt_c["questions"]
                      if q["examQuestionId"] == sc_q["examQuestionId"])
check("gửi value rỗng → xoá câu trả lời",
      status == 200 and attempt_c.get("answeredCount") == 2
      and sc_after_clear.get("yourValue") is None)

status, _, _ = req(op, "PUT", f"/api/exams/attempts/{attempt_id}/draft", token=student_token,
                   body={"answers": [{"examQuestionId": sc_q["examQuestionId"], "value": "1"}]})
check("lưu lại câu đã xoá → 200", status == 200)

status, result, _ = req(op, "POST", f"/api/exams/attempts/{attempt_id}/submit", token=student_token)
check("nộp bài → 10/10 + hiện kết quả",
      status == 200 and result.get("score") == 10 and result.get("resultVisible") is True)
check("từng câu đều đúng", status == 200 and all(q.get("isCorrect") for q in result.get("questions", [])))

status, _, _ = req(op, "POST", f"/api/exams/attempts/{attempt_id}/submit", token=student_token)
check("nộp lần 2 → 409", status == 409)

status, _, _ = req(op, "PUT", f"/api/exams/attempts/{attempt_id}/draft", token=student_token,
                   body={"answers": []})
check("sửa đáp án sau khi nộp → 409", status == 409)

status, results_data, _ = req(op, "GET", f"/api/exams/{room_id}/results", token=teacher_token)
row = next((a for a in results_data.get("attempts", []) if a.get("attemptId") == attempt_id), None)
check("GV thấy điểm + số câu đúng",
      status == 200 and row and row.get("score") == 10 and row.get("correctCount") == 3)

status, staff_view, _ = req(op, "GET", f"/api/exams/{room_id}/attempts/{attempt_id}", token=teacher_token)
check("GV xem chi tiết trả lời từng câu",
      status == 200 and staff_view.get("resultVisible") is True)

status, _, _ = req(op, "POST", f"/api/exams/{room_id}/attempts/{attempt_id}/reset", token=teacher_token)
check("GV cho làm lại → 204", status == 204)

status, attempt3, _ = req(op, "POST", f"/api/exams/join/{room_code}", token=student_token,
                          body={"password": "e2e-pass-1"})
check("HS làm lại được (attempt mới, chưa trả lời)",
      status == 200 and attempt3.get("attemptId") != attempt_id
      and attempt3.get("answeredCount") == 0)

status, _, _ = req(op, "POST", f"/api/exams/{room_id}/close", token=teacher_token)
check("đóng phòng → 200", status == 200)

status, data, _ = req(op, "POST", f"/api/exams/join/{room_code}", token=admin_token,
                      body={"password": "e2e-pass-1"})
check("vào phòng sau khi đóng (chưa có attempt) → 400",
      status == 400 and "đã đóng" in data.get("error", ""))

status, _, _ = req(op, "GET", "/api/exams", token=student_token)
check("student không thấy danh sách phòng → 403", status == 403)

status, _, _ = req(op, "POST", "/api/questions/bulk", token=teacher_token,
                   body={"ids": [e_sc_id, e_tf_id, e_na_id], "delete": True})
check("dọn câu E (bulk xoá) → 204", status == 204)

passed = sum(1 for _, ok in results if ok)
failed = [(name, ) for name, ok in results if not ok]
print(f"\n{'='*50}")
print(f"KẾT QUẢ QUA COMPOSE: {passed}/{len(results)} đạt")
if failed:
    for (name, ) in failed:
        print(f"  FAIL: {name}")
sys.exit(1 if failed else 0)
