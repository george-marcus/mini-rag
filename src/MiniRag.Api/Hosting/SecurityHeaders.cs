namespace MiniRag.Api.Hosting;

public static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this WebApplication app)
    {
        var applyContentSecurityPolicy = !app.Environment.IsDevelopment();

        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "geolocation=(), camera=(), microphone=()";

            if (applyContentSecurityPolicy)
                headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";

            await next();
        });
    }
}
