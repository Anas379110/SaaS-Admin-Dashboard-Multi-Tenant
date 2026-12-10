"use client";
import { useTranslations, useLocale } from "next-intl";
import { useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { setSession, APP_URL } from "@/lib/auth";

export default function RegisterPage() {
  const t = useTranslations("auth");
  const locale = useLocale();
  const [f, setF] = useState({ email: "", password: "", name: "", tenant: "" });
  const [err, setErr] = useState(false); const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault(); setBusy(true); setErr(false);
    try {
      const s = await api.register(f.email, f.password, f.name);
      let token = s.token;
      if (f.tenant.trim().length >= 2) {
        const created = await api.createTenant(f.tenant.trim(), token);
        token = created.token; // token now carries the tenant context
      }
      setSession({ token, name: s.user.name, email: s.user.email });
      window.location.href = `${APP_URL}/#token=${encodeURIComponent(token)}`;
    } catch { setErr(true); setBusy(false); }
  }
  return (
    <form onSubmit={submit} className="max-w-sm mx-auto bg-white border rounded-lg p-6 space-y-3">
      <h1 className="text-xl font-bold">{t("registerTitle")}</h1>
      <input required value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} placeholder={t("name")} className="w-full border rounded-md px-3 py-2" />
      <input type="email" required value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} placeholder={t("email")} className="w-full border rounded-md px-3 py-2" />
      <input type="password" required minLength={8} value={f.password} onChange={(e) => setF({ ...f, password: e.target.value })} placeholder={t("password")} className="w-full border rounded-md px-3 py-2" />
      <input value={f.tenant} onChange={(e) => setF({ ...f, tenant: e.target.value })} placeholder={t("tenant")} className="w-full border rounded-md px-3 py-2" />
      <p className="text-xs text-slate-500">{t("tenantHint")}</p>
      {err && <p className="text-red-600 text-sm">{t("error")}</p>}
      <button disabled={busy} className="w-full bg-indigo-600 text-white py-2 rounded-md disabled:opacity-50">{t("registerBtn")}</button>
      <p className="text-sm text-slate-600">{t("haveAccount")} <Link href={`/${locale}/login`} className="text-indigo-700 underline">{t("login")}</Link></p>
    </form>
  );
}
