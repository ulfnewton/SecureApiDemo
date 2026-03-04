using Microsoft.EntityFrameworkCore;
using SecureApiDemo.Models;

namespace SecureApiDemo.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Index för snabbare sökning + säkerhet
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Email)
            .IsUnique();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username)
            .IsUnique();

        // AuditLog bör aldrig uppdateras – bara skapas
        modelBuilder.Entity<AuditLog>()
            .ToTable(t => t.HasCheckConstraint("CK_AuditLog_Action",
                "Action IN ('CREATE','UPDATE','DELETE','LOGIN','LOGIN_FAILED','UNAUTHORIZED')"));
    }
}
