using System.Diagnostics;
using System.Web;

namespace SecureApiDemo.Middleware;

/// <summary>
/// Globalt undantagshanterings-middleware som fångar alla ohanterade exceptions, 
/// loggar dem och returnerar en generisk 500-svar.
/// </summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            logger.LogError("ERROR: An exception of type {1} was thrown with the following message: {2}.", ex.GetType(), ex.Message);
            throw;
        }
    }
}
