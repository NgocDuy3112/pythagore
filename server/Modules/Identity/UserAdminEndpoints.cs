using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pythagore.BuildingBlocks;

namespace Pythagore.Module.Identity;

public record UserListItem(
    string Id, string UserName, string? DisplayName, string? Email,
    string[] Roles, bool LockedOut, DateTimeOffset? LockoutEnd);

public record UserListResponse(int Total, int Page, int Size, UserListItem[] Items);

public record CreateUserRequest(string UserName, string Password, string? Email, string? DisplayName, string[] Roles);

public record UpdateUserRequest(string? Email, string? DisplayName, string[] Roles);

public record ResetPasswordRequest(string Password);

public record SetLockRequest(bool Locked);

/// <summary>Quản lý tài khoản — chỉ Admin (policy AdminOnly).</summary>
public static class UserAdminEndpoints
{
    public static IEndpointRouteBuilder MapUserAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users").RequireAuthorization(Policies.AdminOnly);
        users.MapGet("", List);
        users.MapPost("", Create);
        users.MapPut("/{id}", Update);
        users.MapPost("/{id}/password", ResetPassword);
        users.MapPost("/{id}/lock", SetLock);
        return app;
    }

    private static IResult Bad(string message) =>
        Results.BadRequest(new { error = message });

    private static async Task<IResult> List(
        string? q, UserManager<ApplicationUser> users, int page = 1, int size = 20)
    {
        page = Math.Max(1, page);
        size = Math.Clamp(size, 1, 100);

        var query = users.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(u =>
                (u.UserName != null && u.UserName.ToLower().Contains(term)) ||
                (u.DisplayName != null && u.DisplayName.ToLower().Contains(term)) ||
                (u.Email != null && u.Email.ToLower().Contains(term)));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderBy(u => u.UserName)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync();

        var result = new List<UserListItem>(items.Count);
        foreach (var user in items)
        {
            var roles = await users.GetRolesAsync(user);
            result.Add(new UserListItem(
                user.Id!,
                user.UserName!,
                user.DisplayName,
                user.Email,
                [.. roles],
                user.LockoutEnd > DateTimeOffset.UtcNow,
                user.LockoutEnd));
        }

        return Results.Ok(new UserListResponse(total, page, size, [.. result]));
    }

    private static async Task<IResult> Create(CreateUserRequest body, UserManager<ApplicationUser> users)
    {
        var userName = body.UserName?.Trim() ?? "";
        if (userName.Length < 3)
            return Bad("Tên đăng nhập tối thiểu 3 ký tự");

        var roles = (body.Roles ?? []).Distinct().ToArray();
        if (roles.Length == 0)
            return Bad("Phải chọn ít nhất 1 role");
        if (roles.Any(r => !Roles.All.Contains(r)))
            return Bad("Role không hợp lệ");

        var displayName = string.IsNullOrWhiteSpace(body.DisplayName) ? userName : body.DisplayName.Trim();
        var user = new ApplicationUser
        {
            UserName = userName,
            Email = body.Email?.Trim(),
            DisplayName = displayName
        };

        var created = await users.CreateAsync(user, body.Password);
        if (!created.Succeeded)
            return Bad(string.Join("; ", created.Errors.Select(e => e.Description)));

        foreach (var role in roles)
            await users.AddToRoleAsync(user, role);

        return Results.Created($"/api/users/{user.Id}", new { user.Id, user.UserName });
    }

    private static async Task<IResult> Update(
        string id, UpdateUserRequest body, UserManager<ApplicationUser> users, HttpContext http)
    {
        var actorId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var roleError = AdminRules.ValidateRoleChange(isSelf: actorId == id);
        if (roleError is not null)
            return Bad(roleError);

        var user = await users.FindByIdAsync(id);
        if (user is null)
            return Results.NotFound();

        var newRoles = (body.Roles ?? []).Distinct().ToArray();
        if (newRoles.Length == 0)
            return Bad("Phải chọn ít nhất 1 role");
        if (newRoles.Any(r => !Roles.All.Contains(r)))
            return Bad("Role không hợp lệ");

        user.Email = body.Email?.Trim();
        user.DisplayName = string.IsNullOrWhiteSpace(body.DisplayName) ? null : body.DisplayName.Trim();

        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
            return Bad(string.Join("; ", updated.Errors.Select(e => e.Description)));

        var currentRoles = await users.GetRolesAsync(user);
        foreach (var role in currentRoles.Except(newRoles))
            await users.RemoveFromRoleAsync(user, role);
        foreach (var role in newRoles.Except(currentRoles))
            await users.AddToRoleAsync(user, role);

        return Results.NoContent();
    }

    private static async Task<IResult> ResetPassword(
        string id, ResetPasswordRequest body, UserManager<ApplicationUser> users, HttpContext http)
    {
        var actorId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var ruleError = AdminRules.ValidatePasswordReset(isSelf: actorId == id);
        if (ruleError is not null)
            return Bad(ruleError);

        var user = await users.FindByIdAsync(id);
        if (user is null)
            return Results.NotFound();

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, body.Password);
        if (!result.Succeeded)
            return Bad(string.Join("; ", result.Errors.Select(e => e.Description)));

        return Results.NoContent();
    }

    private static async Task<IResult> SetLock(
        string id, SetLockRequest body, UserManager<ApplicationUser> users, HttpContext http)
    {
        var actorId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await users.FindByIdAsync(id);
        if (user is null)
            return Results.NotFound();

        if (body.Locked)
        {
            var targetRoles = await users.GetRolesAsync(user);
            var admins = await users.GetUsersInRoleAsync(Roles.Admin);
            var activeAdminCount = admins.Count(a => a.LockoutEnd is null || a.LockoutEnd <= DateTimeOffset.UtcNow);

            var ruleError = AdminRules.ValidateLock(
                isSelf: actorId == id,
                targetIsAdmin: targetRoles.Contains(Roles.Admin),
                activeAdminCount: activeAdminCount);
            if (ruleError is not null)
                return Bad(ruleError);

            await users.SetLockoutEnabledAsync(user, true);
            await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(100));
        }
        else
        {
            await users.SetLockoutEndDateAsync(user, null); // mở khoá
        }

        return Results.NoContent();
    }
}
