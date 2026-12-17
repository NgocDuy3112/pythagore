using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Pythagore.Module.Identity;

public record LoginRequest(string UserName, string Password);
public record AuthResponse(string AccessToken, int ExpiresIn);
public record MeResponse(string Id, string UserName, string? DisplayName, string[] Roles);

public static class AuthEndpoints
{
    public const string RefreshCookieName = "pr_refresh";
    private const string CookiePath = "/api/auth";

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/login", Login).AllowAnonymous();
        auth.MapPost("/refresh", Refresh).AllowAnonymous();
        auth.MapPost("/logout", Logout).AllowAnonymous();
        auth.MapGet("/me", Me).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Login(
        LoginRequest body,
        UserManager<ApplicationUser> users,
        ITokenService tokens,
        IdentityModuleDbContext db,
        IOptions<JwtOptions> jwt,
        HttpContext http)
    {
        if (string.IsNullOrWhiteSpace(body.UserName) || string.IsNullOrWhiteSpace(body.Password))
            return Results.Unauthorized();

        var user = await users.FindByNameAsync(body.UserName);
        if (user is null)
            return Results.Unauthorized();

        if (await users.IsLockedOutAsync(user))
            return Results.Problem(title: "Tài khoản đã bị khoá", statusCode: StatusCodes.Status423Locked);

        if (!await users.CheckPasswordAsync(user, body.Password))
            return Results.Unauthorized(); // 401 chung — không lộ tài khoản tồn tại

        return await IssueSessionAsync(user, users, tokens, db, jwt.Value, http);
    }

    private static async Task<IResult> Refresh(
        UserManager<ApplicationUser> users,
        ITokenService tokens,
        IdentityModuleDbContext db,
        IOptions<JwtOptions> jwt,
        HttpContext http)
    {
        var value = http.Request.Cookies[RefreshCookieName];
        if (string.IsNullOrEmpty(value))
            return Results.Unauthorized();

        var hash = tokens.HashRefreshToken(value);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null || !stored.IsActive)
            return Results.Unauthorized();

        var user = await users.FindByIdAsync(stored.UserId);
        if (user is null)
            return Results.Unauthorized();

        stored.RevokedAt = DateTime.UtcNow; // xoay token: 1 refresh token chỉ dùng 1 lần
        return await IssueSessionAsync(user, users, tokens, db, jwt.Value, http);
    }

    private static async Task<IResult> Logout(ITokenService tokens, IdentityModuleDbContext db, HttpContext http)
    {
        var value = http.Request.Cookies[RefreshCookieName];
        if (!string.IsNullOrEmpty(value))
        {
            var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == tokens.HashRefreshToken(value));
            if (stored is not null && stored.RevokedAt is null)
            {
                stored.RevokedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
        }

        http.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { Path = CookiePath });
        return Results.Ok();
    }

    private static IResult Me(HttpContext http)
    {
        var roles = http.User.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct().ToArray();
        return Results.Ok(new MeResponse(
            http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
            http.User.FindFirstValue(ClaimTypes.Name) ?? "",
            http.User.FindFirstValue("display_name"),
            roles));
    }

    private static async Task<IResult> IssueSessionAsync(
        ApplicationUser user,
        UserManager<ApplicationUser> users,
        ITokenService tokens,
        IdentityModuleDbContext db,
        JwtOptions jwt,
        HttpContext http)
    {
        var roles = await users.GetRolesAsync(user);
        var access = tokens.CreateAccessToken(user, roles);

        var refreshValue = tokens.CreateRefreshTokenValue();
        var now = DateTime.UtcNow;
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id!,
            TokenHash = tokens.HashRefreshToken(refreshValue),
            CreatedAt = now,
            ExpiresAt = now.AddDays(jwt.RefreshTokenDays)
        });
        await db.SaveChangesAsync();

        http.Response.Cookies.Append(RefreshCookieName, refreshValue, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = http.Request.Scheme == "https",
            Path = CookiePath,
            MaxAge = TimeSpan.FromDays(jwt.RefreshTokenDays)
        });

        return Results.Ok(new AuthResponse(access, tokens.AccessTokenSeconds));
    }
}
