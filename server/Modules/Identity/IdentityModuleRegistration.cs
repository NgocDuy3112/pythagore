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

        var connectionString = configuration.GetConnectionString("Pythagore") ?? "";
        services.AddDbContext<IdentityModuleDbContext>(options =>
        {
            if (connectionString.StartsWith("InMemory:", StringComparison.OrdinalIgnoreCase))
                options.UseInMemoryDatabase(connectionString["InMemory:".Length..]);
            else
                options.UseNpgsql(connectionString, npg => npg.MigrationsHistoryTable("__migrations", "identity"));
        });

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.Password.RequireNonAlphanumeric = true;
            })
            .AddRoles<IdentityRole>()
            .AddDefaultTokenProviders()
            .AddEntityFrameworkStores<IdentityModuleDbContext>();

        services.AddSingleton<ITokenService, TokenService>();

        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policies.AdminOnly, policy => policy.RequireRole(Roles.Admin));
            options.AddPolicy(Policies.TeacherOrAdmin, policy => policy.RequireRole(Roles.Teacher, Roles.Admin));
        });

        return services;
    }
}
