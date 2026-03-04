using SecureApiDemo.Models;

namespace SecureApiDemo.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        if (db.Users.Any()) return;

        // BCrypt hash – aldrig klartextlösenord i databasen!
        db.Users.AddRange(
            new User
            {
                Id = Guid.NewGuid(),
                Username = "alice",
                Email = "alice@example.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                Role = "Admin",
                CreatedAt = DateTime.UtcNow
            },
            new User
            {
                Id = Guid.NewGuid(),
                Username = "bob",
                Email = "bob@example.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password456!"),
                Role = "User",
                CreatedAt = DateTime.UtcNow
            }
        );

        db.Products.AddRange(
            new Product { Id = 1, Name = "Laptop", Price = 12999m, Category = "Elektronik" },
            new Product { Id = 2, Name = "Mus", Price = 349m, Category = "Elektronik" },
            new Product { Id = 3, Name = "Skrivbord", Price = 2499m, Category = "Möbler" }
        );

        await db.SaveChangesAsync();
    }
}
