using Microsoft.EntityFrameworkCore;

namespace Pythagore.Module.QuestionBank;

public class QuestionBankDbContext(DbContextOptions<QuestionBankDbContext> options)
    : DbContext(options)
{
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();
    public DbSet<QuestionFolder> QuestionFolders => Set<QuestionFolder>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("questionbank");

        builder.Entity<QuestionFolder>(entity =>
        {
            entity.HasIndex(x => new { x.OwnerId, x.Name }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(128);
        });

        builder.Entity<Question>(entity =>
        {
            entity.Property(x => x.Statement).HasColumnType("text");
            entity.Property(x => x.Solution).HasColumnType("text");
            entity.Property(x => x.CorrectValue).HasMaxLength(50);
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.Domain).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Difficulty).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Visibility).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => x.Visibility);
            entity.HasIndex(x => x.Domain);
            entity.HasOne(x => x.Folder)
                .WithMany()
                .HasForeignKey(x => x.FolderId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Options)
                .WithOne(o => o.Question)
                .HasForeignKey(o => o.QuestionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<QuestionOption>(entity =>
        {
            entity.Property(x => x.Text).HasMaxLength(1000);
            entity.HasIndex(x => new { x.QuestionId, x.Order });
        });
    }
}
