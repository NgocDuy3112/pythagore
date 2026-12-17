using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Pythagore.Module.Identity;

public class IdentityModuleDbContext(DbContextOptions<IdentityModuleDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("identity");

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.Property(x => x.UserId).HasMaxLength(450);
            entity.Property(x => x.TokenHash).HasMaxLength(64);
        });

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.UserName).HasMaxLength(64);
            entity.Property(x => x.DisplayName).HasMaxLength(128);
        });
    }
}
