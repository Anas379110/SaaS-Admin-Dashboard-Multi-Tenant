"use client";
import { useTranslations, useLocale } from "next-intl";
import { useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { setSession, APP_URL } from "@/lib/auth";

export default function LoginPage() {
  const t = useTranslations("auth");
  const locale = useLocale();
  const [email, setEmail] = useState(""); const [password, setPassword] = useState("");
  const [err, setErr] = useState(false); const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault(); setBusy(true); setErr(false);
    try {
      const s = await api.login(email, password);
      setSession({ token: s.token, name: s.user.name, email: s.user.email });
      window.location.href = `${APP_URL}/#token=${encodeURIComponent(s.token)}`;
    } catch { setErr(true); setBusy(false); }
  }
  return (
    <form onSubmit={submit} className="max-w-sm mx-auto bg-white border rounded-lg p-6 space-y-3">
      <h1 className="text-xl font-bold">{t("loginTitle")}</h1>
      <input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} placeholder={t("email")} className="w-full border rounded-md px-3 py-2" />
      <input type="password" required value={password} onChange={(e) => setPassword(e.target.value)} placeholder={t("password")} className="w-full border rounded-md px-3 py-2" />
      {err && <p className="text-red-600 text-sm">{t("error")}</p>}
      <button disabled={busy} className="w-full bg-indigo-600 text-white py-2 rounded-md disabled:opacity-50">{t("loginBtn")}</button>
      <p className="text-sm text-slate-600">{t("noAccount")} <Link href={`/${locale}/register`} className="text-indigo-700 underline">{t("register")}</Link></p>
    </form>
  );
}
