using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Pythagore.Module.Identity;

/// <summary>Seed idempotent: role + tài khoản demo cho 3 role (mật khẩu lấy từ config Seed:*).</summary>
public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger)
    {
        var config = services.GetRequiredService<IConfiguration>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        await EnsureUserAsync(userManager, "admin", "admin@pythagore.local",
            config["Seed:AdminPassword"] ?? "Admin@123", Roles.Admin, logger);
        await EnsureUserAsync(userManager, "teacher", "teacher@pythagore.local",
            config["Seed:TeacherPassword"] ?? "Teacher@123", Roles.Teacher, logger);
        await EnsureUserAsync(userManager, "student", "student@pythagore.local",
            config["Seed:StudentPassword"] ?? "Student@123", Roles.Student, logger);

        var passwordKeys = new[] { "Seed:AdminPassword", "Seed:TeacherPassword", "Seed:StudentPassword" };
        if (passwordKeys.Any(key => string.IsNullOrWhiteSpace(config[key])))
            logger.LogWarning("Seed dùng mật khẩu mặc định — BẮT BUỘC đổi qua biến môi trường Seed:*Password ở môi trường thật");
    }

    private static async Task EnsureUserAsync(
        UserManager<ApplicationUser> users,
        string userName,
        string email,
        string password,
        string role,
        ILogger logger)
    {
        if (await users.FindByNameAsync(userName) is not null)
            return;

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            EmailConfirmed = true,
            DisplayName = userName
        };

        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Seed user '{userName}' failed: {errors}");
        }

        await users.AddToRoleAsync(user, role);
        logger.LogInformation("Seeded {Role} user '{User}'", role, userName);
    }
}
