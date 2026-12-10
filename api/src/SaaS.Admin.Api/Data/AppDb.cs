using Microsoft.EntityFrameworkCore;
using SaaS.Admin.Api.Services;

namespace SaaS.Admin.Api.Data;

public class AppDb : DbContext
{
    private readonly ITenantContext _tenant;

    public AppDb(DbContextOptions<AppDb> options, ITenantContext tenant) : base(options)
    {
        _tenant = tenant;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<RevenueRecord> RevenueRecords => Set<RevenueRecord>();
    public DbSet<ActivityEvent> ActivityEvents => Set<ActivityEvent>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<User>().HasIndex(u => u.Email).IsUnique();
        mb.Entity<Tenant>().HasIndex(t => t.Slug).IsUnique();
        mb.Entity<Membership>().HasIndex(m => new { m.TenantId, m.UserId }).IsUnique();
        mb.Entity<Membership>().HasOne(m => m.Tenant).WithMany().HasForeignKey(m => m.TenantId);
        mb.Entity<Membership>().HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId);
        mb.Entity<RevenueRecord>().HasIndex(r => new { r.TenantId, r.Date });
        mb.Entity<ActivityEvent>().HasIndex(a => new { a.TenantId, a.CreatedAt });

        // ADR-01: tenant isolation enforced centrally — every tenant-scoped query is filtered here,
        // so business code can never forget a TenantId filter.
        mb.Entity<RevenueRecord>().HasQueryFilter(r => _tenant.TenantId == null || r.TenantId == _tenant.TenantId);
        mb.Entity<ActivityEvent>().HasQueryFilter(a => _tenant.TenantId == null || a.TenantId == _tenant.TenantId);
    }
}
