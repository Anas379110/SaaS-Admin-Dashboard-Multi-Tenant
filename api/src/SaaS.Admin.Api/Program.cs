using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using SaaS.Admin.Api;
using SaaS.Admin.Api.Data;
using SaaS.Admin.Api.Hubs;
using SaaS.Admin.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

builder.Services.AddScoped<SaaS.Admin.Api.Services.TenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SaaS.Admin.Api.Services.TenantContext>());

builder.Services.AddDbContext<AppDb>((sp, opt) =>
{
    var conn = builder.Configuration["DATABASE_URL"] ?? builder.Configuration.GetConnectionString("Default");
    if (!string.IsNullOrWhiteSpace(conn))
    {
        // Accept both Npgsql-style ("Host=...") and URI-style ("postgresql://user:pass@host/db", Neon format)
        if (conn.StartsWith("postgres", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(conn);
            var userInfo = uri.UserInfo.Split(':', 2);
            conn = $"Host={uri.Host};Port={(uri.Port > 0 ? uri.Port : 5432)};Database={uri.AbsolutePath.Trim('/')};Username={userInfo[0]};Password={userInfo[1]};SSL Mode=Require;Trust Server Certificate=true";
        }
        opt.UseNpgsql(conn);
    }
    else
    {
        opt.UseInMemoryDatabase("saas-admin");
    }
});

builder.Services.AddSingleton<JwtService>();
builder.Services.AddSingleton<IEventBus>(sp =>
{
    var url = builder.Configuration["REDIS_URL"];
    if (string.IsNullOrWhiteSpace(url)) return new LocalEventBus();
    try { return new RedisEventBus(url); }
    catch { return new LocalEventBus(); } // no-op fallback keeps the API functional
});

var jwtSecret = builder.Configuration["JWT_SECRET"] ?? "dev-only-secret-change-me";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    // keep our claim names (sub, tid, role) verbatim — the default inbound map renames tid
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = false, ValidateAudience = false, ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret.PadRight(32, '.'))),
    };
    // SignalR sends the token as ?access_token= from browser clients
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            var token = ctx.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                ctx.Token = token;
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    var origins = builder.Configuration["FRONTEND_ORIGIN"] ?? "*";
    if (origins == "*") p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    else p.WithOrigins(origins.Split(',', StringSplitOptions.TrimEntries)).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
}));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    db.Database.EnsureCreated();
}

app.UseCors();
app.UseAuthentication();

// ADR-01: central tenant resolution — one place reads the tid claim, verifies membership in the
// database (so a role change takes effect immediately), and exposes it to every query filter.
app.Use(async (ctx, next) =>
{
    var tc = ctx.RequestServices.GetRequiredService<ITenantContext>();
    var sub = ctx.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
              ?? ctx.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (Guid.TryParse(sub, out var uid)) tc.UserId = uid;
    var tid = ctx.User?.FindFirst("tid")?.Value;
    if (tc.UserId is Guid userId && Guid.TryParse(tid, out var tenantGuid))
    {
        var db = ctx.RequestServices.GetRequiredService<AppDb>();
        var membership = await db.Memberships
            .FirstOrDefaultAsync(m => m.TenantId == tenantGuid && m.UserId == userId);
        if (membership is not null)
        {
            tc.TenantId = tenantGuid;
            tc.Role = membership.Role.ToString();
        }
    }
    await next();
});

app.UseAuthorization();

// Real-time fan-out: events on the bus reach the tenant's SignalR group.
var bus = app.Services.GetRequiredService<IEventBus>();
var hub = app.Services.GetRequiredService<IHubContext<DashboardHub>>();
bus.Received += async (type, tenantId, message) =>
    await hub.Clients.Group($"tenant-{tenantId}").SendAsync("event", new { type, tenantId, message, at = DateTime.UtcNow });

app.MapHub<DashboardHub>("/hubs/dashboard");

app.MapGet("/", () => Results.Text(Landing.Html(), "text/html"));
app.MapGet("/api", () => Results.Json(new
{
    name = "Multi-Tenant SaaS Admin Dashboard API",
    endpoints = new[]
    {
        "POST /api/auth/register", "POST /api/auth/login", "GET /api/auth/me",
        "GET /api/auth/sso/config", "POST /api/auth/sso/exchange",
        "GET /api/tenants", "POST /api/tenants", "POST /api/tenants/{id}/switch",
        "GET /api/members", "PATCH /api/members/{userId}/role",
        "GET /api/dashboard/summary", "GET /api/dashboard/revenue?days=30",
        "POST /api/dashboard/revenue", "GET /api/dashboard/activity",
        "POST /api/tenants/sample-data", "GET /health", "WS /hubs/dashboard"
    }
}));
app.MapGet("/health", (AppDb db, IEventBus b) =>
{
    var dbOk = db.Database.CanConnect();
    return Results.Json(new { status = dbOk ? "ok" : "degraded", database = dbOk, eventBus = b.Mode },
        statusCode: dbOk ? 200 : 503);
});

// ---------- Auth ----------
app.MapPost("/api/auth/register", async (RegisterReq req, AppDb db, JwtService jwt) =>
{
    var email = req.Email.Trim().ToLowerInvariant();
    if (string.IsNullOrWhiteSpace(email) || req.Password.Length < 8 || string.IsNullOrWhiteSpace(req.Name))
        return Results.BadRequest(new { error = "name, valid email and password of 8+ characters are required" });
    if (await db.Users.AnyAsync(u => u.Email == email))
        return Results.Conflict(new { error = "email already registered" });
    var user = new User { Email = email, Name = req.Name.Trim(), PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password) };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Json(new { token = jwt.Issue(user, null, null), user = new { user.Id, user.Email, user.Name } }, statusCode: 201);
});

app.MapPost("/api/auth/login", async (LoginReq req, AppDb db, JwtService jwt) =>
{
    var email = req.Email.Trim().ToLowerInvariant();
    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
    if (user is null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
        return Results.Unauthorized();
    return Results.Json(new { token = jwt.Issue(user, null, null), user = new { user.Id, user.Email, user.Name } });
});

app.MapGet("/api/auth/me", async (ITenantContext tc, AppDb db) =>
{
    if (tc.UserId is not Guid uid) return Results.Unauthorized();
    var user = await db.Users.FindAsync(uid);
    if (user is null) return Results.Unauthorized();
    var memberships = await db.Memberships.Include(m => m.Tenant)
        .Where(m => m.UserId == uid)
        .Select(m => new { m.TenantId, tenant = m.Tenant.Name, slug = m.Tenant.Slug, role = m.Role })
        .ToListAsync();
    return Results.Json(new { user = new { user.Id, user.Email, user.Name }, memberships });
});

// OIDC SSO adapter (ADR-07): any OpenID Connect provider plugs in via config (SSO__AUTHORITY / SSO__CLIENT_ID).
// Microsoft Entra ID ("Azure AD") works by pointing AUTHORITY at the tenant's v2.0 issuer.
app.MapGet("/api/auth/sso/config", (IConfiguration cfg) => Results.Json(new
{
    enabled = !string.IsNullOrWhiteSpace(cfg["SSO__AUTHORITY"]),
    authority = cfg["SSO__AUTHORITY"],
    clientId = cfg["SSO__CLIENT_ID"]
}));

app.MapPost("/api/auth/sso/exchange", async (SsoExchangeReq req, IConfiguration cfg, AppDb db, JwtService jwt) =>
{
    var authority = cfg["SSO__AUTHORITY"];
    var clientId = cfg["SSO__CLIENT_ID"];
    if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(clientId))
        return Results.Json(new { error = "sso not configured" }, statusCode: 501);
    try
    {
        var retriever = new OpenIdConnectConfigurationRetriever();
        var manager = new Microsoft.IdentityModel.Protocols.ConfigurationManager<OpenIdConnectConfiguration>(
            $"{authority.TrimEnd('/')}/.well-known/openid-configuration", retriever);
        var oidc = await manager.GetConfigurationAsync(default);
        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(req.IdToken, new TokenValidationParameters
        {
            ValidIssuer = oidc.Issuer,
            ValidAudience = clientId,
            IssuerSigningKeys = oidc.SigningKeys,
            ValidateLifetime = true,
        }, out _);
        var email = principal.FindFirst(JwtRegisteredClaimNames.Email)?.Value
                    ?? principal.FindFirst(ClaimTypes.Email)?.Value
                    ?? principal.FindFirst("preferred_username")?.Value;
        var name = principal.FindFirst("name")?.Value ?? email;
        if (string.IsNullOrWhiteSpace(email)) return Results.BadRequest(new { error = "id token carries no email claim" });
        email = email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            user = new User { Email = email, Name = name ?? email, PasswordHash = "" };
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        return Results.Json(new { token = jwt.Issue(user, null, null), user = new { user.Id, user.Email, user.Name } });
    }
    catch (SecurityTokenException)
    {
        return Results.Unauthorized();
    }
});

// ---------- Tenants ----------
app.MapPost("/api/tenants", async (CreateTenantReq req, ITenantContext tc, AppDb db, JwtService jwt, IEventBus events) =>
{
    if (tc.UserId is not Guid uid) return Results.Unauthorized();
    var name = req.Name.Trim();
    if (name.Length < 2) return Results.BadRequest(new { error = "tenant name required" });
    var baseSlug = string.Concat(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
    var slug = baseSlug;
    var n = 1;
    while (await db.Tenants.AnyAsync(t => t.Slug == slug)) slug = $"{baseSlug}-{++n}";
    var tenant = new Tenant { Name = name, Slug = slug };
    db.Tenants.Add(tenant);
    db.Memberships.Add(new Membership { TenantId = tenant.Id, UserId = uid, Role = TenantRole.Owner });
    await db.SaveChangesAsync();
    db.ActivityEvents.Add(new ActivityEvent { TenantId = tenant.Id, Type = "tenant.created", Message = $"Tenant \"{name}\" created" });
    await db.SaveChangesAsync();
    var user = (await db.Users.FindAsync(uid))!;
    await events.PublishAsync("tenant.created", tenant.Id, $"Tenant {name} created");
    return Results.Json(new { tenant = new { tenant.Id, tenant.Name, tenant.Slug }, token = jwt.Issue(user, tenant.Id, TenantRole.Owner) }, statusCode: 201);
}).RequireAuthorization();

app.MapGet("/api/tenants", async (ITenantContext tc, AppDb db) =>
{
    if (tc.UserId is not Guid uid) return Results.Unauthorized();
    var tenants = await db.Memberships.Include(m => m.Tenant).Where(m => m.UserId == uid)
        .Select(m => new { m.TenantId, name = m.Tenant.Name, slug = m.Tenant.Slug, role = m.Role }).ToListAsync();
    return Results.Json(tenants);
}).RequireAuthorization();

app.MapPost("/api/tenants/{id:guid}/switch", async (Guid id, ITenantContext tc, AppDb db, JwtService jwt) =>
{
    if (tc.UserId is not Guid uid) return Results.Unauthorized();
    var membership = await db.Memberships.FirstOrDefaultAsync(m => m.TenantId == id && m.UserId == uid);
    if (membership is null) return Results.Forbid();
    var user = (await db.Users.FindAsync(uid))!;
    return Results.Json(new { token = jwt.Issue(user, id, membership.Role) });
}).RequireAuthorization();

// ---------- Members (RBAC, per tenant) ----------
app.MapGet("/api/members", async (ITenantContext tc, AppDb db) =>
{
    var guard = RequireTenant(tc);
    if (guard is not null) return guard;
    var members = await db.Memberships.Include(m => m.User)
        .Where(m => m.TenantId == tc.TenantId)
        .Select(m => new { m.UserId, name = m.User.Name, email = m.User.Email, role = m.Role, m.CreatedAt })
        .ToListAsync();
    return Results.Json(members);
}).RequireAuthorization();

app.MapPatch("/api/members/{userId:guid}/role", async (Guid userId, SetRoleReq req, ITenantContext tc, AppDb db, IEventBus events) =>
{
    var guard = RequireTenant(tc, TenantRole.Owner, TenantRole.Admin);
    if (guard is not null) return guard;
    if (!Enum.TryParse<TenantRole>(req.Role, true, out var newRole))
        return Results.BadRequest(new { error = "role must be Owner, Admin or Member" });
    var target = await db.Memberships.FirstOrDefaultAsync(m => m.TenantId == tc.TenantId && m.UserId == userId);
    if (target is null) return Results.NotFound(new { error = "not a member of this tenant" });
    var callerIsOwner = tc.Role == nameof(TenantRole.Owner);
    // Only an Owner can change an Owner's role or grant Owner.
    if (!callerIsOwner && (target.Role == TenantRole.Owner || newRole == TenantRole.Owner))
        return Results.Json(new { error = "only an Owner can change or grant the Owner role" }, statusCode: 403);
    target.Role = newRole;
    await db.SaveChangesAsync();
    db.ActivityEvents.Add(new ActivityEvent { TenantId = tc.TenantId!.Value, Type = "member.role", Message = $"Role of {userId} set to {newRole}" });
    await db.SaveChangesAsync();
    await events.PublishAsync("member.role", tc.TenantId!.Value, $"Member role updated to {newRole}");
    return Results.Json(new { userId, role = newRole });
}).RequireAuthorization();

app.MapPost("/api/members/{userId:guid}", async (Guid userId, ITenantContext tc, AppDb db) =>
{
    // add an existing platform user to the current tenant (Owner/Admin)
    var guard = RequireTenant(tc, TenantRole.Owner, TenantRole.Admin);
    if (guard is not null) return guard;
    var user = await db.Users.FindAsync(userId);
    if (user is null) return Results.NotFound(new { error = "user not found" });
    if (await db.Memberships.AnyAsync(m => m.TenantId == tc.TenantId && m.UserId == userId))
        return Results.Conflict(new { error = "already a member" });
    db.Memberships.Add(new Membership { TenantId = tc.TenantId!.Value, UserId = userId, Role = TenantRole.Member });
    await db.SaveChangesAsync();
    return Results.Json(new { userId, role = TenantRole.Member }, statusCode: 201);
}).RequireAuthorization();

// ---------- Dashboard data (tenant-scoped by the central query filter) ----------
app.MapGet("/api/dashboard/summary", async (ITenantContext tc, AppDb db) =>
{
    var guard = RequireTenant(tc);
    if (guard is not null) return guard;
    var records = db.RevenueRecords;
    var total = await records.SumAsync(r => (decimal?)r.Amount) ?? 0m;
    var count = await records.CountAsync();
    var byCategory = await records.GroupBy(r => r.Category)
        .Select(g => new { category = g.Key, total = g.Sum(r => r.Amount), count = g.Count() })
        .OrderByDescending(x => x.total).ToListAsync();
    var members = await db.Memberships.CountAsync(m => m.TenantId == tc.TenantId);
    return Results.Json(new { totalRevenue = total, recordCount = count, members, byCategory });
}).RequireAuthorization();

app.MapGet("/api/dashboard/revenue", async (int? days, ITenantContext tc, AppDb db) =>
{
    var guard = RequireTenant(tc);
    if (guard is not null) return guard;
    var from = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(-Math.Clamp(days ?? 30, 1, 365)));
    var series = await db.RevenueRecords.Where(r => r.Date >= from)
        .GroupBy(r => r.Date)
        .Select(g => new { date = g.Key, total = g.Sum(r => r.Amount) })
        .OrderBy(x => x.date).ToListAsync();
    return Results.Json(series);
}).RequireAuthorization();

app.MapPost("/api/dashboard/revenue", async (CreateRevenueReq req, ITenantContext tc, AppDb db, IEventBus events) =>
{
    var guard = RequireTenant(tc, TenantRole.Owner, TenantRole.Admin);
    if (guard is not null) return guard;
    if (req.Amount <= 0 || string.IsNullOrWhiteSpace(req.Category))
        return Results.BadRequest(new { error = "positive amount and category required" });
    var date = req.Date ?? DateOnly.FromDateTime(DateTime.UtcNow.Date);
    var rec = new RevenueRecord { TenantId = tc.TenantId!.Value, Date = date, Amount = req.Amount, Category = req.Category.Trim() };
    db.RevenueRecords.Add(rec);
    db.ActivityEvents.Add(new ActivityEvent { TenantId = rec.TenantId, Type = "revenue.created", Message = $"{rec.Category}: {rec.Amount:0.##} on {rec.Date}" });
    await db.SaveChangesAsync();
    await events.PublishAsync("revenue.created", rec.TenantId, $"{rec.Category} +{rec.Amount:0.##}");
    return Results.Json(new { rec.Id, rec.Date, rec.Amount, rec.Category }, statusCode: 201);
}).RequireAuthorization();

app.MapGet("/api/dashboard/activity", async (ITenantContext tc, AppDb db) =>
{
    var guard = RequireTenant(tc);
    if (guard is not null) return guard;
    var events = await db.ActivityEvents.OrderByDescending(a => a.CreatedAt).Take(20)
        .Select(a => new { a.Id, a.Type, a.Message, a.CreatedAt }).ToListAsync();
    return Results.Json(events);
}).RequireAuthorization();

app.MapPost("/api/tenants/sample-data", async (ITenantContext tc, AppDb db, IEventBus events) =>
{
    var guard = RequireTenant(tc, TenantRole.Owner, TenantRole.Admin);
    if (guard is not null) return guard;
    var existing = await db.RevenueRecords.CountAsync();
    if (existing > 30) return Results.Conflict(new { error = "tenant already has data; sample set is for an empty workspace" });
    var categories = new[] { "Subscriptions", "Services", "Licensing", "Support" };
    var rnd = new Random(42);
    var today = DateTime.UtcNow.Date;
    for (var d = 90; d >= 0; d--)
    {
        foreach (var cat in categories)
        {
            var amount = Math.Round((decimal)(rnd.NextDouble() * 900 + 50), 2);
            db.RevenueRecords.Add(new RevenueRecord
            {
                TenantId = tc.TenantId!.Value,
                Date = DateOnly.FromDateTime(today.AddDays(-d)),
                Amount = amount,
                Category = cat
            });
        }
    }
    db.ActivityEvents.Add(new ActivityEvent { TenantId = tc.TenantId!.Value, Type = "sample.loaded", Message = "90 days of sample revenue loaded" });
    await db.SaveChangesAsync();
    await events.PublishAsync("sample.loaded", tc.TenantId!.Value, "Sample revenue set loaded");
    return Results.Json(new { inserted = 91 * categories.Length }, statusCode: 201);
}).RequireAuthorization();

app.Run();

static IResult? RequireTenant(ITenantContext tc, params TenantRole[] roles)
{
    if (tc.UserId is null) return Results.Unauthorized();
    if (tc.TenantId is null) return Results.Json(new { error = "no active tenant: create one or switch first" }, statusCode: 400);
    if (roles.Length > 0 && !roles.Any(r => r.ToString() == tc.Role))
        return Results.Json(new { error = $"requires role: {string.Join(" or ", roles.Select(r => r.ToString()))}" }, statusCode: 403);
    return null;
}

record RegisterReq(string Email, string Password, string Name);
record LoginReq(string Email, string Password);
record CreateTenantReq(string Name);
record SetRoleReq(string Role);
record CreateRevenueReq(DateOnly? Date, decimal Amount, string Category);
record SsoExchangeReq(string IdToken);

public partial class Program { }
