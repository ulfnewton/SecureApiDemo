using Microsoft.EntityFrameworkCore;
using SecureApiDemo.Data;
using SecureApiDemo.Models;
using System.Text.Json;

namespace SecureApiDemo.Services;

public interface IUserService
{
    Task<(User? User, string FailReason)> ValidateCredentialsAsync(string username, string password, string ipAddress);
    Task<IEnumerable<UserDto>> GetAllUsersAsync();
    Task WriteAuditLogAsync(string action, string? userId, string? entityType, string? entityId,
        object? oldValue, object? newValue, string? ipAddress);
}

public class UserService(AppDbContext db, ILogger<UserService> logger) : IUserService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<(User? User, string FailReason)> ValidateCredentialsAsync(
        string username, string password, string ipAddress)
    {
        // ✅ EF Core genererar automatiskt parametriserad SQL – skyddar mot SQL Injection
        // SQL som körs: SELECT * FROM Users WHERE Username = @p0
        // ALDRIG: $"SELECT * FROM Users WHERE Username = '{username}'"
        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Username == username);

        if (user is null)
        {
            logger.LogWarning("Inloggningsförsök med okänt användarnamn: {Username} från {IP}",
                username, ipAddress);
            await WriteAuditLogAsync("LOGIN_FAILED", null, "User", null,
                null, new { username, reason = "UserNotFound" }, ipAddress);
            return (null, "Ogiltiga inloggningsuppgifter");
        }

        // Kontrollera kontolock
        if (user.LockedUntil.HasValue && user.LockedUntil > DateTime.UtcNow)
        {
            var remaining = (user.LockedUntil.Value - DateTime.UtcNow).Minutes;
            logger.LogWarning("Inloggningsförsök på låst konto: {Username} (låst {Minutes} min till) från {IP}",
                username, remaining, ipAddress);
            return (null, $"Kontot är låst. Försök igen om {remaining} minuter.");
        }

        // Verifiera BCrypt-hash
        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;

            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.LockedUntil = DateTime.UtcNow.Add(LockoutDuration);
                logger.LogError("Konto låst efter {Attempts} misslyckade försök: {Username} från {IP}",
                    user.FailedLoginAttempts, username, ipAddress);
            }
            else
            {
                logger.LogWarning("Felaktigt lösenord för {Username} ({Attempts}/{Max}) från {IP}",
                    username, user.FailedLoginAttempts, MaxFailedAttempts, ipAddress);
            }

            await db.SaveChangesAsync();
            await WriteAuditLogAsync("LOGIN_FAILED", user.Id.ToString(), "User", user.Id.ToString(),
                null, new { reason = "WrongPassword", attempts = user.FailedLoginAttempts }, ipAddress);

            return (null, "Ogiltiga inloggningsuppgifter");
        }

        // ✅ Lyckad inloggning – återställ räknare
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        await db.SaveChangesAsync();

        logger.LogInformation("Lyckad inloggning: {Username} (Roll: {Role}) från {IP}",
            username, user.Role, ipAddress);

        await WriteAuditLogAsync("LOGIN", user.Id.ToString(), "User", user.Id.ToString(),
            null, new { success = true }, ipAddress);

        return (user, string.Empty);
    }

    public async Task<IEnumerable<UserDto>> GetAllUsersAsync()
    {
        // ✅ Returnerar DTO – aldrig PasswordHash!
        return await db.Users
            .Select(u => new UserDto(u.Id, u.Username, u.Email, u.Role, u.CreatedAt))
            .ToListAsync();
    }

    public async Task WriteAuditLogAsync(string action, string? userId, string? entityType,
        string? entityId, object? oldValue, object? newValue, string? ipAddress)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            UserId = userId,
            EntityType = entityType,
            EntityId = entityId,
            OldValue = oldValue is null ? null : JsonSerializer.Serialize(oldValue),
            NewValue = newValue is null ? null : JsonSerializer.Serialize(newValue),
            IpAddress = ipAddress,
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
