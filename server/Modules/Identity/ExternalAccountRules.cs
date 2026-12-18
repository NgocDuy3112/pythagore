namespace Pythagore.Module.Identity;

public static class ExternalAccountRules
{
    public const string UseExistingLogin = "ExistingLogin";
    public const string LinkToLocal = "Link";
    public const string CreateNew = "Create";

    public static string? ValidateClaims(string? email, bool emailVerified)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "Tài khoản bên thứ ba không có email";
        if (!emailVerified)
            return "Email chưa được xác minh bên thứ ba";
        return null;
    }

    public static string Decide(bool loginExists, bool userWithEmailExists) =>
        loginExists ? UseExistingLogin
        : userWithEmailExists ? LinkToLocal
        : CreateNew;
}
