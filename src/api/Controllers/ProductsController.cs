using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureApiDemo.Data;
using SecureApiDemo.Models;
using SecureApiDemo.Services;

namespace SecureApiDemo.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize] // Kräver giltig JWT för ALLA endpoints i denna controller
public class UsersController(
    IUserService userService,
    ILogger<UsersController> logger) : ControllerBase
{
    /// <summary>
    /// Hämta alla användare – returnerar DTO (utan lösenordshash!).
    /// Kräver Admin-roll.
    /// </summary>
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<IEnumerable<UserDto>>> GetUsers()
    {
        var callerName = User.Identity?.Name;
        logger.LogInformation("Admin {Admin} hämtar alla användare", callerName);

        var users = await userService.GetAllUsersAsync();
        return Ok(users);
    }
}

[ApiController]
[Route("api/[controller]")]
public class ProductsController(
    AppDbContext db,
    IUserService userService,
    ILogger<ProductsController> logger) : ControllerBase
{
    /// <summary>
    /// Sök produkter – parametriserad EF Core-query (SQL Injection-säker).
    ///
    /// DEMO – OSÄKER VERSION (kommentera in för att visa skillnaden):
    /// var sql = $"SELECT * FROM Products WHERE Name LIKE '%{request.Name}%'";
    /// var products = db.Products.FromSqlRaw(sql);
    ///
    /// SÄKER VERSION med EF Core LINQ:
    /// </summary>
    [HttpGet("search")]
    public async Task<ActionResult<IEnumerable<Product>>> Search([FromQuery] ProductSearchRequest request)
    {
        logger.LogInformation("Produktsökning: Name={Name} Category={Cat} MaxPrice={Price}",
            request.Name, request.Category, request.MaxPrice);

        // ✅ EF Core översätter detta till SQL med @p0, @p1, @p2 - aldrig string concat!
        var query = db.Products.AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Name))
            query = query.Where(p => p.Name.Contains(request.Name));

        if (!string.IsNullOrWhiteSpace(request.Category))
            query = query.Where(p => p.Category == request.Category);

        if (request.MaxPrice.HasValue)
            query = query.Where(p => p.Price <= request.MaxPrice.Value);

        var results = await query.ToListAsync();

        logger.LogInformation("Produktsökning returnerade {Count} resultat", results.Count);
        return Ok(results);
    }

    /// <summary>
    /// Uppdatera produkt med audit trail – loggar gamla och nya värden.
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] Product updated)
    {
        var userId = User.FindFirst("sub")?.Value;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var product = await db.Products.FindAsync(id);
        if (product is null)
            return NotFound();

        var oldSnapshot = new { product.Name, product.Price, product.Category };

        product.Name = updated.Name;
        product.Price = updated.Price;
        product.Category = updated.Category;

        await db.SaveChangesAsync();

        // ✅ Audit trail – vem ändrade vad, när, varifrån
        await userService.WriteAuditLogAsync(
            "UPDATE", userId, "Product", id.ToString(),
            oldSnapshot, new { product.Name, product.Price, product.Category }, ip);

        logger.LogInformation("Produkt {Id} uppdaterades av User:{UserId}", id, userId);
        return NoContent();
    }
}
