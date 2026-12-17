using Microsoft.AspNetCore.Identity;

namespace Pythagore.Module.Identity;

public class ApplicationUser : IdentityUser
{
    /// <summary>Tên hiển thị (dùng cho rank, danh sách kết quả).</summary>
    public string? DisplayName { get; set; }
}
