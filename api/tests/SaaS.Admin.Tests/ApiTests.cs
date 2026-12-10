using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SaaS.Admin.Tests;

public class ApiFixture : IDisposable
{
    public WebApplicationFactory<Program> Factory { get; } = new WebApplicationFactory<Program>();
    public void Dispose() => Factory.Dispose();
}

public class ApiTests : IClassFixture<ApiFixture>
{
    private readonly HttpClient _http;

    public ApiTests(ApiFixture fx) => _http = fx.Factory.CreateClient();

    private async Task<string> Register(string email, string name)
    {
        var res = await _http.PostAsJsonAsync("/api/auth/register", new { email, password = "password123", name });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>())!["token"].GetString()!;
    }

    private async Task<(string Token, Guid TenantId)> RegisterWithTenant(string email, string name, string tenant)
    {
        var plain = await Register(email, name);
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/tenants") { Content = JsonContent.Create(new { name = tenant }) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", plain);
        var res = await _http.SendAsync(req);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
        var tenantId = body!["tenant"].GetProperty("id").GetGuid();
        return (body["token"].GetString()!, tenantId);
    }

    private HttpRequestMessage Authed(HttpMethod method, string url, string token, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) req.Content = JsonContent.Create(body);
        return req;
    }

    [Fact]
    public async Task Landing_ApiIndex_Health_AreReachable()
    {
        var landing = await _http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
        Assert.Contains("text/html", landing.Content.Headers.ContentType?.ToString());

        var index = await _http.GetAsync("/api");
        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Contains("/api/tenants", await index.Content.ReadAsStringAsync());

        var health = await _http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Contains("\"database\":true", await health.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Register_Login_Duplicate_Flow()
    {
        var email = $"dup-{Guid.NewGuid():N}@example.com";
        await Register(email, "First");
        var dup = await _http.PostAsJsonAsync("/api/auth/register", new { email, password = "password123", name = "Again" });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        var bad = await _http.PostAsJsonAsync("/api/auth/login", new { email, password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var ok = await _http.PostAsJsonAsync("/api/auth/login", new { email, password = "password123" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Tenant_Isolation_Is_Enforced()
    {
        var (tokenA, tenantA) = await RegisterWithTenant($"a-{Guid.NewGuid():N}@example.com", "Owner A", $"tenant-a-{Guid.NewGuid():N}");
        var (tokenB, _) = await RegisterWithTenant($"b-{Guid.NewGuid():N}@example.com", "Owner B", $"tenant-b-{Guid.NewGuid():N}");

        // A writes revenue; only A can read it.
        var write = await _http.SendAsync(Authed(HttpMethod.Post, "/api/dashboard/revenue", tokenA, new { amount = 123.45m, category = "Licensing" }));
        Assert.Equal(HttpStatusCode.Created, write.StatusCode);

        var sumA = await _http.SendAsync(Authed(HttpMethod.Get, "/api/dashboard/summary", tokenA));
        Assert.Contains("123.45", await sumA.Content.ReadAsStringAsync());

        var sumB = await _http.SendAsync(Authed(HttpMethod.Get, "/api/dashboard/summary", tokenB));
        var bodyB = await sumB.Content.ReadAsStringAsync();
        Assert.DoesNotContain("123.45", bodyB);
        Assert.Contains("\"totalRevenue\":0", bodyB);

        // B cannot switch into A's tenant.
        var switchRes = await _http.SendAsync(Authed(HttpMethod.Post, $"/api/tenants/{tenantA}/switch", tokenB));
        Assert.Equal(HttpStatusCode.Forbidden, switchRes.StatusCode);

        // A token-less user with no tenant context gets a clear 400 on tenant endpoints.
        var plain = await Register($"c-{Guid.NewGuid():N}@example.com", "No Tenant");
        var noTenant = await _http.SendAsync(Authed(HttpMethod.Get, "/api/dashboard/summary", plain));
        Assert.Equal(HttpStatusCode.BadRequest, noTenant.StatusCode);
    }

    [Fact]
    public async Task Rbac_Roles_Are_Enforced_Per_Tenant()
    {
        var (ownerToken, tenantId) = await RegisterWithTenant($"o-{Guid.NewGuid():N}@example.com", "Owner", $"t-{Guid.NewGuid():N}");

        // second user joins as Member
        var memberPlain = await Register($"m-{Guid.NewGuid():N}@example.com", "Member");
        var meRes = await _http.SendAsync(Authed(HttpMethod.Get, "/api/auth/me", memberPlain));
        var memberId = (await meRes.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>())!
            ["user"].GetProperty("id").GetGuid();

        var add = await _http.SendAsync(Authed(HttpMethod.Post, $"/api/members/{memberId}", ownerToken));
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);

        // member switches into the tenant
        var sw = await _http.SendAsync(Authed(HttpMethod.Post, $"/api/tenants/{tenantId}/switch", memberPlain));
        Assert.Equal(HttpStatusCode.OK, sw.StatusCode);
        var memberToken = (await sw.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>())!["token"].GetString()!;

        // Member can read but cannot write revenue
        Assert.Equal(HttpStatusCode.OK, (await _http.SendAsync(Authed(HttpMethod.Get, "/api/dashboard/summary", memberToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _http.SendAsync(Authed(HttpMethod.Post, "/api/dashboard/revenue", memberToken, new { amount = 10m, category = "Support" }))).StatusCode);

        // Owner promotes member to Admin
        var promote = await _http.SendAsync(Authed(HttpMethod.Patch, $"/api/members/{memberId}/role", ownerToken, new { role = "Admin" }));
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);

        // Old member token resolves the role from the database, so Admin rights apply immediately
        Assert.Equal(HttpStatusCode.Created,
            (await _http.SendAsync(Authed(HttpMethod.Post, "/api/dashboard/revenue", memberToken, new { amount = 10m, category = "Support" }))).StatusCode);

        // Admin cannot change the Owner's role
        var ownerMe = await _http.SendAsync(Authed(HttpMethod.Get, "/api/auth/me", ownerToken));
        var ownerId = (await ownerMe.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>())!
            ["user"].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _http.SendAsync(Authed(HttpMethod.Patch, $"/api/members/{ownerId}/role", memberToken, new { role = "Member" }))).StatusCode);
    }

    [Fact]
    public async Task Sample_Data_Endpoint_Loads_And_Refuses_When_Not_Empty()
    {
        var (token, _) = await RegisterWithTenant($"s-{Guid.NewGuid():N}@example.com", "Sampler", $"s-{Guid.NewGuid():N}");
        var load = await _http.SendAsync(Authed(HttpMethod.Post, "/api/tenants/sample-data", token));
        Assert.Equal(HttpStatusCode.Created, load.StatusCode);
        var again = await _http.SendAsync(Authed(HttpMethod.Post, "/api/tenants/sample-data", token));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var series = await _http.SendAsync(Authed(HttpMethod.Get, "/api/dashboard/revenue?days=30", token));
        Assert.Equal(HttpStatusCode.OK, series.StatusCode);
        Assert.Contains("\"total\":", await series.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sso_Config_Reports_Disabled_Without_Authority()
    {
        var res = await _http.GetAsync("/api/auth/sso/config");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("\"enabled\":false", await res.Content.ReadAsStringAsync());
    }
}
