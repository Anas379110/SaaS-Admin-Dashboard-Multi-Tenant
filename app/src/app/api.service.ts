import { Injectable } from '@angular/core';
import { SessionService } from './session.service';
import { environment } from '../environments/environment';

export interface Summary { totalRevenue: number; recordCount: number; members: number; byCategory: { category: string; total: number; count: number }[] }
export interface RevenuePoint { date: string; total: number }
export interface ActivityItem { id: string; type: string; message: string; createdAt: string }
export interface Member { userId: string; name: string; email: string; role: string; createdAt: string }
export interface Tenant { tenantId: string; name: string; slug: string; role: string }

@Injectable({ providedIn: 'root' })
export class ApiService {
  private base = environment.apiUrl;

  constructor(private session: SessionService) {}

  private async req<T>(path: string, init?: RequestInit, withAuth = true): Promise<T> {
    const token = this.session.get();
    const res = await fetch(`${this.base}${path}`, {
      ...init,
      headers: {
        'Content-Type': 'application/json',
        ...(withAuth && token ? { Authorization: `Bearer ${token}` } : {}),
        ...init?.headers,
      },
    });
    if (!res.ok) throw new Error(`${res.status}`);
    return res.json();
  }

  login(email: string, password: string) {
    return this.req<{ token: string; user: { id: string; email: string; name: string } }>(
      '/api/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) }, false);
  }
  me() { return this.req<{ user: { id: string; email: string; name: string }; memberships: Tenant[] }>('/api/auth/me'); }
  createTenant(name: string) { return this.req<{ tenant: { id: string; name: string }; token: string }>('/api/tenants', { method: 'POST', body: JSON.stringify({ name }) }); }
  switchTenant(id: string) { return this.req<{ token: string }>(`/api/tenants/${id}/switch`, { method: 'POST' }); }
  summary() { return this.req<Summary>('/api/dashboard/summary'); }
  revenue(days = 30) { return this.req<RevenuePoint[]>(`/api/dashboard/revenue?days=${days}`); }
  addRevenue(amount: number, category: string) {
    return this.req('/api/dashboard/revenue', { method: 'POST', body: JSON.stringify({ amount, category }) });
  }
  activity() { return this.req<ActivityItem[]>('/api/dashboard/activity'); }
  members() { return this.req<Member[]>('/api/members'); }
  setRole(userId: string, role: string) {
    return this.req(`/api/members/${userId}/role`, { method: 'PATCH', body: JSON.stringify({ role }) });
  }
  sampleData() { return this.req<{ inserted: number }>('/api/tenants/sample-data', { method: 'POST' }); }
  apiBase() { return this.base; }
}
