using Microsoft.EntityFrameworkCore;

namespace Pythagore.Module.Documents;

public class DocumentsModuleDbContext(DbContextOptions<DocumentsModuleDbContext> options)
    : DbContext(options)
{
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentTag> DocumentTags => Set<DocumentTag>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("documents");

        builder.Entity<Folder>(entity =>
        {
            entity.HasIndex(x => new { x.OwnerId, x.Name }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(128);
        });

        builder.Entity<Tag>(entity =>
        {
            entity.HasIndex(x => new { x.OwnerId, x.Name }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(64);
        });

        builder.Entity<Document>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(256);
            entity.Property(x => x.StoredPath).HasMaxLength(512);
            entity.Property(x => x.MimeType).HasMaxLength(128);
            entity.Property(x => x.Visibility).HasConversion<string>().HasMaxLength(16);
            entity.HasOne(x => x.Folder)
                .WithMany()
                .HasForeignKey(x => x.FolderId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Tags)
                .WithMany()
                .UsingEntity<DocumentTag>();
        });

        builder.Entity<DocumentTag>(entity =>
        {
            entity.HasKey(x => new { x.DocumentId, x.TagId });
        });
    }
}
