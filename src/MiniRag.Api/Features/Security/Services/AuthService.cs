using Microsoft.AspNetCore.Identity;
using MiniRag.Core.Common;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Security.Contracts;
using MiniRag.Core.Features.Security.Requests;
using System.Security.Claims;

namespace MiniRag.Api.Features.Security.Services;

public sealed class AuthService
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IBruteForceProtectionService _bruteForce;
    private readonly AuthCookieWriter _cookies;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AuthService(
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IJwtTokenService jwtTokenService,
        IRefreshTokenService refreshTokenService,
        IBruteForceProtectionService bruteForce,
        AuthCookieWriter cookies,
        IHttpContextAccessor httpContextAccessor)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _jwtTokenService = jwtTokenService;
        _refreshTokenService = refreshTokenService;
        _bruteForce = bruteForce;
        _cookies = cookies;
        _httpContextAccessor = httpContextAccessor;
    }

    private HttpContext HttpContext =>
        _httpContextAccessor.HttpContext ?? throw new InvalidOperationException("No active HTTP context.");

    public async Task<Result> RegisterAsync(RegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return new Result(ResultStatus.BadRequest, new { signal = ResponseSignal.MissingCredentials });
        }

        var user = new IdentityUser { UserName = request.Username };
        var result = await _userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            return new Result(ResultStatus.BadRequest, new
            {
                signal = ResponseSignal.RegisterFailed,
                errors = result.Errors.Select(e => new { code = e.Code, description = e.Description }),
            });
        }

        await IssueCookiesAsync(user);
        return new Result(ResultStatus.Ok, new { signal = ResponseSignal.RegisterSuccess, user_id = user.Id });
    }

    public async Task<Result> LoginAsync(LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return new Result(ResultStatus.BadRequest, new { signal = ResponseSignal.MissingCredentials });
        }

        var identifier = $"{request.Username}:{GetClientIp()}";

        if (await _bruteForce.IsLockedOutAsync(identifier))
        {
            var remaining = await _bruteForce.GetRemainingLockoutTimeAsync(identifier);
            return new Result(ResultStatus.TooManyRequests, new
            {
                signal = ResponseSignal.AccountLockedOut,
                retry_after_minutes = (int)Math.Ceiling(remaining?.TotalMinutes ?? 15),
            });
        }

        var user = await _userManager.FindByNameAsync(request.Username);
        if (user == null)
        {
            await _bruteForce.RecordFailedAttemptAsync(identifier);
            return new Result(ResultStatus.Unauthorized, new { signal = ResponseSignal.InvalidCredentials });
        }

        var result = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            return new Result(ResultStatus.Locked, new { signal = ResponseSignal.AccountLockedOut });
        }

        if (!result.Succeeded)
        {
            await _bruteForce.RecordFailedAttemptAsync(identifier);
            var remainingAttempts = await _bruteForce.GetRemainingAttemptsAsync(identifier);
            return new Result(ResultStatus.Unauthorized, new
            {
                signal = ResponseSignal.InvalidCredentials,
                remaining_attempts = remainingAttempts,
            });
        }

        await _bruteForce.RecordSuccessfulAttemptAsync(identifier);
        await IssueCookiesAsync(user);
        return new Result(ResultStatus.Ok, new { signal = ResponseSignal.LoginSuccess });
    }

    public async Task<Result> RefreshAsync()
    {
        var token = HttpContext.Request.Cookies[AuthCookieWriter.RefreshTokenCookie];
        if (string.IsNullOrEmpty(token))
        {
            _cookies.ClearAuthCookies(HttpContext);
            return new Result(ResultStatus.Unauthorized, new { signal = ResponseSignal.SessionExpired });
        }

        var refreshToken = await _refreshTokenService.GetActiveAsync(token);
        if (refreshToken == null)
        {
            _cookies.ClearAuthCookies(HttpContext);
            return new Result(ResultStatus.Unauthorized, new { signal = ResponseSignal.SessionExpired });
        }

        var user = await _userManager.FindByIdAsync(refreshToken.UserId);
        if (user == null)
        {
            await _refreshTokenService.RevokeAllForUserAsync(refreshToken.UserId, GetClientIp(), "User no longer exists");
            _cookies.ClearAuthCookies(HttpContext);
            return new Result(ResultStatus.Unauthorized, new { signal = ResponseSignal.SessionExpired });
        }

        var rotated = await _refreshTokenService.RotateAsync(refreshToken, GetClientIp());
        if (rotated is null)
        {
            _cookies.ClearAuthCookies(HttpContext);
            return new Result(ResultStatus.Unauthorized, new { signal = ResponseSignal.SessionExpired });
        }

        var roles = await _userManager.GetRolesAsync(user);
        var accessToken = _jwtTokenService.GenerateAccessToken(user.Id, user.UserName!, user.Email, roles);
        _cookies.SetAuthCookies(HttpContext, accessToken, _jwtTokenService.AccessTokenExpiry, rotated.Token, rotated.ExpiresAt);

        return new Result(ResultStatus.Ok, new { signal = ResponseSignal.TokenRefreshed });
    }

    public async Task<Result> LogoutAsync()
    {
        var token = HttpContext.Request.Cookies[AuthCookieWriter.RefreshTokenCookie];
        if (!string.IsNullOrEmpty(token))
        {
            await _refreshTokenService.RevokeAsync(token, GetClientIp(), "Logged out");
        }

        _cookies.ClearAuthCookies(HttpContext);
        return new Result(ResultStatus.Ok, new { signal = ResponseSignal.LogoutSuccess });
    }

    public async Task<Result> RevokeAsync()
    {
        var token = HttpContext.Request.Cookies[AuthCookieWriter.RefreshTokenCookie];
        if (string.IsNullOrEmpty(token))
        {
            return new Result(ResultStatus.BadRequest, new { signal = ResponseSignal.MissingCredentials });
        }

        await _refreshTokenService.RevokeAsync(token, GetClientIp(), "Revoked by user");
        _cookies.ClearAuthCookies(HttpContext);
        return new Result(ResultStatus.Ok, new { signal = ResponseSignal.TokenRevoked });
    }

    public async Task<Result> MeAsync(ClaimsPrincipal principal)
    {
        var user = await _userManager.GetUserAsync(principal);
        if (user is null)
        {
            return new Result(ResultStatus.Unauthorized, null);
        }

        var roles = await _userManager.GetRolesAsync(user);
        return new Result(ResultStatus.Ok, new
        {
            user_id = user.Id,
            username = user.UserName,
            roles,
        });
    }

    private async Task IssueCookiesAsync(IdentityUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var accessToken = _jwtTokenService.GenerateAccessToken(user.Id, user.UserName!, user.Email, roles);
        var refreshToken = await _refreshTokenService.GenerateAsync(user.Id, GetClientIp());
        _cookies.SetAuthCookies(HttpContext, accessToken, _jwtTokenService.AccessTokenExpiry, refreshToken.Token, refreshToken.ExpiresAt);
    }

    private string? GetClientIp()
    {
        var context = _httpContextAccessor.HttpContext;
        if (context == null)
        {
            return null;
        }

        var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            return forwardedFor.Split(',').First().Trim();
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }
}
