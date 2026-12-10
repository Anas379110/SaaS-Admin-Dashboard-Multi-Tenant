import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiService } from './api.service';
import { SessionService } from './session.service';
import { environment } from '../environments/environment';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="login-wrap">
      <form (ngSubmit)="submit()" class="card">
        <h1>SaaS Dashboard — Log in</h1>
        <input type="email" [(ngModel)]="email" name="email" placeholder="Email" required>
        <input type="password" [(ngModel)]="password" name="password" placeholder="Password" required>
        <p class="err" *ngIf="err">Invalid credentials.</p>
        <button [disabled]="busy">Log in</button>
        <p class="hint">No account? <a [href]="siteUrl">Register on the main site</a>.</p>
      </form>
    </div>
  `,
  styles: [`
    .login-wrap { display: flex; justify-content: center; padding-top: 4rem; }
    .card { background: #fff; border: 1px solid #e2e8f0; border-radius: .5rem; padding: 1.5rem; width: 22rem; display: flex; flex-direction: column; gap: .75rem; }
    h1 { font-size: 1.15rem; margin: 0; }
    input { border: 1px solid #cbd5e1; border-radius: .375rem; padding: .5rem .75rem; }
    button { background: #4f46e5; color: #fff; border: 0; border-radius: .375rem; padding: .6rem; cursor: pointer; }
    button:disabled { opacity: .5; }
    .err { color: #dc2626; font-size: .85rem; margin: 0; }
    .hint { font-size: .85rem; color: #64748b; margin: 0; }
    a { color: #4f46e5; }
  `],
})
export class LoginComponent {
  email = '';
  password = '';
  err = false;
  busy = false;
  siteUrl = environment.siteUrl;

  constructor(private api: ApiService, private session: SessionService, private router: Router) {}

  async submit() {
    this.busy = true; this.err = false;
    try {
      const s = await this.api.login(this.email, this.password);
      this.session.set(s.token);
      this.router.navigate(['/']);
    } catch {
      this.err = true; this.busy = false;
    }
  }
}
