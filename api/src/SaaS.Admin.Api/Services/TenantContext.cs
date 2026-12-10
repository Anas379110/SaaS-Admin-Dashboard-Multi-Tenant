namespace SaaS.Admin.Api.Services;

/// <summary>Current tenant resolved from the authenticated request (ADR-01: central enforcement).</summary>
public interface ITenantContext
{
    Guid? TenantId { get; set; }
    Guid? UserId { get; set; }
    string? Role { get; set; }
}

public class TenantContext : ITenantContext
{
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public string? Role { get; set; }
}
