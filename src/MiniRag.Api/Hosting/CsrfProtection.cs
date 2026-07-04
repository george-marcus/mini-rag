using Microsoft.AspNetCore.Antiforgery;
using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;

namespace MiniRag.Api.Hosting;

public static class CsrfProtection
{
    public const string RequestTokenCookie = "XSRF-TOKEN";

    private static readonly string[] ExcludedSuffixes =
    [
        "/auth/login",
        "/auth/register",
        "/auth/refresh-token",
    ];

    public static IApplicationBuilder UseCsrfProtection(this WebApplication app)
    {
        var crossSite = app.Services.GetRequiredService<AppSettings>().Api.AllowCrossSiteCookies;
        var secure = crossSite || !app.Environment.IsDevelopment();
        var sameSite = crossSite ? SameSiteMode.None : SameSiteMode.Lax;

        return app.Use(async (context, next) =>
        {
            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
            var method = context.Request.Method;
            var isSafe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method)
                || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);

            if (!isSafe)
            {
                var path = context.Request.Path.Value ?? string.Empty;
                var exempt = ExcludedSuffixes.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase));
                if (!exempt)
                {
                    try
                    {
                        await antiforgery.ValidateRequestAsync(context);
                    }
                    catch (AntiforgeryValidationException)
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsync($"{{\"signal\":\"{ResponseSignal.AccessDenied}\"}}");
                        return;
                    }
                }
            }

            var tokens = antiforgery.GetAndStoreTokens(context);
            if (tokens.RequestToken is not null)
            {
                context.Response.Cookies.Append(RequestTokenCookie, tokens.RequestToken, new CookieOptions
                {
                    HttpOnly = false,
                    Secure = secure,
                    SameSite = SameSiteMode.Lax,
                    Path = "/",
                });
            }

            await next();
        });
    }
}
