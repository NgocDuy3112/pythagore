using Microsoft.EntityFrameworkCore;

namespace Pythagore.Module.Challenge;

public class ChallengeDbContext(DbContextOptions<ChallengeDbContext> options)
    : DbContext(options)
{
    public DbSet<ChallengeAnswer> Answers => Set<ChallengeAnswer>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("challenge");

        builder.Entity<ChallengeAnswer>(entity =>
        {
            entity.Property(x => x.UserId).HasMaxLength(64);
            entity.Property(x => x.SelectedValue).HasMaxLength(512);
            entity.HasIndex(x => new { x.UserId, x.Date, x.QuestionId }).IsUnique();
        });
    }
}
