"use client";

import { useEffect, useState } from "react";
import { getAuth, onAuthStateChanged, type User } from "firebase/auth";
import { publisherApp } from "@/services/firebase";
import { API_BASE_URL } from "@/services/api";
import PerformanceDashboard from "./PerformanceDashboard";

type Lang = "en" | "de";
type Own = { id: string; name: string };

/**
 * The Performance page of the publisher dashboard: how the company's profile and content perform.
 * The numbers belong to the company the signed-in person is a member of (checked on the server).
 */
export default function PublisherPerformance() {
  const auth = getAuth(publisherApp);
  const [user, setUser] = useState<User | null | undefined>(undefined);
  const [companies, setCompanies] = useState<Own[] | null>(null);
  const [active, setActive] = useState("");
  const [lang, setLang] = useState<Lang>("en");

  useEffect(() => onAuthStateChanged(auth, (u) => setUser(u)), [auth]);

  useEffect(() => {
    if (!user) return;
    let cancelled = false;

    (async () => {
      try {
        const token = await user.getIdToken();
        const res = await fetch(`${API_BASE_URL}/api/ai/company/me`, { cache: "no-store", headers: { Authorization: `Bearer ${token}` } });
        const data = res.ok ? await res.json() : null;
        if (cancelled) return;
        const list: Own[] = (data?.providers ?? []).map((p: { id: string; name: string }) => ({ id: p.id, name: p.name }));
        setCompanies(list);
        setActive((current) => current || list[0]?.id || "");
      } catch {
        if (!cancelled) setCompanies([]);
      }
    })();

    return () => { cancelled = true; };
  }, [user]);

  const text = lang === "de"
    ? { empty: "Für Ihr Konto gibt es noch keine Leistungsdaten. Sobald Ihr Unternehmensprofil veröffentlicht ist, erscheinen hier Besuche, Downloads und Leads.", title: "Leistung", sub: "Wie Ihr Profil und Ihre Inhalte abschneiden." }
    : { empty: "There are no performance numbers for your account yet. Once your company profile is published, visits, downloads and leads appear here.", title: "Performance", sub: "How your profile and content perform." };

  if (companies === null) {
    return (
      <div style={{ maxWidth: 1100, margin: "0 auto", padding: "8px 0 48px" }} role="status" aria-busy="true">
        <div className="pub-perf-sk" style={{ width: 180, height: 26, marginBottom: 10 }} />
        <div className="pub-perf-sk" style={{ width: 260, height: 13, marginBottom: 22 }} />
        <div className="pub-perf-sk" style={{ width: "100%", height: 120 }} />
        <style>{`.pub-perf-sk{border-radius:10px;background:linear-gradient(90deg,#eef0f3 25%,#f8f9fb 37%,#eef0f3 63%);background-size:400% 100%;animation:pub-perf-shimmer 1.4s ease infinite}@keyframes pub-perf-shimmer{0%{background-position:100% 50%}100%{background-position:0 50%}}`}</style>
      </div>
    );
  }

  return (
    <div style={{ maxWidth: 1100, margin: "0 auto", padding: "8px 0 48px" }}>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", gap: 12, flexWrap: "wrap", marginBottom: 16 }}>
        <div>
          <h2 style={{ margin: 0, fontSize: 24, fontWeight: 800, letterSpacing: "-.02em" }}>{text.title}</h2>
          <p style={{ margin: "4px 0 0", fontSize: 13.5, color: "#6b7280" }}>{text.sub}</p>
        </div>
        <div role="group" aria-label="Language" style={{ display: "inline-flex", background: "#f3f4f6", borderRadius: 999, padding: 3 }}>
          {(["de", "en"] as const).map((l) => (
            <button key={l} type="button" onClick={() => setLang(l)}
              style={{ border: 0, borderRadius: 999, padding: "5px 12px", fontFamily: "inherit", fontSize: 12, fontWeight: 700, cursor: "pointer", background: lang === l ? "#fff" : "transparent", boxShadow: lang === l ? "0 1px 3px rgba(0,0,0,.12)" : "none" }}>
              {l.toUpperCase()}
            </button>
          ))}
        </div>
      </div>

      {companies.length === 0 ? (
        <div style={{ background: "#f0f9ff", border: "1px solid #bae6fd", color: "#0c4a6e", borderRadius: 16, padding: "16px 20px", fontSize: 14, lineHeight: 1.5 }}>{text.empty}</div>
      ) : (
        <>
          {companies.length > 1 && (
            <div style={{ display: "flex", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
              {companies.map((c) => (
                <button key={c.id} type="button" onClick={() => setActive(c.id)}
                  style={{ border: "1px solid " + (active === c.id ? "#0284c7" : "#e5e7eb"), background: active === c.id ? "#0284c7" : "#fff", color: active === c.id ? "#fff" : "#374151", borderRadius: 999, padding: "6px 14px", fontFamily: "inherit", fontSize: 12.5, fontWeight: 700, cursor: "pointer" }}>
                  {c.name}
                </button>
              ))}
            </div>
          )}
          {active && <PerformanceDashboard key={active + lang} providerId={active} lang={lang} mode="company" getToken={async () => (user ? user.getIdToken() : null)} />}
        </>
      )}
    </div>
  );
}
