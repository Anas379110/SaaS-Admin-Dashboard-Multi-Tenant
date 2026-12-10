import { getTranslations, setRequestLocale } from "next-intl/server";
import Link from "next/link";

export const dynamic = "force-dynamic";

export default async function Home({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = await params;
  setRequestLocale(locale);
  const t = await getTranslations("home");
  const appUrl = process.env.NEXT_PUBLIC_APP_URL ?? "http://localhost:4200";
  const features = ["isolation", "rbac", "realtime", "sso"] as const;

  return (
    <div className="space-y-12">
      <section className="text-center py-10">
        <h1 className="text-4xl font-bold mb-3 text-slate-900">{t("hero")}</h1>
        <p className="text-lg text-slate-600 max-w-2xl mx-auto">{t("sub")}</p>
        <div className="mt-6 flex gap-3 justify-center">
          <Link href={`/${locale}/register`} className="bg-indigo-600 text-white px-6 py-2.5 rounded-md font-medium">{t("cta")}</Link>
          <a href={appUrl} className="border border-indigo-600 text-indigo-700 px-6 py-2.5 rounded-md font-medium">{t("openApp")}</a>
        </div>
      </section>
      <section className="grid md:grid-cols-2 gap-4">
        {features.map((f) => (
          <div key={f} className="bg-white border border-slate-200 rounded-lg p-5">
            <h2 className="font-semibold mb-1">{t(`features.${f}.title`)}</h2>
            <p className="text-sm text-slate-600">{t(`features.${f}.desc`)}</p>
          </div>
        ))}
      </section>
      <section className="text-center text-sm text-slate-500">
        <p>{t("stack")}</p>
      </section>
    </div>
  );
}
