namespace Pythagore.BuildingBlocks;

/// <summary>Tên policy RBAC — hằng số thuần, module nào cũng tham chiếu được.</summary>
public static class Policies
{
    /// <summary>Chỉ Admin.</summary>
    public const string AdminOnly = nameof(AdminOnly);

    /// <summary>Giáo viên hoặc Admin — dùng cho tài liệu, câu hỏi, phòng thi (Phase 2–4).</summary>
    public const string TeacherOrAdmin = nameof(TeacherOrAdmin);
}
