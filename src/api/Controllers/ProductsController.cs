using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureApiDemo.Data;
using SecureApiDemo.Models;
using SecureApiDemo.Services;

namespace SecureApiDemo.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController(
    IUserService userService,
    ILogger<UsersController> logger) : ControllerBase
{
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
    [HttpGet("search")]
    public async Task<ActionResult<IEnumerable<Product>>> Search([FromQuery] ProductSearchRequest request)
    {
        logger.LogInformation("Produktsökning: Name={Name} Category={Cat} MaxPrice={Price}",
            request.Name, request.Category, request.MaxPrice);

        var query = db.Products.AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Name))
            query = query.Where(p => p.Name.Contains(request.Name));

        if (!string.IsNullOrWhiteSpace(request.Category))
            query = query.Where(p => p.Category == request.Category);

        // 🐛 BUGG 3: Filtret är omvänt – returnerar produkter som kostar MER än maxPrice.
        //    Effekt: sökning med maxPrice=500 returnerar Laptop (12999) men inte Mus (349).
        //    Ledtråd: testa i Swagger, sätt breakpoint på denna rad och inspektera query.
        if (request.MaxPrice.HasValue)
            query = query.Where(p => p.Price >= request.MaxPrice.Value);

        var results = await query.ToListAsync();

        logger.LogInformation("Produktsökning returnerade {Count} resultat", results.Count);
        return Ok(results);
    }

    [HttpPut("{id:int}")]
    [Authorize]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] Product updated)
    {
        // 🐛 BUGG 2: JwtSecurityTokenHandler.DefaultInboundClaimTypeMap är inte rensad,
        //    så "sub"-claimen mappas om till ClaimTypes.NameIdentifier av ASP.NET Core.
        //    User.FindFirst("sub") returnerar alltid null.
        //    Effekt: audit trail loggar User:null för alla uppdateringar.
        //    Ledtråd: sätt breakpoint här, öppna Watch och skriv User.Claims – 
        //    vilka claimtyper ser du faktiskt?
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

        await userService.WriteAuditLogAsync(
            "UPDATE", userId, "Product", id.ToString(),
            oldSnapshot, new { product.Name, product.Price, product.Category }, ip);

        logger.LogInformation("Produkt {Id} uppdaterades av User:{UserId}", id, userId);
        return NoContent();
    }
}
