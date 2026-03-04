using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = "http://localhost:58007";
var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
var json = new JsonSerializerOptions { WriteIndented = true };
var line = new string('═', 60);

// ─── Helpers ────────────────────────────────────────────────

void Header(string title)
{
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine(line);
    Console.WriteLine($"  {title}");
    Console.WriteLine(line);
    Console.ResetColor();
}

void Step(string label)
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine($"\n▶ {label}");
    Console.ResetColor();
}

async Task Print(HttpResponseMessage resp, string label)
{
    var color = (int)resp.StatusCode >= 400 ? ConsoleColor.Red : ConsoleColor.Green;

    Console.ForegroundColor = color;
    Console.Write($"  [{(int)resp.StatusCode} {resp.ReasonPhrase}]");
    Console.ResetColor();
    Console.WriteLine($"  {label}");

    var body = await resp.Content.ReadAsStringAsync();
    if (string.IsNullOrWhiteSpace(body)) { Console.WriteLine("  (tom body)"); return; }

    try
    {
        using var doc = JsonDocument.Parse(body);
        body = JsonSerializer.Serialize(doc, json);
    }
    catch { }

    foreach (var l in body.Split('\n'))
        Console.WriteLine($"  {l}");
}

void Pause(string msg = "Tryck Enter för nästa steg...")
{
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.Write($"\n  {msg}");
    Console.ResetColor();
    Console.ReadLine();
}

async Task<string?> Login(string username, string password)
{
    var resp = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
    if (!resp.IsSuccessStatusCode) return null;
    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
    return doc.RootElement.GetProperty("token").GetString();
}

// ─── Demo 1: SQL Injection ───────────────────────────────────

Header("DEMO 1 – SQL Injection-skydd (EF Core LINQ)");
Console.WriteLine("  Titta i SecureApiDemo-konsolen – du ska se [ERR] ⚠️  MÖJLIG SQL INJECTION");
Pause();

Step("Injektionsförsök: name=' OR '1'='1  →  förväntat: 0 resultat");
await Print(await client.GetAsync("/api/products/search?name=' OR '1'='1"),
    "SQLi-försök (EF Core blockerar + Middleware loggar)");

Step("Normal sökning: name=Laptop  →  förväntat: 1 resultat");
await Print(await client.GetAsync("/api/products/search?name=Laptop"), "Säker sökning");

Step("Kombinerad sökning: name=top&category=Elektronik&maxPrice=16000");
await Print(await client.GetAsync("/api/products/search?name=top&category=Elektronik&maxPrice=16000"),
    "Alla parametrar → parametriserad SQL");

Pause();

// ─── Demo 2: Brute Force + Account Lockout ───────────────────

Header("DEMO 2 – Brute Force + Account Lockout");
Console.WriteLine("  Titta i SecureApiDemo-konsolen – Warning×4 sedan Error (konto låst)");
Pause();

for (int i = 1; i <= 5; i++)
{
    Step($"Fel lösenord #{i}/5{(i == 5 ? "  →  konto låses nu!" : "")}");
    await Print(await client.PostAsJsonAsync("/api/auth/login", new { username = "bob", password = "fel" }),
        i < 5 ? "Ska ge 401" : "Ska ge 401 + konto låst 15 min");
    if (i < 5) await Task.Delay(300);
}

Step("Rätt lösenord direkt efteråt  →  fortfarande låst");
await Print(await client.PostAsJsonAsync("/api/auth/login",
    new { username = "bob", password = "Password456!" }), "Ska ge 401 (kontot är låst)");

Console.ForegroundColor = ConsoleColor.DarkGray;
Console.WriteLine("\n  (Lås tas bort efter 15 min, eller starta om appen för ny seed-data)");
Console.ResetColor();
Pause();

// ─── Demo 3: JWT + Rollbaserad åtkomst ───────────────────────

Header("DEMO 3 – JWT Bearer Tokens + Rollbaserad åtkomst");
Console.WriteLine("  alice = Admin  →  200 OK");
Console.WriteLine("  bob   = User   →  403 Forbidden  (loggas som [WRN] i SecureApiDemo)");
Pause();

Step("Loggar in som alice (Admin)...");
var aliceToken = await Login("alice", "Password123!");
if (aliceToken is null) { Console.WriteLine("  Kunde inte logga in som alice!"); goto skipJwt; }
Console.WriteLine("  Token mottaget ✓");

Step("GET /api/users med Admin-token  →  200 OK");
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aliceToken);
await Print(await client.GetAsync("/api/users"), "Alice (Admin) hämtar användarlistan");

Step("Loggar in som bob (User)...");
var bobToken = await Login("bob", "Password456!");
if (bobToken is null)
{
    Console.ForegroundColor = ConsoleColor.DarkYellow;
    Console.WriteLine("  Bob är fortfarande låst – hoppar över (visa [WRN] 403 från demo 2 istället).");
    Console.ResetColor();
    goto skipJwt;
}

Step("GET /api/users med User-token  →  403 Forbidden");
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bobToken);
await Print(await client.GetAsync("/api/users"), "Bob (User) nekas – [WRN] Nekad åtkomst [403] i logg");

skipJwt:
client.DefaultRequestHeaders.Authorization = null;
Pause();

// ─── Demo 4: Audit Trail ─────────────────────────────────────

Header("DEMO 4 – Audit Trail (DB-logg med old/new values)");
Console.WriteLine("  Efter PUT: öppna secure-demo.db och visa tabellen AuditLogs");
Console.WriteLine("  Se: Action=UPDATE, OldValue, NewValue, UserId, IpAddress, Timestamp");
Pause();

Step("Loggar in som alice...");
var auditToken = await Login("alice", "Password123!");
if (auditToken is null) { Console.WriteLine("  Kunde inte logga in!"); goto skipAudit; }
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auditToken);

Step("GET innan uppdatering  →  visa nuvarande värden");
await Print(await client.GetAsync("/api/products/search?name=Laptop"), "Innan uppdatering");

Step("PUT /api/products/1  →  204 No Content + AuditLog-rad skapas");
await Print(await client.PutAsJsonAsync("/api/products/1", new
{
    id = 1,
    name = "Gaming Laptop Pro",
    price = 17999,
    category = "Elektronik"
}), "Uppdatering (alice)");

Step("GET efter uppdatering  →  visa nya värden");
await Print(await client.GetAsync("/api/products/search?name=Gaming"), "Efter uppdatering");

Console.ForegroundColor = ConsoleColor.DarkGray;
Console.WriteLine("\n  Öppna secure-demo.db med t.ex. DB Browser for SQLite:");
Console.WriteLine("  SELECT * FROM AuditLogs ORDER BY Timestamp DESC LIMIT 5;");
Console.ResetColor();

skipAudit:
client.DefaultRequestHeaders.Authorization = null;
Pause();

// ─── Demo 5: Seq ─────────────────────────────────────────────

Header("DEMO 5 – Seq: Visuell logganalys");
Console.WriteLine();
Console.WriteLine("  Starta Seq lokalt:");
Console.ForegroundColor = ConsoleColor.White;
Console.WriteLine("  docker run -e ACCEPT_EULA=Y -p 5341:80 datalust/seq");
Console.ResetColor();
Console.WriteLine();
Console.WriteLine("  Avkommentera i Program.cs (SecureApiDemo):");
Console.ForegroundColor = ConsoleColor.White;
Console.WriteLine("  .WriteTo.Seq(\"http://localhost:5341\")");
Console.ResetColor();
Console.WriteLine();
Console.WriteLine("  Öppna: http://localhost:5341");
Console.WriteLine();
Console.WriteLine("  Användbara filter:");
Console.ForegroundColor = ConsoleColor.White;
Console.WriteLine("  @Level = 'Error'                    -- visa bara attacker/fel");
Console.WriteLine("  @Level = 'Warning'                  -- 401/403 + brute force");
Console.WriteLine("  SourceContext like 'SecureApiDemo%' -- bara vår kod");
Console.ResetColor();

Pause("Tryck Enter för att avsluta...");
Console.WriteLine("\n  Demo klar!");
