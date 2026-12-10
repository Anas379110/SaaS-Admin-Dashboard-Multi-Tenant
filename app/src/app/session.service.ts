import { Injectable } from '@angular/core';

const KEY = 'saas_app_token';

@Injectable({ providedIn: 'root' })
export class SessionService {
  private token: string | null = null;

  constructor() {
    // Token handoff from the Next.js shell: /?token=<jwt> (query param; the app uses hash routing)
    if (typeof window !== 'undefined') {
      const q = new URLSearchParams(window.location.search);
      const t = q.get('token');
      if (t) {
        localStorage.setItem(KEY, t);
        history.replaceState(null, '', window.location.pathname + window.location.hash);
      }
      this.token = localStorage.getItem(KEY);
    }
  }

  get(): string | null {
    return this.token ?? localStorage.getItem(KEY);
  }
  set(token: string): void {
    this.token = token;
    localStorage.setItem(KEY, token);
  }
  clear(): void {
    this.token = null;
    localStorage.removeItem(KEY);
  }
}
