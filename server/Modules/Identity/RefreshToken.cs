namespace Pythagore.Module.Identity;

/// <summary>Refresh token — chỉ lưu SHA-256 hash, xoay (rotate) mỗi lần refresh.</summary>
public class RefreshToken
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public bool IsActive => RevokedAt is null && ExpiresAt > DateTime.UtcNow;
}
