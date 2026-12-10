"use client";
export type StoredSession = { token: string; name: string; email: string };
const KEY = "saas_session";
export function getSession(): StoredSession | null {
  if (typeof window === "undefined") return null;
  try { const s = localStorage.getItem(KEY); return s ? JSON.parse(s) : null; } catch { return null; }
}
export function setSession(s: StoredSession | null) {
  if (s) localStorage.setItem(KEY, JSON.stringify(s)); else localStorage.removeItem(KEY);
}
export const APP_URL = process.env.NEXT_PUBLIC_APP_URL ?? "http://localhost:4200";
