"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { Loader2, Mail, Send } from "lucide-react";
import ConfirmModal from "./ConfirmModal";
import PerformanceDashboard from "./PerformanceDashboard";

/* eslint-disable @typescript-eslint/no-explicit-any */

type Lang = "en" | "de";
type Api = (path: string, init?: RequestInit) => Promise<{ ok: boolean; status: number; data: any; code?: string }>;
type ProviderRow = { id: string; name: string; live: boolean; platform: string };

const TEXT = {
  en: {
    title: "Performance reports",
    sub: "How each company's profile and content perform, and the monthly report email.",
    monthly: "Monthly report email",
    monthlyHelp: "On the first days of each month, every company with a live profile receives last month's report as a PDF, in its platform's branding. Each company gets it once per month.",
    on: "On", off: "Off", lastRun: "Last run", never: "Not run yet",
    runNow: "Send last month's reports now", running: "Sending…",
    runTitle: "Send all monthly reports now?", runConfirm: "Last month's report will be sent to every company that has not received it yet. Each company gets it only once.", runButton: "Send reports", cancel: "Cancel",
    ran: (r: any) => `Done: ${r.sent} sent, ${r.skipped} skipped, ${r.failed} failed.`,
    company: "Company", pick: "Choose a company", noLive: "no live profile yet",
    sendCompany: "Send last month's report to this company", sendTest: "Send me a test", sending: "Sending…",
    companyTitle: "Send this report to the company?", confirmCompany: "Last month's report will be emailed to all active contacts of this company.", companyButton: "Send report",
    sentCompany: (n: number) => `Sent to ${n} contact${n === 1 ? "" : "s"}.`, sentTest: "Test sent to your own email address.",
    failed: "That did not work. Please try again.", noContacts: "This company has no active contact yet.", noMail: "Email sending is not set up.",
    mondayNote: "Visits are counted for EY ERIC pages. MIDRANGE pages are not counted yet; leads and bookings are always complete.",
  },
  de: {
    title: "Leistungsberichte",
    sub: "Wie Profil und Inhalte jedes Unternehmens abschneiden, und die monatliche Berichts-E-Mail.",
    monthly: "Monatliche Berichts-E-Mail",
    monthlyHelp: "In den ersten Tagen jedes Monats erhält jedes Unternehmen mit Live-Profil den Bericht des Vormonats als PDF im Branding seiner Plattform. Jedes Unternehmen erhält ihn nur einmal pro Monat.",
    on: "An", off: "Aus", lastRun: "Letzter Lauf", never: "Noch nicht gelaufen",
    runNow: "Berichte des Vormonats jetzt senden", running: "Wird gesendet…",
    runTitle: "Alle Monatsberichte jetzt senden?", runConfirm: "Der Bericht des Vormonats wird an jedes Unternehmen gesendet, das ihn noch nicht erhalten hat. Jedes Unternehmen erhält ihn nur einmal.", runButton: "Berichte senden", cancel: "Abbrechen",
    ran: (r: any) => `Fertig: ${r.sent} gesendet, ${r.skipped} übersprungen, ${r.failed} fehlgeschlagen.`,
    company: "Unternehmen", pick: "Unternehmen wählen", noLive: "noch kein Live-Profil",
    sendCompany: "Bericht des Vormonats an dieses Unternehmen senden", sendTest: "Test an mich senden", sending: "Wird gesendet…",
    companyTitle: "Diesen Bericht an das Unternehmen senden?", confirmCompany: "Der Bericht des Vormonats wird per E-Mail an alle aktiven Kontakte dieses Unternehmens gesendet.", companyButton: "Bericht senden",
    sentCompany: (n: number) => `An ${n} Kontakt${n === 1 ? "" : "e"} gesendet.`, sentTest: "Test an Ihre eigene E-Mail-Adresse gesendet.",
    failed: "Das hat nicht geklappt. Bitte versuchen Sie es erneut.", noContacts: "Dieses Unternehmen hat noch keinen aktiven Kontakt.", noMail: "Der E-Mail-Versand ist nicht eingerichtet.",
    mondayNote: "Besuche werden für EY-ERIC-Seiten gezählt. MIDRANGE-Seiten werden noch nicht gezählt; Leads und Buchungen sind immer vollständig.",
  },
};

export default function PerformanceAdminPanel({
  lang, api, getToken,
}: {
  lang: Lang;
  api: Api;
  getToken: () => Promise<string | null>;
}) {
  const t = TEXT[lang];
  const [enabled, setEnabled] = useState<boolean | null>(null);
  const [lastRun, setLastRun] = useState<{ at?: string; text?: string } | null>(null);
  const [providers, setProviders] = useState<ProviderRow[]>([]);
  const [providerId, setProviderId] = useState("");
  const [busy, setBusy] = useState("");
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const [confirm, setConfirm] = useState<"run" | "company" | null>(null);

  // The parent may hand over a new function on every render; a ref keeps it from restarting the loading.
  const apiRef = useRef(api);
  useEffect(() => { apiRef.current = api; });

  const loadSettings = useCallback(async () => {
    const res = await apiRef.current("/api/ai/analytics/settings");
    if (res.ok) {
      setEnabled(!!res.data?.enabled);
      setLastRun({ at: res.data?.lastRunAt, text: res.data?.lastRun });
    }
  }, []);

  useEffect(() => {
    (async () => {
      await loadSettings();
      const res = await apiRef.current("/api/ai/analytics/providers");
      if (res.ok && Array.isArray(res.data)) {
        setProviders(res.data);
        const first = res.data.find((p: ProviderRow) => p.live) || res.data[0];
        if (first) setProviderId(first.id);
      }
    })();
  }, [loadSettings]);

  const toggle = async () => {
    if (enabled === null) return;
    setBusy("switch");
    const res = await api("/api/ai/analytics/settings", { method: "PUT", body: JSON.stringify({ enabled: !enabled }) });
    if (res.ok) setEnabled(!!res.data?.enabled);
    else setMessage({ ok: false, text: t.failed });
    setBusy("");
  };

  const runNow = async () => {
    setConfirm(null);
    setBusy("run");
    setMessage(null);
    const res = await api("/api/ai/analytics/run-now", { method: "POST" });
    setMessage(res.ok ? { ok: true, text: t.ran(res.data) } : { ok: false, text: res.code === "email_not_configured" ? t.noMail : t.failed });
    setBusy("");
    void loadSettings();
  };

  const send = async (test: boolean) => {
    setConfirm(null);
    setBusy(test ? "test" : "company");
    setMessage(null);
    const res = await api(`/api/ai/analytics/providers/${encodeURIComponent(providerId)}/send`, { method: "POST", body: JSON.stringify({ test }) });

    if (res.ok) setMessage({ ok: true, text: test ? t.sentTest : t.sentCompany(res.data?.sent ?? 0) });
    else if (res.code === "no_recipients") setMessage({ ok: false, text: t.noContacts });
    else if (res.code === "email_not_configured") setMessage({ ok: false, text: t.noMail });
    else setMessage({ ok: false, text: t.failed });
    setBusy("");
  };

  const lastRunText = lastRun?.at
    ? `${new Date(lastRun.at).toLocaleString(lang === "de" ? "de-DE" : "en-GB")} · ${lastRun.text ?? ""}`
    : t.never;

  return (
    <div className="pa-root">
      <style>{CSS}</style>

      <header className="pa-head">
        <h2>{t.title}</h2>
        <p>{t.sub}</p>
      </header>

      <div className="pa-card">
        <div className="pa-row">
          <div>
            <h3><Mail size={15} /> <span>{t.monthly}</span></h3>
            <p className="pa-help">{t.monthlyHelp}</p>
            <p className="pa-meta">{t.lastRun}: {lastRunText}</p>
          </div>
          <div className="pa-actions">
            <button type="button" role="switch" aria-checked={!!enabled} className={`pa-switch ${enabled ? "on" : ""}`} onClick={toggle} disabled={enabled === null || busy === "switch"}>
              <span className="pa-knob" />
              <span className="pa-switch-text">{enabled ? t.on : t.off}</span>
            </button>
            <button type="button" className="pa-btn ghost" onClick={() => setConfirm("run")} disabled={busy !== ""}>
              {busy === "run" ? <Loader2 size={14} className="pa-spin" /> : <Send size={14} />} <span>{busy === "run" ? t.running : t.runNow}</span>
            </button>
          </div>
        </div>
      </div>

      <div className="pa-card">
        <div className="pa-row">
          <label className="pa-field">
            <span>{t.company}</span>
            <select value={providerId} onChange={(e) => { setProviderId(e.target.value); setMessage(null); }}>
              {providers.length === 0 && <option value="">{t.pick}</option>}
              {providers.map((p) => (
                <option key={p.id} value={p.id}>{p.name}{p.live ? "" : ` (${t.noLive})`}</option>
              ))}
            </select>
          </label>
          <div className="pa-actions">
            <button type="button" className="pa-btn ghost" onClick={() => send(true)} disabled={!providerId || busy !== ""}>
              {busy === "test" ? <Loader2 size={14} className="pa-spin" /> : <Mail size={14} />} <span>{busy === "test" ? t.sending : t.sendTest}</span>
            </button>
            <button type="button" className="pa-btn" onClick={() => setConfirm("company")} disabled={!providerId || busy !== ""}>
              {busy === "company" ? <Loader2 size={14} className="pa-spin" /> : <Send size={14} />} <span>{busy === "company" ? t.sending : t.sendCompany}</span>
            </button>
          </div>
        </div>
        {message && <div className={`pa-msg ${message.ok ? "ok" : "bad"}`} role="status">{message.text}</div>}
        <p className="pa-meta" style={{ marginTop: 10 }}>{t.mondayNote}</p>
      </div>

      <ConfirmModal
        open={confirm !== null}
        tone="info"
        icon={<Send size={19} />}
        title={confirm === "run" ? t.runTitle : t.companyTitle}
        text={confirm === "run" ? t.runConfirm : t.confirmCompany}
        confirmLabel={confirm === "run" ? t.runButton : t.companyButton}
        cancelLabel={t.cancel}
        onConfirm={() => (confirm === "run" ? void runNow() : void send(false))}
        onCancel={() => setConfirm(null)}
      />

      {providerId && <PerformanceDashboard key={providerId} providerId={providerId} lang={lang} mode="admin" getToken={getToken} />}
    </div>
  );
}

const CSS = `
.pa-root { font-family: inherit; color:#111827; max-width:1100px; }
.pa-head h2 { margin:0; font-size:26px; font-weight:800; letter-spacing:-.02em; }
.pa-head p { margin:4px 0 18px; color:#6b7280; font-size:14px; }
.pa-card { background:#fff; border:1px solid #e5e7eb; border-radius:18px; padding:20px 22px; margin-bottom:14px; box-shadow:0 1px 3px rgba(15,23,42,.04); }
.pa-row { display:flex; justify-content:space-between; gap:18px; align-items:center; flex-wrap:wrap; }
.pa-card h3 { display:flex; align-items:center; gap:7px; margin:0 0 6px; font-size:15px; font-weight:800; }
.pa-help { margin:0 0 6px; font-size:13px; color:#4b5563; line-height:1.5; max-width:620px; }
.pa-meta { margin:0; font-size:12px; color:#6b7280; }
.pa-actions { display:flex; gap:10px; align-items:center; flex-wrap:wrap; }
.pa-btn { display:inline-flex; align-items:center; gap:7px; border:1px solid #111827; background:#111827; color:#fff; border-radius:999px; padding:9px 16px; font-family:inherit; font-size:12.5px; font-weight:700; cursor:pointer; }
.pa-btn.ghost { background:#fff; color:#111827; border-color:#d1d5db; }
.pa-btn:disabled { opacity:.5; cursor:not-allowed; }
.pa-switch { display:inline-flex; align-items:center; gap:9px; border:1px solid #d1d5db; background:#f3f4f6; border-radius:999px; padding:4px 14px 4px 4px; font-family:inherit; font-weight:700; font-size:12.5px; cursor:pointer; transition:background .2s,border-color .2s; }
.pa-switch.on { background:#dcfce7; border-color:#86efac; color:#166534; }
.pa-knob { width:22px; height:22px; border-radius:50%; background:#fff; box-shadow:0 1px 3px rgba(0,0,0,.25); transition:transform .2s; }
.pa-switch.on .pa-knob { transform:translateX(0); background:#16a34a; }
.pa-field { display:grid; gap:6px; font-size:12px; font-weight:700; color:#6b7280; min-width:280px; }
.pa-field select { border:1px solid #d1d5db; border-radius:12px; padding:10px 12px; font-family:inherit; font-size:14px; color:#111827; background:#fff; }
.pa-msg { margin-top:12px; padding:10px 14px; border-radius:12px; font-size:13px; font-weight:600; }
.pa-msg.ok { background:#ecfdf5; color:#065f46; border:1px solid #a7f3d0; }
.pa-msg.bad { background:#fef2f2; color:#991b1b; border:1px solid #fecaca; }
.pa-spin { animation:pa-rot 1s linear infinite; } @keyframes pa-rot { to { transform:rotate(360deg); } }
`;
