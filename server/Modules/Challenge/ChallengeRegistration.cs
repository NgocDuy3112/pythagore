using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Pythagore.Module.Challenge;

public static class ChallengeRegistration
{
    public static IServiceCollection AddChallengeModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Pythagore") ?? "";
        services.AddDbContext<ChallengeDbContext>(options =>
        {
            if (connectionString.StartsWith("InMemory:", StringComparison.OrdinalIgnoreCase))
                options.UseInMemoryDatabase(connectionString["InMemory:".Length..]);
            else
                options.UseNpgsql(connectionString, npg => npg.MigrationsHistoryTable("__migrations", "challenge"));
        });
        return services;
    }
}
