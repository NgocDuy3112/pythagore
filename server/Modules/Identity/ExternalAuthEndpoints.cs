using System.Security.Cryptography;
using Pythagore.BuildingBlocks;
using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Pythagore.Module.Identity;

public record ExternalProviders(bool Google, bool Microsoft);

public record ExchangeRequest(string Code);

public static class ExternalAuthEndpoints
{
    public const string ExternalCookieScheme = "ExternalCookie";

    private static readonly ConcurrentDictionary<string, (string UserId, DateTime ExpiresAt)> PendingCodes = new();

    public static IEndpointRouteBuilder MapExternalAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapGet("/external-providers", Providers).AllowAnonymous();
        group.MapGet("/external/{provider}", Start).AllowAnonymous();
        group.MapGet("/external-callback", Complete).AllowAnonymous();
        group.MapPost("/external/exchange", Exchange).AllowAnonymous();
        return app;
    }

    private static bool IsConfigured(string? clientId, string? clientSecret) =>
        !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);

    private static IResult Providers(IConfiguration config) =>
        Results.Ok(new ExternalProviders(
            Google: IsConfigured(config["Authentication:Google:ClientId"], config["Authentication:Google:ClientSecret"]),
            Microsoft: IsConfigured(config["Authentication:Microsoft:ClientId"], config["Authentication:Microsoft:ClientSecret"])));

    private static async Task<IResult> Start(string provider, HttpContext http, IConfiguration config)
    {
        string? scheme = provider.ToLowerInvariant() switch
        {
            "google" when IsConfigured(config["Authentication:Google:ClientId"], config["Authentication:Google:ClientSecret"])
                => "Google",
            "microsoft" when IsConfigured(config["Authentication:Microsoft:ClientId"], config["Authentication:Microsoft:ClientSecret"])
                => "Microsoft",
            _ => null
        };

        if (scheme is null)
            return Results.BadRequest(new { error = "Nhà cung cấp đăng nhập chưa được cấu hình" });

        var properties = new AuthenticationProperties
        {
            RedirectUri = "/api/auth/external-callback",
            Items = { ["provider"] = provider.ToLowerInvariant() }
        };
        await http.ChallengeAsync(scheme, properties);
        return Results.Empty;
    }

    private static string SpaBaseUrl(IConfiguration config) =>
        (config["Auth:SpaBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');

    private static IResult SpaRedirect(IConfiguration config, string query) =>
        Results.Redirect($"{SpaBaseUrl(config)}/auth-callback?{query}");

    private static async Task<IResult> Complete(
        HttpContext http, UserManager<ApplicationUser> users, IConfiguration config)
    {
        var result = await http.AuthenticateAsync(ExternalCookieScheme);
        if (!result.Succeeded || result.Principal is null)
            return SpaRedirect(config, "error=external-failed");

        var provider = result.Properties?.Items.TryGetValue("provider", out var providerValue) == true
            ? providerValue
            : null;
        if (provider is null)
            return SpaRedirect(config, "error=external-failed");

        var email = result.Principal.FindFirstValue(ClaimTypes.Email)
            ?? result.Principal.FindFirstValue("email");
        var verifiedClaim = result.Principal.FindFirstValue("email_verified");
        var emailVerified = provider == "microsoft" ||
            string.Equals(verifiedClaim, "true", StringComparison.OrdinalIgnoreCase);

        var claimsError = ExternalAccountRules.ValidateClaims(email, emailVerified);
        if (claimsError is not null)
            return SpaRedirect(config, $"error={Uri.EscapeDataString(claimsError)}");

        var providerKey = result.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? result.Principal.FindFirstValue("sub");
        var displayName = result.Principal.FindFirstValue("name") ?? email;
        if (providerKey is null)
            return SpaRedirect(config, "error=external-failed");

        var user = await users.FindByLoginAsync(provider, providerKey);
        if (user is null)
        {
            var local = await users.FindByNameAsync(email!);
            var decision = ExternalAccountRules.Decide(loginExists: false, userWithEmailExists: local is not null);

            if (decision == ExternalAccountRules.LinkToLocal)
            {
                var linked = await users.AddLoginAsync(
                    local!, new UserLoginInfo(provider, providerKey, displayName));
                if (!linked.Succeeded)
                    return SpaRedirect(config, "error=link-failed");
                user = local;
            }
            else
            {
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    DisplayName = displayName
                };
                var created = await users.CreateAsync(user);
                if (!created.Succeeded)
                    return SpaRedirect(config, "error=create-failed");
                await users.AddLoginAsync(user, new UserLoginInfo(provider, providerKey, displayName));
                await users.AddToRoleAsync(user, Roles.Student);
            }
        }

        await http.SignOutAsync(ExternalCookieScheme);

        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        PendingCodes[code] = (user.Id!, DateTime.UtcNow.AddMinutes(2));
        return SpaRedirect(config, $"code={code}");
    }

    private static async Task<IResult> Exchange(
        ExchangeRequest body,
        UserManager<ApplicationUser> users,
        ITokenService tokens,
        IdentityModuleDbContext db,
        IOptions<JwtOptions> jwt,
        HttpContext http)
    {
        if (string.IsNullOrWhiteSpace(body.Code) ||
            !PendingCodes.TryRemove(body.Code, out var entry) ||
            entry.ExpiresAt < DateTime.UtcNow)
        {
            return Results.BadRequest(new { error = "Mã đăng nhập không hợp lệ hoặc đã hết hạn" });
        }

        var user = await users.FindByIdAsync(entry.UserId);
        if (user is null)
            return Results.Unauthorized();

        return await AuthEndpoints.IssueSessionAsync(user, users, tokens, db, jwt.Value, http);
    }
}
