using System.Diagnostics;
using System.Web;

namespace SecureApiDemo.Middleware;

/// <summary>
/// Loggar ENBART säkerhetshändelser – inte varje vanlig request.
/// Lägg till FÖRE UseAuthentication() i pipeline.
/// </summary>
public class SecurityAuditMiddleware(RequestDelegate next, ILogger<SecurityAuditMiddleware> logger)
{
    private static readonly HashSet<string> SensitiveEndpoints =
        ["/api/auth/login", "/api/users", "/api/products"];

    public async Task InvokeAsync(HttpContext context)
    {
        var sw = Stopwatch.StartNew();
        var path = context.Request.Path.Value?.ToLowerInvariant() ?? string.Empty;
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // ✅ FIX: Avkoda URL-encodad query string innan vi söker efter SQLi/XSS
        // Utan detta missas t.ex. "' OR '1'='1" som kommer in som "%27+OR+%271%27%3D%271"
        var rawQuery = context.Request.QueryString.Value ?? string.Empty;
        var decodedQuery = HttpUtility.UrlDecode(rawQuery);

        DetectSuspiciousActivity(path, decodedQuery, ip,
            context.Request.Headers["User-Agent"].ToString());

        await next(context);

        sw.Stop();

        // Logga 401/403 som säkerhetshändelser
        if (context.Response.StatusCode is 401 or 403)
        {
            // Login-fel loggas redan specifikt av UserService – skippa dem här
            if (!path.StartsWith("/api/auth"))
            {
                logger.LogWarning(
                    "Nekad åtkomst [{StatusCode}] till {Path} från {IP} ({Elapsed}ms)",
                    context.Response.StatusCode, path, ip, sw.ElapsedMilliseconds);
            }
        }
        // Slow requests kan indikera attack (t.ex. time-based SQL injection)
        else if (sw.ElapsedMilliseconds > 2000 && SensitiveEndpoints.Any(path.StartsWith))
        {
            logger.LogWarning(
                "LÅNGSAM REQUEST till känslig endpoint: {Path} tog {Elapsed}ms från {IP}",
                path, sw.ElapsedMilliseconds, ip);
        }
    }

    private void DetectSuspiciousActivity(string path, string decodedQuery, string ip, string userAgent)
    {
        var sqlKeywords = new[] { "'--", "' or '1'='1", "union select", "drop table", "xp_cmdshell" };
        if (sqlKeywords.Any(k => decodedQuery.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            logger.LogError(
                "⚠️  MÖJLIG SQL INJECTION DETEKTERAD: {Path}{Query} från {IP}",
                path, decodedQuery, ip);
        }

        if (decodedQuery.Contains("<script", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("⚠️  MÖJLIG XSS DETEKTERAD: {Path} från {IP}", path, ip);
        }

        var suspiciousAgents = new[] { "sqlmap", "nikto", "nmap", "masscan" };
        if (suspiciousAgents.Any(a => userAgent.Contains(a, StringComparison.OrdinalIgnoreCase)))
        {
            logger.LogError("⚠️  MISSTÄNKT SCANNER: UserAgent={UA} från {IP}", userAgent, ip);
        }
    }
}
