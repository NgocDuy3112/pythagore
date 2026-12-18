using Pythagore.Module.Identity;

namespace Pythagore.Tests;

public class ExternalAccountRulesTests
{
    [Fact]
    public void Missing_email_is_rejected()
    {
        Assert.Equal("Tài khoản bên thứ ba không có email",
            ExternalAccountRules.ValidateClaims(null, emailVerified: true));
        Assert.Equal("Tài khoản bên thứ ba không có email",
            ExternalAccountRules.ValidateClaims("  ", emailVerified: true));
    }

    [Fact]
    public void Unverified_email_is_rejected()
    {
        Assert.Equal("Email chưa được xác minh bên thứ ba",
            ExternalAccountRules.ValidateClaims("a@b.com", emailVerified: false));
    }

    [Fact]
    public void Verified_email_passes()
    {
        Assert.Null(ExternalAccountRules.ValidateClaims("a@b.com", emailVerified: true));
    }

    [Fact]
    public void Existing_login_wins_over_local_user()
    {
        Assert.Equal(ExternalAccountRules.UseExistingLogin,
            ExternalAccountRules.Decide(loginExists: true, userWithEmailExists: true));
        Assert.Equal(ExternalAccountRules.UseExistingLogin,
            ExternalAccountRules.Decide(loginExists: true, userWithEmailExists: false));
    }

    [Fact]
    public void Local_user_with_same_email_gets_linked()
    {
        Assert.Equal(ExternalAccountRules.LinkToLocal,
            ExternalAccountRules.Decide(loginExists: false, userWithEmailExists: true));
    }

    [Fact]
    public void Unknown_account_gets_created()
    {
        Assert.Equal(ExternalAccountRules.CreateNew,
            ExternalAccountRules.Decide(loginExists: false, userWithEmailExists: false));
    }
}
