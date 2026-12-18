using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Pythagore.Module.QuestionBank;

public static class QuestionBankRegistration
{
    public static IServiceCollection AddQuestionBankModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Pythagore") ?? "";
        services.AddDbContext<QuestionBankDbContext>(options =>
        {
            if (connectionString.StartsWith("InMemory:", StringComparison.OrdinalIgnoreCase))
                options.UseInMemoryDatabase(connectionString["InMemory:".Length..]);
            else
                options.UseNpgsql(connectionString, npg => npg.MigrationsHistoryTable("__migrations", "questionbank"));
        });
        services.AddScoped<IQuestionReader, QuestionReader>();
        return services;
    }
}
