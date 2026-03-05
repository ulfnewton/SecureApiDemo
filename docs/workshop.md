# Labb – Debugging i .NET 8
## SecureApiDemo: Hitta och fixa tre buggar

**Verktyg:** Visual Studio 2022, [SecureApiDemo - GitHub](https://github.com/ulfnewton/SecureApiDemo/tree/master)
**Mål:** Använda breakpoints, watches, call stack och conditional breakpoints för att hitta och åtgärda tre verkliga buggar i ett ASP.NET Core Web API.

---

## Förberedelse

1. Klona eller forka [SecureApiDemo - GitHub](https://github.com/ulfnewton/SecureApiDemo/tree/master):
2. Starta API:et:
   ```
   dotnet run --project src/api/
   ```
3. Starta konsol-appen i ett separat terminalfönster:
   ```
   dotnet run --project src/console/
   ```
4. Håll båda fönstren synliga bredvid Visual Studio – loggarna är dina ledtrådar

---

## Debugging-referens

| Tangent | Vad den gör |
|---------|-------------|
| F9 | Sätt/ta bort breakpoint |
| F5 | Kör tills nästa breakpoint |
| F10 | Stega över (kör inte in i metod) |
| F11 | Stega in i metod |
| Shift+F11 | Stega ut ur metod |
| Ctrl+F10 | Kör fram till markörens rad |
| Ctrl+Alt+E | Exception Settings |

**Watch-fönstret:** Debug → Windows → Watch → Watch 1  
**Immediate Window:** Debug → Windows → Immediate

---

## Bugg 1 – Kontot låses aldrig

### Symptom
Kör konsol-appen. Demo 2 (Brute Force) ska låsa bob efter 5 felaktiga lösenord – men det händer aldrig. Titta i API-loggarna: vad är räknarvärdet efter varje fel försök?

### Var du ska leta
`src/api/Services/UserService.cs` → metod `ValidateCredentialsAsync`

### Steg
1. Sätt breakpoint på raden där `FailedLoginAttempts` ändras
2. Öppna **Watch** och lägg till `user.FailedLoginAttempts`
3. Kör konsol-appens Demo 2 och skicka ett felaktigt lösenord
4. Titta på värdet i Watch – stegar det i rätt riktning?

### Diskutera
Varför räcker det inte att bara titta i loggarna här? Vad hade du missat utan debuggern?

### Fix
Ändra en operator. Ett tecken.

---

## Bugg 2 – Audit trail skriver User:null

### Symptom
Kör konsol-appens Demo 4 (Audit Trail). Loggen skriver:
```
Produkt 1 uppdaterades av User:null
```
Öppna `secure-demo.db` i DB Browser for SQLite och titta på kolumnen `UserId` i tabellen `AuditLogs`.

### Var du ska leta
`src/api/Controllers/ProductsController.cs` → metod `UpdateProduct`

### Steg
1. Sätt breakpoint på raden `var userId = User.FindFirst("sub")?.Value;`
2. Kör Demo 4 i konsol-appen så att breakpointen träffas
3. Öppna **Watch** och skriv: `User.Claims`
4. Expandera listan – vad heter claim-typen som innehåller användar-id:t?
5. Varför heter den inte `"sub"`?

### Ledtråd
ASP.NET Core byter automatiskt om JWT-claimnamn när tokens läses in. Sök i `Program.cs` efter `DefaultInboundClaimTypeMap`.

### Fix
Lägg till en rad i `Program.cs` **före** `AddAuthentication(...)`:
```csharp
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
```

### Diskutera
Vad är konsekvensen av den här buggen i en riktig applikation? Vad händer med spårbarheten i audit trail om UserId alltid är null?

---

## Bugg 3 – MaxPrice-filtret är omvänt

### Symptom
Öppna Swagger och testa:
```
GET /api/products/search?maxPrice=500
```
**Förväntat:** Mus (349 kr)  
**Faktiskt:** Laptop (12 999 kr)

### Var du ska leta
`src/api/Controllers/ProductsController.cs` → metod `Search`

### Steg
1. Sätt breakpoint på raden med `query = query.Where(p => p.Price ...)`
2. Kör sökningen från Swagger med `maxPrice=500`
3. Öppna **Watch** och skriv `request.MaxPrice` – värdet läses in korrekt?
4. Stega över raden och tryck F5 för att köra klart
5. Titta på svaret i Swagger – stämmer det med filtret?

### Bonus – Conditional breakpoint
Sätt ett conditional breakpoint som bara triggar när `maxPrice` är under 1 000:
1. Högerklicka på breakpointen → **Conditions**
2. Skriv: `request.MaxPrice < 1000`
3. Testa med `maxPrice=500` – triggar den?
4. Testa med `maxPrice=20000` – triggar den?

### Fix
Ändra en operator i Where-satsen.

---

## Verifiering

När alla tre buggar är fixade – kör konsol-appen igen från början. Förväntat resultat:

| Demo | Förväntat |
|------|-----------|
| Demo 1 – SQL Injection | `[ERR] ⚠️ MÖJLIG SQL INJECTION` syns i API-loggen |
| Demo 2 – Brute Force | Warning ×4, sedan Error (konto låst) |
| Demo 3 – JWT | Alice 200 OK, Bob 403 Forbidden |
| Demo 4 – Audit Trail | `UserId` har ett riktigt GUID i AuditLogs |
| Demo 3 – MaxPrice | `maxPrice=500` returnerar Mus (349 kr) |

---

## Extrauppgift

Sätt ett conditional breakpoint i `SecurityAuditMiddleware.DetectSuspiciousActivity` som bara triggar när `decodedQuery` innehåller strängen `"union"`.

Skicka sedan via Swagger:
```
GET /api/products/search?name=union select
```

Titta i **Call Stack**-fönstret. Vilka metoder har anropats för att nå hit? Klicka på olika frames och se vad som gällde där.