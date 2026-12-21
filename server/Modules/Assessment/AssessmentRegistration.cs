using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Pythagore.Module.Assessment;

public static class AssessmentRegistration
{
    public static IServiceCollection AddAssessmentModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Pythagore") ?? "";
        services.AddDbContext<AssessmentDbContext>(options =>
        {
            if (connectionString.StartsWith("InMemory:", StringComparison.OrdinalIgnoreCase))
                options.UseInMemoryDatabase(connectionString["InMemory:".Length..]);
            else
                options.UseNpgsql(connectionString, npg => npg.MigrationsHistoryTable("__migrations", "assessment"));
        });
        services.AddScoped<IAttemptStatsReader, AttemptStatsReader>();
        services.AddHostedService<AutoSubmitWorker>();
        return services;
    }
}
