const API = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5000";

export type Session = { token: string; user: { id: string; email: string; name: string } };
export type Membership = { tenantId: string; name: string; slug: string; role: string };

async function req<T>(path: string, init?: RequestInit, token?: string): Promise<T> {
  const res = await fetch(`${API}${path}`, {
    ...init,
    headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}), ...init?.headers },
    cache: "no-store",
  });
  if (!res.ok) throw new Error(`${res.status}`);
  return res.json();
}

export const api = {
  login: (email: string, password: string) => req<Session>("/api/auth/login", { method: "POST", body: JSON.stringify({ email, password }) }),
  register: (email: string, password: string, name: string) => req<Session>("/api/auth/register", { method: "POST", body: JSON.stringify({ email, password, name }) }),
  me: (token: string) => req<{ user: Session["user"]; memberships: Membership[] }>("/api/auth/me", {}, token),
  createTenant: (name: string, token: string) => req<{ tenant: { id: string; name: string; slug: string }; token: string }>("/api/tenants", { method: "POST", body: JSON.stringify({ name }) }, token),
  switchTenant: (id: string, token: string) => req<{ token: string }>(`/api/tenants/${id}/switch`, { method: "POST" }, token),
};
