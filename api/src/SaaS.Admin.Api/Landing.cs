namespace SaaS.Admin.Api;

public static class Landing
{
    public static string Html() => """
<!doctype html>
<html lang="ar" dir="rtl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Multi-Tenant SaaS Admin Dashboard — API</title>
<style>
  body { font-family: 'Segoe UI', Tahoma, sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; display: flex; min-height: 100vh; align-items: center; justify-content: center; }
  .card { max-width: 640px; padding: 2.5rem; text-align: center; }
  h1 { color: #818cf8; margin: 0 0 .5rem; font-size: 1.6rem; }
  p { color: #94a3b8; line-height: 1.8; }
  .tag { display: inline-block; background: #1e293b; border: 1px solid #334155; border-radius: 999px; padding: .25rem .9rem; margin: .2rem; font-size: .85rem; color: #cbd5e1; }
  a { color: #818cf8; text-decoration: none; }
  .links { margin-top: 1.4rem; }
  .links a { border: 1px solid #4f46e5; border-radius: .5rem; padding: .5rem 1.2rem; margin: 0 .3rem; }
  .en { direction: ltr; font-size: .85rem; color: #64748b; margin-top: 1.6rem; }
</style>
</head>
<body>
<div class="card">
  <h1>لوحة تحكم SaaS متعددة المستأجرين — واجهة API</h1>
  <p>منصة إدارية بعزل كامل لبيانات كل مستأجر، وصلاحيات RBAC على مستوى كل مستأجر، وتحديثات لحظية عبر SignalR، وتسجيل دخول موحّد عبر OpenID Connect.</p>
  <div>
    <span class="tag">ASP.NET Core 8</span>
    <span class="tag">PostgreSQL</span>
    <span class="tag">SignalR</span>
    <span class="tag">Redis Pub/Sub</span>
    <span class="tag">OIDC SSO</span>
    <span class="tag">Docker</span>
  </div>
  <div class="links">
    <a href="/api">فهرس نقاط النهاية /api</a>
    <a href="/health">الحالة /health</a>
  </div>
  <p class="en">Multi-tenant SaaS dashboard API: per-tenant data isolation, tenant-scoped RBAC, real-time SignalR updates, OpenID Connect single sign-on. See /api for the endpoint index.</p>
</div>
</body>
</html>
""";
}
