namespace Pythagore.Module.Identity;

public static class AdminRules
{
    public static string? ValidateLock(bool isSelf, bool targetIsAdmin, int activeAdminCount)
    {
        if (isSelf)
            return "Không thể khoá tài khoản của chính mình";
        if (targetIsAdmin && activeAdminCount <= 1)
            return "Không thể khoá Admin cuối cùng";
        return null;
    }

    public static string? ValidateRoleChange(bool isSelf) =>
        isSelf ? "Không thể thay đổi role của chính mình" : null;

    public static string? ValidatePasswordReset(bool isSelf) =>
        isSelf ? "Không thể reset mật khẩu của chính mình qua trang quản trị" : null;
}
