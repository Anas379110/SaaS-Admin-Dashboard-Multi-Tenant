# Multi-Tenant SaaS Dashboard Application

A multi-tenant SaaS admin dashboard: per-tenant data isolation, tenant-scoped RBAC,
real-time dashboard updates over SignalR, an event bus for domain events, and single
sign-on through an OpenID Connect adapter.

## Stack

| Layer | Technology |
| --- | --- |
| API | ASP.NET Core 8 (minimal APIs), EF Core |
| Database | PostgreSQL (Neon) — see ADR-04 |
| Real-time | SignalR |
| Event bus | Redis Pub/Sub (Render Key Value) — see ADR-05 |
| SSO | OpenID Connect adapter — see ADR-07 |
| Frontends | Next.js shell + Angular dashboard (D3.js + Chart.js) — stage 2 |
| Hosting | Render (API, Docker) + Vercel (frontends) — see ADR-06 |

## Repository layout

- `api/` — ASP.NET Core API, Dockerfile, xUnit tests
- `site/` — Next.js shell (stage 2)
- `app/` — Angular dashboard (stage 2)
- `docs/`-level decisions live in [DECISIONS.md](./DECISIONS.md)

## Run locally

```bash
cd api
dotnet restore SaaS.Admin.sln
dotnet test SaaS.Admin.sln          # 6 tests: isolation, RBAC, auth, health
dotnet run --project src/SaaS.Admin.Api
```

With Docker:

```bash
docker build -t saas-admin-api api/
docker run -p 8080:8080 saas-admin-api
```

Configuration (all optional locally):

| Variable | Purpose |
| --- | --- |
| `DATABASE_URL` | PostgreSQL connection (Npgsql or URI form); falls back to in-memory |
| `REDIS_URL` | Redis connection for the event bus; falls back to in-process bus |
| `JWT_SECRET` | Signing key for local JWTs |
| `FRONTEND_ORIGIN` | Comma-separated CORS origins (default: any) |
| `SSO__AUTHORITY`, `SSO__CLIENT_ID` | OIDC provider for SSO (`/api/auth/sso/*`) |

## Multi-tenancy model

Shared database, shared schema: every tenant-scoped row carries a `TenantId`, and the
DbContext applies a global query filter from the request's tenant context (ADR-01).
The tenant context is resolved in one middleware from the JWT `tid` claim and verified
against the membership table on every request, so role changes take effect immediately
and no business code can forget the filter.

## API summary

- Auth: `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/me`
- SSO: `GET /api/auth/sso/config`, `POST /api/auth/sso/exchange`
- Tenants: `GET/POST /api/tenants`, `POST /api/tenants/{id}/switch`
- Members (RBAC): `GET /api/members`, `PATCH /api/members/{userId}/role`, `POST /api/members/{userId}`
- Dashboard: `GET /api/dashboard/summary`, `GET /api/dashboard/revenue?days=30`,
  `POST /api/dashboard/revenue`, `GET /api/dashboard/activity`, `POST /api/tenants/sample-data`
- Ops: `GET /health`, `GET /api`, WebSocket `/hubs/dashboard`

CI builds, tests and docker-builds on every push (`.github/workflows/ci.yml`).
