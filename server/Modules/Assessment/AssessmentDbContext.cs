using Microsoft.EntityFrameworkCore;

namespace Pythagore.Module.Assessment;

public class AssessmentDbContext(DbContextOptions<AssessmentDbContext> options)
    : DbContext(options)
{
    public DbSet<ExamRoom> Rooms => Set<ExamRoom>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<ExamAttempt> Attempts => Set<ExamAttempt>();
    public DbSet<AttemptAnswer> Answers => Set<AttemptAnswer>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("assessment");

        builder.Entity<ExamRoom>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(16);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.PasswordHash).HasMaxLength(256);
            entity.Property(x => x.ShowResultPolicy).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasMany(x => x.Questions)
                .WithOne(q => q.Room)
                .HasForeignKey(q => q.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.Attempts)
                .WithOne(a => a.Room)
                .HasForeignKey(a => a.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ExamQuestion>(entity =>
        {
            entity.Property(x => x.Snapshot).HasColumnType("jsonb");
            entity.HasIndex(x => new { x.RoomId, x.Order }).IsUnique();
        });

        builder.Entity<ExamAttempt>(entity =>
        {
            entity.Property(x => x.StudentName).HasMaxLength(200);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.QuestionSet).HasColumnType("jsonb");
            entity.HasIndex(x => new { x.RoomId, x.UserId }).IsUnique();
            entity.HasMany(x => x.Answers)
                .WithOne(a => a.Attempt)
                .HasForeignKey(a => a.AttemptId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AttemptAnswer>(entity =>
        {
            entity.Property(x => x.Value).HasMaxLength(512);
            entity.HasIndex(x => new { x.AttemptId, x.ExamQuestionId }).IsUnique();
            entity.HasIndex(x => new { x.AttemptId, x.QuestionIndex }).IsUnique();
        });
    }
}
