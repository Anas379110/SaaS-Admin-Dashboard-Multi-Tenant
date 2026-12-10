import { Component, OnDestroy, OnInit, ElementRef, ViewChild } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import * as d3 from 'd3';
import Chart from 'chart.js/auto';
import * as signalR from '@microsoft/signalr';
import { ApiService, Summary, RevenuePoint, ActivityItem, Member, Tenant } from './api.service';
import { SessionService } from './session.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './dashboard.component.html',
  styleUrls: ['./dashboard.component.css'],
})
export class DashboardComponent implements OnInit, OnDestroy {
  @ViewChild('lineChart', { static: false }) lineChart?: ElementRef<HTMLElement>;

  summary: Summary | null = null;
  series: RevenuePoint[] = [];
  activity: ActivityItem[] = [];
  members: Member[] = [];
  tenants: Tenant[] = [];
  userName = '';
  userRole = '';
  currentTenant = '';
  error = '';
  busy = false;
  newRevenue = { amount: null as number | null, category: 'Subscriptions' };
  categories = ['Subscriptions', 'Services', 'Licensing', 'Support'];
  newTenantName = '';
  roles = ['Owner', 'Admin', 'Member'];

  private hub: signalR.HubConnection | null = null;
  private doughnut: Chart | null = null;

  constructor(private api: ApiService, private session: SessionService, private router: Router) {}

  async ngOnInit() {
    if (!this.session.get()) { this.router.navigate(['/login']); return; }
    try {
      const me = await this.api.me();
      this.userName = me.user.name;
      this.tenants = me.memberships;
      if (this.tenants.length === 0) return; // show create-tenant state
      // Login tokens carry no tenant claim; switch into the first workspace to get a tenant-scoped token.
      await this.switchTenant(this.tenants[0].tenantId);
    } catch {
      this.session.clear();
      this.router.navigate(['/login']);
    }
  }

  ngOnDestroy() { this.hub?.stop(); }

  get canWrite(): boolean { return this.userRole === 'Owner' || this.userRole === 'Admin'; }

  async loadAll() {
    [this.summary, this.series, this.activity, this.members] = await Promise.all([
      this.api.summary(), this.api.revenue(30), this.api.activity(), this.api.members(),
    ]);
    setTimeout(() => { this.renderLine(); this.renderDoughnut(); });
  }

  async switchTenant(id: string) {
    const t = await this.api.switchTenant(id);
    this.session.set(t.token);
    this.currentTenant = id;
    this.userRole = this.tenants.find((x) => x.tenantId === id)?.role ?? '';
    await this.hub?.stop();
    await this.loadAll();
    this.connectHub();
  }

  async createTenant() {
    if (this.newTenantName.trim().length < 2) return;
    this.busy = true;
    try {
      const created = await this.api.createTenant(this.newTenantName.trim());
      this.session.set(created.token);
      const me = await this.api.me();
      this.tenants = me.memberships;
      this.currentTenant = created.tenant.id;
      this.userRole = 'Owner';
      this.newTenantName = '';
      await this.hub?.stop();
      await this.loadAll();
      this.connectHub();
    } finally { this.busy = false; }
  }

  async addRevenue() {
    if (!this.newRevenue.amount || this.newRevenue.amount <= 0) return;
    await this.api.addRevenue(this.newRevenue.amount, this.newRevenue.category);
    this.newRevenue.amount = null;
  }

  async loadSample() {
    this.busy = true; this.error = '';
    try { await this.api.sampleData(); }
    catch (e) { this.error = 'Sample set already loaded.'; }
    finally { this.busy = false; }
  }

  async changeRole(m: Member, role: string) {
    try { await this.api.setRole(m.userId, role); m.role = role; }
    catch { this.error = 'Not allowed: only an Owner can change or grant the Owner role.'; }
  }

  logout() { this.session.clear(); this.router.navigate(['/login']); }

  private connectHub() {
    const base = this.api.apiBase();
    this.hub = new signalR.HubConnectionBuilder()
      .withUrl(`${base}/hubs/dashboard`, { accessTokenFactory: () => this.session.get() ?? '' })
      .withAutomaticReconnect()
      .build();
    this.hub.on('event', async (ev: { type: string; message: string; at: string }) => {
      this.activity = [{ id: crypto.randomUUID(), type: ev.type, message: ev.message, createdAt: ev.at }, ...this.activity].slice(0, 20);
      [this.summary, this.series] = await Promise.all([this.api.summary(), this.api.revenue(30)]);
      this.renderLine(); this.renderDoughnut();
    });
    this.hub.start().catch(() => { /* real-time optional; data still loads via REST */ });
  }

  private renderLine() {
    const el = this.lineChart?.nativeElement;
    if (!el) return;
    el.innerHTML = '';
    const width = el.clientWidth || 520, height = 220, m = { top: 12, right: 12, bottom: 24, left: 44 };
    const svg = d3.select(el).append('svg').attr('width', width).attr('height', height);
    const x = d3.scaleTime().domain(d3.extent(this.series, (d) => new Date(d.date)) as [Date, Date]).range([m.left, width - m.right]);
    const y = d3.scaleLinear().domain([0, d3.max(this.series, (d) => d.total) ?? 1]).nice().range([height - m.bottom, m.top]);
    svg.append('g').attr('transform', `translate(0,${height - m.bottom})`).call(d3.axisBottom(x).ticks(6).tickFormat(d3.timeFormat('%b %d') as any));
    svg.append('g').attr('transform', `translate(${m.left},0)`).call(d3.axisLeft(y).ticks(4));
    const line = d3.line<RevenuePoint>().x((d) => x(new Date(d.date))).y((d) => y(d.total)).curve(d3.curveMonotoneX);
    svg.append('path').datum(this.series).attr('fill', 'none').attr('stroke', '#4f46e5').attr('stroke-width', 2).attr('d', line);
    const area = d3.area<RevenuePoint>().x((d) => x(new Date(d.date))).y0(height - m.bottom).y1((d) => y(d.total)).curve(d3.curveMonotoneX);
    svg.append('path').datum(this.series).attr('fill', 'rgba(79,70,229,.12)').attr('d', area);
  }

  private renderDoughnut() {
    if (!this.summary) return;
    const canvas = document.getElementById('catChart') as HTMLCanvasElement | null;
    if (!canvas) return;
    this.doughnut?.destroy();
    this.doughnut = new Chart(canvas, {
      type: 'doughnut',
      data: {
        labels: this.summary.byCategory.map((c) => c.category),
        datasets: [{ data: this.summary.byCategory.map((c) => c.total), backgroundColor: ['#4f46e5', '#0ea5e9', '#10b981', '#f59e0b', '#ef4444'] }],
      },
      options: { plugins: { legend: { position: 'bottom' } }, maintainAspectRatio: false },
    });
  }
}
