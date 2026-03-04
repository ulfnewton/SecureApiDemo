using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

using SecureApiDemo.Data;
using SecureApiDemo.Middleware;
using SecureApiDemo.Services;

using Serilog;
using Serilog.Events;

using System.IdentityModel.Tokens.Jwt;
using System.Text;

// ============================================================
// SERILOG: Konfigurera strukturerad loggning tidigt i startup
// ============================================================
Log.Logger = new LoggerConfiguration()
    // FIX: Tysta ASP.NET Core-ramverkets egna requests-loggar
    // Utan dessa override:s loggas varje request 2-3 extra gånger av ramverket
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .MinimumLevel.Override("Microsoft.AspNetCore.Hosting", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore.Routing", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore.Mvc", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .Enrich.WithEnvironmentName()
    .Enrich.WithEnvironmentUserName()
    .WriteTo.Console(
        // FIX: Enklare output-template – visa INTE Properties-blocket per default
        // Det gör att varje rad är läsbar utan JSON-brus
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .WriteTo.File("logs/secure-api-.log",
        rollingInterval: RollingInterval.Day,
        // Filen får gärna ha Properties för sökning i Seq/grep
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
     // Seq: Starta lokalt med: docker run -e ACCEPT_EULA=Y -p 5341:80 datalust/seq
     .WriteTo.Seq("http://localhost:5341")
    .CreateLogger();

try
{
    Log.Information("=== SecureApiDemo startar upp ===");

    var builder = WebApplication.CreateBuilder(args);

    // Byt ut ILogger med Serilog
    builder.Host.UseSerilog();

    // ============================================================
    // EF CORE: SQLite med parametriserade queries (SQL Injection-skydd)
    // ============================================================
    builder.Services.AddDbContext<AppDbContext>(options =>
    {
        options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")
            ?? "Data Source=secure-demo.db");

        // Aktivera känslig dataloggning ENDAST i Development!
        if (builder.Environment.IsDevelopment())
            options.EnableSensitiveDataLogging();
    });

    // ============================================================
    // JWT: Bearer-token autentisering
    // ============================================================
    var jwtKey = builder.Configuration["Jwt:Key"]
        ?? throw new InvalidOperationException("JWT-nyckel saknas i konfigurationen.");

    JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                ValidateIssuer = true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidateAudience = true,
                ValidAudience = builder.Configuration["Jwt:Audience"],
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };

            // Logga JWT-fel med Serilog
            options.Events = new JwtBearerEvents
            {
                OnAuthenticationFailed = ctx =>
                {
                    var logger = ctx.HttpContext.RequestServices
                        .GetRequiredService<ILogger<Program>>();
                    logger.LogWarning("JWT-autentisering misslyckades: {Error} från {IP}",
                        ctx.Exception.Message,
                        ctx.HttpContext.Connection.RemoteIpAddress);
                    return Task.CompletedTask;
                }
            };
        });

    builder.Services.AddAuthorization();
    builder.Services.AddScoped<IUserService, UserService>();
    builder.Services.AddScoped<ITokenService, TokenService>();
    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    var app = builder.Build();

    // ============================================================
    // DATABASE: Seed demo-data
    // ============================================================
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await DbSeeder.SeedAsync(db);
    }

    // ============================================================
    // MIDDLEWARE: Fånga alla exceptions som kastas och logga dem
    // med full stack trace. 
    // ============================================================
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    // ============================================================
    // MIDDLEWARE: Loggning av varje request + säkerhetshändelser
    // ============================================================
    app.UseMiddleware<SecurityAuditMiddleware>();
    app.UseSerilogRequestLogging(opts =>
    {
        opts.MessageTemplate =
            "HTTP {RequestMethod} {RequestPath} → {StatusCode} ({Elapsed:0.0}ms)";
        opts.EnrichDiagnosticContext = (diag, http) =>
        {
            diag.Set("UserAgent", http.Request.Headers.UserAgent.ToString());
            diag.Set("RemoteIP", http.Connection.RemoteIpAddress?.ToString());
            if (http.User.Identity?.IsAuthenticated == true)
                diag.Set("UserId", http.User.FindFirst("sub")?.Value);
        };
    });

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();

    Log.Information("API redo. Swagger: https://localhost:58006/swagger/index.html");
    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Applikationen kraschade vid uppstart");
}
finally
{
    await Log.CloseAndFlushAsync();
}
