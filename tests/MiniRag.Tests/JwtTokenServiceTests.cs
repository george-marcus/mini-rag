using MiniRag.Core.Configuration;
using MiniRag.Infrastructure.Features.Security.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Xunit;

namespace MiniRag.Tests;

public sealed class JwtTokenServiceTests
{
    private static AppSettings Settings()
    {
        var settings = new AppSettings();
        settings.Jwt.Issuer = "MiniRag";
        settings.Jwt.Audience = "MiniRag";
        settings.Jwt.Key = "unit-test-signing-key-0123456789-abcdefghijklmnop";
        settings.Jwt.AccessTokenMinutes = 10;
        return settings;
    }

    [Fact]
    public void GenerateAccessToken_EmbedsIdentityAndRoleClaims()
    {
        var service = new JwtTokenService(Settings());

        var token = service.GenerateAccessToken("user-123", "alice", "alice@example.com", ["Admin", "Editor"]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal("MiniRag", jwt.Issuer);
        Assert.Contains("MiniRag", jwt.Audiences);
        Assert.Equal("user-123", jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Equal("user-123", jwt.Claims.First(c => c.Type == ClaimTypes.NameIdentifier).Value);
        Assert.Equal("alice", jwt.Claims.First(c => c.Type == ClaimTypes.Name).Value);
        Assert.Equal("alice@example.com", jwt.Claims.First(c => c.Type == ClaimTypes.Email).Value);
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Admin");
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Editor");
        Assert.False(string.IsNullOrEmpty(jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value));
    }

    [Fact]
    public void GenerateAccessToken_SetsExpiryFromSettings()
    {
        var service = new JwtTokenService(Settings());

        var before = DateTime.UtcNow;
        var token = service.GenerateAccessToken("user-1", "bob", email: null, roles: []);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.InRange(jwt.ValidTo, before.AddMinutes(9), before.AddMinutes(11));
        Assert.DoesNotContain(jwt.Claims, c => c.Type == ClaimTypes.Email);
    }

    [Fact]
    public void GenerateAccessToken_ThrowsWhenKeyMissing()
    {
        var settings = Settings();
        settings.Jwt.Key = "";
        var service = new JwtTokenService(settings);

        Assert.Throws<InvalidOperationException>(() =>
            service.GenerateAccessToken("user-1", "bob", null, []));
    }
}
