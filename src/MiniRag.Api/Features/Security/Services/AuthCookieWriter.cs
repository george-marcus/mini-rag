using MiniRag.Core.Configuration;

namespace MiniRag.Api.Features.Security.Services;

public sealed class AuthCookieWriter
{
    public const string AccessTokenCookie = "AppAuth";
    public const string RefreshTokenCookie = "RefreshToken";
    private const string RefreshTokenPath = "/api/v1/auth";

    private readonly bool _secure;
    private readonly SameSiteMode _sameSite;

    public AuthCookieWriter(IWebHostEnvironment environment, AppSettings settings)
    {
        var crossSite = settings.Api.AllowCrossSiteCookies;
        _sameSite = crossSite ? SameSiteMode.None : SameSiteMode.Lax;
        _secure = crossSite || !environment.IsDevelopment();
    }

    public void SetAuthCookies(HttpContext context, string accessToken, DateTimeOffset accessExpiry, string refreshToken, DateTimeOffset refreshExpiry)
    {
        context.Response.Cookies.Append(AccessTokenCookie, accessToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = _secure,
            SameSite = _sameSite,
            Expires = accessExpiry,
            Path = "/",
        });

        context.Response.Cookies.Append(RefreshTokenCookie, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = _secure,
            SameSite = _sameSite,
            Expires = refreshExpiry,
            Path = RefreshTokenPath,
        });
    }

    public void ClearAuthCookies(HttpContext context)
    {
        context.Response.Cookies.Delete(AccessTokenCookie, new CookieOptions { Path = "/" });
        context.Response.Cookies.Delete(RefreshTokenCookie, new CookieOptions { Path = RefreshTokenPath });
    }
}
