import { Injectable } from '@angular/core';

const KEY = 'saas_app_token';

@Injectable({ providedIn: 'root' })
export class SessionService {
  private token: string | null = null;

  constructor() {
    // Token handoff from the Next.js shell: /#token=<jwt>
    if (typeof window !== 'undefined') {
      const hash = window.location.hash;
      const m = hash.match(/#token=([^&]+)/);
      if (m) {
        localStorage.setItem(KEY, decodeURIComponent(m[1]));
        history.replaceState(null, '', window.location.pathname);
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
