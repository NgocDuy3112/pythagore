using Pythagore.Module.Identity;

namespace Pythagore.Tests;

public class AdminRulesTests
{
    [Fact]
    public void Lock_rejects_locking_yourself()
    {
        var error = AdminRules.ValidateLock(isSelf: true, targetIsAdmin: false, activeAdminCount: 3);
        Assert.Equal("Không thể khoá tài khoản của chính mình", error);
    }

    [Fact]
    public void Lock_rejects_locking_the_last_admin()
    {
        var error = AdminRules.ValidateLock(isSelf: false, targetIsAdmin: true, activeAdminCount: 1);
        Assert.Equal("Không thể khoá Admin cuối cùng", error);
    }

    [Fact]
    public void Lock_allows_locking_admin_when_other_active_admins_exist()
    {
        Assert.Null(AdminRules.ValidateLock(isSelf: false, targetIsAdmin: true, activeAdminCount: 2));
    }

    [Fact]
    public void Lock_allows_locking_a_normal_user()
    {
        Assert.Null(AdminRules.ValidateLock(isSelf: false, targetIsAdmin: false, activeAdminCount: 1));
    }

    [Fact]
    public void Role_change_rejects_self_modification()
    {
        Assert.Equal("Không thể thay đổi role của chính mình", AdminRules.ValidateRoleChange(isSelf: true));
        Assert.Null(AdminRules.ValidateRoleChange(isSelf: false));
    }

    [Fact]
    public void Password_reset_rejects_self_modification()
    {
        Assert.NotNull(AdminRules.ValidatePasswordReset(isSelf: true));
        Assert.Null(AdminRules.ValidatePasswordReset(isSelf: false));
    }
}
