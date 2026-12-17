namespace Pythagore.Module.Identity;

/// <summary>
/// Luật quản trị tài khoản — hàm thuần, không phụ thuộc infrastructure → unit test được.
/// </summary>
public static class AdminRules
{
    /// <summary>Khóa tài khoản: không tự khoá mình, không khoá Admin cuối cùng.</summary>
    public static string? ValidateLock(bool isSelf, bool targetIsAdmin, int activeAdminCount)
    {
        if (isSelf)
            return "Không thể khoá tài khoản của chính mình";
        if (targetIsAdmin && activeAdminCount <= 1)
            return "Không thể khoá Admin cuối cùng";
        return null;
    }

    /// <summary>Đổi role: không tự đổi role của mình (chặn self-demotion làm mất quyền Admin).</summary>
    public static string? ValidateRoleChange(bool isSelf) =>
        isSelf ? "Không thể thay đổi role của chính mình" : null;

    /// <summary>Đổi mật khẩu: không tự đổi qua endpoint quản trị (dùng forgot-flow sau này).</summary>
    public static string? ValidatePasswordReset(bool isSelf) =>
        isSelf ? "Không thể reset mật khẩu của chính mình qua trang quản trị" : null;
}
