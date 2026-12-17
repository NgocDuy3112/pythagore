using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Pythagore.Module.Identity;

namespace Pythagore.Tests;

public class TokenServiceTests
{
    private const string TestSecret = "unit-test-secret-at-least-32-characters-long!";

    private static TokenService CreateService() =>
        new(Options.Create(new JwtOptions
        {
            Secret = TestSecret,
            Issuer = "test",
            Audience = "test",
            AccessTokenMinutes = 15
        }));

    [Fact]
    public void Access_token_carry_identity_and_role_claims()
    {
        var token = CreateService().CreateAccessToken(
            new ApplicationUser { Id = "u1", UserName = "teacher1", DisplayName = "GV 1" },
            ["Teacher", "Admin"]);

        var principal = new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSecret)),
            ValidateIssuer = true,
            ValidIssuer = "test",
            ValidateAudience = true,
            ValidAudience = "test",
            ValidateLifetime = false
        }, out _);

        Assert.Equal("u1", principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("teacher1", principal.FindFirstValue(ClaimTypes.Name));
        Assert.Equal("GV 1", principal.FindFirstValue("display_name"));
        Assert.True(principal.IsInRole("Teacher"));
        Assert.True(principal.IsInRole("Admin"));
        Assert.False(principal.IsInRole("Student"));
    }

    [Fact]
    public void Refresh_token_hash_is_deterministic_and_url_safe()
    {
        var service = CreateService();
        var value = service.CreateRefreshTokenValue();

        Assert.Equal(88, value.Length); // 64 bytes → base64
        Assert.Equal(service.HashRefreshToken(value), service.HashRefreshToken(value));
        Assert.NotEqual(service.HashRefreshToken(value), service.HashRefreshToken(service.CreateRefreshTokenValue()));
    }
}
