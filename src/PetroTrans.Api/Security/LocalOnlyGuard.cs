namespace PetroTrans.Api.Security;

/// <summary>
/// The server listens on 127.0.0.1 only, but a web page open in the same browser can still try to
/// reach it (cross-site requests, or DNS rebinding that points a public name at 127.0.0.1).
/// This guard accepts only requests addressed to a loopback name and, for anything that changes data,
/// only when the page that sent it also came from a loopback name.
/// </summary>
public static class LocalOnlyGuard
{
    private static readonly string[] LoopbackNames = ["127.0.0.1", "localhost", "[::1]", "::1"];

    public static bool IsLoopbackHost(string? host)
        => !string.IsNullOrWhiteSpace(host) && LoopbackNames.Contains(host, StringComparer.OrdinalIgnoreCase);

    public static bool IsLoopbackOrigin(string? origin)
        => Uri.TryCreate(origin, UriKind.Absolute, out var uri) && IsLoopbackHost(uri.Host);

    public static IApplicationBuilder UseLocalOnlyGuard(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            if (!IsLoopbackHost(context.Request.Host.Host))
            {
                context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
                return;
            }

            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
            {
                var origin = context.Request.Headers.Origin.ToString();
                var fetchSite = context.Request.Headers["Sec-Fetch-Site"].ToString();
                // "null" is what a sandboxed or redirected cross-site page sends.
                var badOrigin = origin.Length > 0 && !IsLoopbackOrigin(origin);
                var crossSite = string.Equals(fetchSite, "cross-site", StringComparison.OrdinalIgnoreCase);
                if (badOrigin || crossSite)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    await context.Response.WriteAsync("{\"error\":\"الطلب ده مش جاي من برنامج بترو ترانس.\"}");
                    return;
                }
            }

            await next();
        });
    }

    /// <summary>Headers that stop the app being framed, sniffed, or loading anything from outside.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                headers["Cross-Origin-Resource-Policy"] = "same-origin";
                headers["Content-Security-Policy"] =
                    "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
                    "img-src 'self' data: blob:; font-src 'self' data:; connect-src 'self'; " +
                    "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    // Money figures and customer data must never be kept by a browser cache.
                    headers["Cache-Control"] = "no-store";
                }

                return Task.CompletedTask;
            });

            await next();
        });
    }
}
