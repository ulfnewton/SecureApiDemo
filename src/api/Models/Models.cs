namespace SecureApiDemo.Models;

public class User
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty; // Aldrig klartext!
    public string Role { get; set; } = "User";
    public int FailedLoginAttempts { get; set; } = 0;
    public DateTime? LockedUntil { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Category { get; set; } = string.Empty;
}

// Immutable audit trail – loggar alla säkerhetshändelser till databasen
public class AuditLog
{
    public long Id { get; set; }
    public string Action { get; set; } = string.Empty;   // CREATE, UPDATE, DELETE, LOGIN, LOGIN_FAILED
    public string? UserId { get; set; }
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? IpAddress { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

// DTOs – vi exponerar ALDRIG User-entiteten direkt (skulle läcka PasswordHash!)
public record LoginRequest(string Username, string Password);
public record LoginResponse(string Token, string Username, string Role, DateTime ExpiresAt);
public record UserDto(Guid Id, string Username, string Email, string Role, DateTime CreatedAt);
public record ProductSearchRequest(string? Name, string? Category, decimal? MaxPrice);
