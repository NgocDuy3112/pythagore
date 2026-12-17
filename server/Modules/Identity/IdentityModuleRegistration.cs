using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pythagore.BuildingBlocks;

namespace Pythagore.Module.Identity;

public static class IdentityModuleRegistration
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));

        services.AddDbContext<IdentityModuleDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("Pythagore"),
                npg => npg.MigrationsHistoryTable("__migrations", "identity")));

        // AddIdentityCore: chỉ UserManager/RoleManager, KHÔNG đăng ký cookie scheme
        // (auth hoàn toàn qua JWT — xem Program.cs)
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.Password.RequireNonAlphanumeric = true;
            })
            .AddRoles<IdentityRole>()
            .AddDefaultTokenProviders() // cần cho GeneratePasswordResetTokenAsync
            .AddEntityFrameworkStores<IdentityModuleDbContext>();

        services.AddSingleton<ITokenService, TokenService>();

        // Policy RBAC — toàn bộ endpoint module khác sẽ xài tên này
        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policies.AdminOnly, policy => policy.RequireRole(Roles.Admin));
            options.AddPolicy(Policies.TeacherOrAdmin, policy => policy.RequireRole(Roles.Teacher, Roles.Admin));
        });

        return services;
    }
}
