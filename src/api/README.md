# SecureApiDemo – .NET 8 Loggning & Databassäkerhet

## Kom igång

```bash
cd SecureApiDemo
dotnet restore
dotnet run
# Öppna: http://localhost:5000/swagger
```

## Demo-scenarion

### 1. SQL Injection – Säker vs Osäker sökning
Testa i Swagger: `GET /api/products/search?name=' OR '1'='1`
- Säker (EF Core LINQ): returnerar 0 resultat, loggar attack-indikator
- Osäker (FromSqlRaw med concat): returnerar ALLA produkter

### 2. Brute Force + Account Lockout
```bash
# Felaktigt lösenord 5 gånger → kontot låses i 15 minuter
POST /api/auth/login  { "username": "bob", "password": "fel" }
```
Observera Serilog-loggarna: Warning → Warning → Warning → Error (konto låst)

### 3. JWT – Rollbaserad åtkomst
```bash
# Logga in som alice (Admin)
POST /api/auth/login  { "username": "alice", "password": "Password123!" }
# Kopiera token → Authorize-knapp i Swagger → GET /api/users ✅

# Logga in som bob (User)  
POST /api/auth/login  { "username": "bob", "password": "Password456!" }
# Bob kan INTE nå GET /api/users → 403 Forbidden (loggas!)
```

### 4. Audit Trail
```bash
# Uppdatera en produkt (kräver login)
PUT /api/products/1  { "name": "Gaming Laptop", "price": 15999, "category": "Elektronik" }
# Kolla AuditLogs-tabellen – old/new values sparade med userId + IP
```

### 5. Seq – Visuell logganalys (valfritt)
```bash
docker run -e ACCEPT_EULA=Y -p 5341:80 datalust/seq
# Avkommentera Seq-sink i Program.cs
# Öppna: http://localhost:5341
```

## Arkitektur

```
HTTP Request
    ↓
SecurityAuditMiddleware   ← Detekterar SQLi/XSS, loggar 401/403
    ↓
Serilog Request Logging   ← Strukturerad HTTP-loggning
    ↓
UseAuthentication/Authorization
    ↓
Controller
    ↓
UserService / EF Core     ← Parametriserade queries, BCrypt, Audit trail
    ↓
SQLite (secure-demo.db)
```

## Säkerhetsprinciper i koden

| Princip | Implementering |
|---------|----------------|
| SQL Injection-skydd | EF Core LINQ → parametriserade queries |
| Lösenordslagring | BCrypt hash (aldrig klartext) |
| Autentisering | JWT Bearer tokens |
| Auktorisering | Rollbaserad ([Authorize(Roles="Admin")]) |
| Account lockout | 5 felförsök → 15 min lås |
| Audit trail | Databas-logg med old/new values |
| Strukturerad loggning | Serilog + enrichers + Seq |
| Data exposure | DTOs – aldrig entiteter med PasswordHash direkt |
