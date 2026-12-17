using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
            .AddEntityFrameworkStores<IdentityModuleDbContext>();

        services.AddSingleton<ITokenService, TokenService>();

        return services;
    }
}
