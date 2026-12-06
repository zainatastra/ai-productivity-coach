"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { CalendarCheck, Download, Eye, FileDown, Info, Lightbulb, Loader2, MousePointerClick, Sparkles, TrendingDown, TrendingUp, UserRound } from "lucide-react";
import { API_BASE_URL } from "@/services/api";

type Lang = "en" | "de";
type Mode = "company" | "admin";
type Period = "7" | "30" | "90" | "last-month";

type Kpi = { value: number; previous: number; changePercent: number | null };
export type PerformanceReport = {
  providerId: string; providerName: string; from: string; to: string; days: number;
  viewsTracked: boolean; published: boolean;
  views: Kpi; profileViews: Kpi; downloads: Kpi; leads: Kpi; bookings: Kpi;
  series: { day: string; views: number; leads: number }[];
  topPieces: { id: string; type: string; title: string; views: number; leads: number; conversionPercent: number }[];
  byType: { type: string; pieces: number; views: number; leads: number; conversionPercent: number }[];
  tips: string[];
  summary: string;
};

const TEXT = {
  en: {
    last7: "Last 7 days", last30: "Last 30 days", last90: "Last 90 days", lastMonth: "Last month",
    pdf: "Download PDF report", pdfBusy: "Preparing…", loading: "Loading your numbers…", failed: "The numbers could not be loaded. Please try again.",
    notPublished: "Your profile is not published yet, so there is nothing to measure. Once it is approved, visits, downloads and leads appear here.",
    notTracked: "Visits are not counted for MIDRANGE pages yet. Downloads, leads and bookings below are complete.",
    views: "Views", profile: "Profile visits", downloads: "Whitepaper downloads", leads: "Leads", bookings: "Bookings",
    noEarlier: "no earlier data", vs: "against the period before",
    summary: "Summary", tips: "Tips for you", perDay: "Views per day", peak: "peak", leadsDay: "Lead",
    best: "What works best", bestSub: "Leads per 100 views, by type",
    top: "Your top content", colTitle: "Title", colType: "Type", colViews: "Views", colLeads: "Leads", colRate: "Conversion",
    none: "No visits or leads in this period yet.", noneTop: "Nothing to rank yet. Share your profile link to get the first visits.",
    types: { whitepaper: "Whitepaper", webinar: "Webinar", article: "Article" } as Record<string, string>,
    unit: "views", leadUnit: "leads", period: "Period",
  },
  de: {
    last7: "Letzte 7 Tage", last30: "Letzte 30 Tage", last90: "Letzte 90 Tage", lastMonth: "Letzter Monat",
    pdf: "PDF-Bericht herunterladen", pdfBusy: "Wird erstellt…", loading: "Ihre Zahlen werden geladen…", failed: "Die Zahlen konnten nicht geladen werden. Bitte versuchen Sie es erneut.",
    notPublished: "Ihr Profil ist noch nicht veröffentlicht, daher gibt es noch nichts zu messen. Sobald es freigegeben ist, erscheinen hier Besuche, Downloads und Leads.",
    notTracked: "Besuche werden für MIDRANGE-Seiten noch nicht gezählt. Downloads, Leads und Buchungen unten sind vollständig.",
    views: "Aufrufe", profile: "Profilbesuche", downloads: "Whitepaper-Downloads", leads: "Leads", bookings: "Buchungen",
    noEarlier: "keine früheren Daten", vs: "gegenüber dem Zeitraum davor",
    summary: "Zusammenfassung", tips: "Tipps für Sie", perDay: "Aufrufe pro Tag", peak: "Spitze", leadsDay: "Lead",
    best: "Was am besten funktioniert", bestSub: "Leads pro 100 Aufrufe, nach Typ",
    top: "Ihre besten Inhalte", colTitle: "Titel", colType: "Typ", colViews: "Aufrufe", colLeads: "Leads", colRate: "Conversion",
    none: "In diesem Zeitraum gibt es noch keine Besuche oder Leads.", noneTop: "Noch nichts zu ranken. Teilen Sie Ihren Profil-Link, um die ersten Besuche zu erhalten.",
    types: { whitepaper: "Whitepaper", webinar: "Webinar", article: "Artikel" } as Record<string, string>,
    unit: "Aufrufe", leadUnit: "Leads", period: "Zeitraum",
  },
};

const nf = (n: number, lang: Lang) => n.toLocaleString(lang === "de" ? "de-DE" : "en-GB");
const dayLabel = (iso: string, lang: Lang) => {
  const d = new Date(iso + "T00:00:00");
  return d.toLocaleDateString(lang === "de" ? "de-DE" : "en-GB", { day: "2-digit", month: "2-digit" });
};

export default function PerformanceDashboard({
  providerId, lang, mode, getToken,
}: {
  providerId: string;
  lang: Lang;
  mode: Mode;
  getToken: () => Promise<string | null>;
}) {
  const t = TEXT[lang];
  const [period, setPeriod] = useState<Period>("30");
  const [report, setReport] = useState<PerformanceReport | null>(null);
  const [loading, setLoading] = useState(true);
  const [failed, setFailed] = useState(false);
  const [pdfBusy, setPdfBusy] = useState(false);

  // Callers often pass a fresh function on every render. Keeping it in a ref means it can never restart the loading.
  const tokenRef = useRef(getToken);
  useEffect(() => { tokenRef.current = getToken; });

  const url = useCallback(
    (pdf: boolean) => {
      const query = new URLSearchParams({ lang });
      if (period === "last-month") query.set("period", "last-month");
      else query.set("days", period);

      if (mode === "company") {
        query.set("providerId", providerId);
        return `${API_BASE_URL}/api/ai/company/analytics${pdf ? "/pdf" : ""}?${query}`;
      }
      return `${API_BASE_URL}/api/ai/analytics/providers/${encodeURIComponent(providerId)}${pdf ? "/pdf" : ""}?${query}`;
    },
    [lang, period, mode, providerId],
  );

  useEffect(() => {
    if (!providerId) return;
    let cancelled = false;

    (async () => {
      setLoading(true);
      setFailed(false);
      try {
        const token = await tokenRef.current();
        if (!token) throw new Error("no token");
        const res = await fetch(url(false), { cache: "no-store", headers: { Authorization: `Bearer ${token}` } });
        if (!res.ok) throw new Error(String(res.status));
        const data = (await res.json()) as PerformanceReport;
        if (!cancelled) setReport(data);
      } catch {
        if (!cancelled) { setFailed(true); setReport(null); }
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();

    return () => { cancelled = true; };
  }, [providerId, url]);

  const download = async () => {
    setPdfBusy(true);
    try {
      const token = await tokenRef.current();
      if (!token) return;
      const res = await fetch(url(true), { headers: { Authorization: `Bearer ${token}` } });
      if (!res.ok) throw new Error(String(res.status));
      const blob = await res.blob();
      const link = document.createElement("a");
      link.href = URL.createObjectURL(blob);
      link.download = `performance-report-${report?.from ?? "report"}-${report?.to ?? ""}.pdf`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(link.href), 4000);
    } catch {
      setFailed(true);
    } finally {
      setPdfBusy(false);
    }
  };

  const periods: { key: Period; label: string }[] = [
    { key: "7", label: t.last7 }, { key: "30", label: t.last30 }, { key: "90", label: t.last90 }, { key: "last-month", label: t.lastMonth },
  ];

  const kpis = report
    ? [
        { key: "views", label: t.views, kpi: report.views, icon: Eye, off: !report.viewsTracked },
        { key: "profile", label: t.profile, kpi: report.profileViews, icon: UserRound, off: !report.viewsTracked },
        { key: "downloads", label: t.downloads, kpi: report.downloads, icon: Download, off: false },
        { key: "leads", label: t.leads, kpi: report.leads, icon: MousePointerClick, off: false },
        { key: "bookings", label: t.bookings, kpi: report.bookings, icon: CalendarCheck, off: false },
      ]
    : [];

  return (
    <div className="pf-root">
      <style>{CSS}</style>

      <div className="pf-bar">
        <div className="pf-chips" role="group" aria-label={t.period}>
          {periods.map((p) => (
            <button key={p.key} type="button" className="pf-chip" aria-pressed={period === p.key} onClick={() => setPeriod(p.key)}>{p.label}</button>
          ))}
        </div>
        <button type="button" className="pf-btn" onClick={download} disabled={pdfBusy || loading || !report}>
          {pdfBusy ? <Loader2 size={14} className="pf-spin" /> : <FileDown size={14} />}
          <span>{pdfBusy ? t.pdfBusy : t.pdf}</span>
        </button>
      </div>

      {loading && (
        <div role="status" aria-label={t.loading} aria-busy="true">
          <div className="pf-sk pf-sk-line" style={{ width: 150, marginBottom: 14 }} />
          <div className="pf-kpis">
            {[0, 1, 2, 3, 4].map((i) => (
              <div key={i} className="pf-kpi">
                <div className="pf-sk pf-sk-line" style={{ width: "60%", marginBottom: 14 }} />
                <div className="pf-sk" style={{ width: "45%", height: 28, marginBottom: 10 }} />
                <div className="pf-sk pf-sk-line" style={{ width: "35%" }} />
              </div>
            ))}
          </div>
          <div className="pf-card">
            <div className="pf-sk pf-sk-line" style={{ width: 110, marginBottom: 14 }} />
            <div className="pf-sk pf-sk-line" style={{ width: "95%", marginBottom: 8 }} />
            <div className="pf-sk pf-sk-line" style={{ width: "80%" }} />
          </div>
          <div className="pf-card">
            <div className="pf-sk pf-sk-line" style={{ width: 130, marginBottom: 16 }} />
            <div className="pf-sk" style={{ width: "100%", height: 150 }} />
          </div>
          <div className="pf-two">
            <div className="pf-card"><div className="pf-sk pf-sk-line" style={{ width: 140, marginBottom: 16 }} /><div className="pf-sk" style={{ width: "100%", height: 90 }} /></div>
            <div className="pf-card"><div className="pf-sk pf-sk-line" style={{ width: 100, marginBottom: 16 }} /><div className="pf-sk" style={{ width: "100%", height: 90 }} /></div>
          </div>
        </div>
      )}
      {!loading && failed && <div className="pf-card pf-error">{t.failed}</div>}

      {!loading && report && (
        <>
          <p className="pf-range">{dayLabel(report.from, lang)} – {dayLabel(report.to, lang)} · {report.days} {lang === "de" ? "Tage" : "days"}</p>

          {!report.published ? (
            <div className="pf-card pf-note"><Info size={16} /> <span>{t.notPublished}</span></div>
          ) : (
            <>
              {!report.viewsTracked && <div className="pf-card pf-note"><Info size={16} /> <span>{t.notTracked}</span></div>}

              <div className="pf-kpis">
                {kpis.map(({ key, label, kpi, icon: Icon, off }) => (
                  <div key={key} className="pf-kpi">
                    <div className="pf-kpi-top"><span className="pf-kpi-icon"><Icon size={15} /></span><span className="pf-kpi-label">{label}</span></div>
                    <div className="pf-kpi-value">{off ? "–" : nf(kpi.value, lang)}</div>
                    {!off && <Delta kpi={kpi} lang={lang} text={t} />}
                  </div>
                ))}
              </div>

              <div className="pf-card pf-summary">
                <h3><Sparkles size={15} /> <span>{t.summary}</span></h3>
                <p>{report.summary}</p>
              </div>

              {report.viewsTracked && <Chart report={report} lang={lang} text={t} />}

              <div className="pf-two">
                <div className="pf-card">
                  <h3>{t.best}</h3>
                  <p className="pf-sub">{t.bestSub}</p>
                  {report.byType.length === 0 ? <p className="pf-empty">{t.none}</p> : <TypeBars rows={report.byType} lang={lang} text={t} />}
                </div>

                <div className="pf-card">
                  <h3><Lightbulb size={15} /> <span>{t.tips}</span></h3>
                  {report.tips.length === 0 ? <p className="pf-empty">{t.none}</p> : (
                    <ul className="pf-tips">{report.tips.map((tip, i) => <li key={i}>{tip}</li>)}</ul>
                  )}
                </div>
              </div>

              <div className="pf-card">
                <h3>{t.top}</h3>
                {report.topPieces.length === 0 ? <p className="pf-empty">{t.noneTop}</p> : (
                  <div className="pf-table-wrap">
                    <table className="pf-table">
                      <thead><tr><th>{t.colTitle}</th><th>{t.colType}</th><th className="r">{t.colViews}</th><th className="r">{t.colLeads}</th><th className="r">{t.colRate}</th></tr></thead>
                      <tbody>
                        {report.topPieces.map((p) => (
                          <tr key={p.type + p.id}>
                            <td className="title">{p.title}</td>
                            <td><span className={`pf-tag ${p.type}`}>{t.types[p.type] || p.type}</span></td>
                            <td className="r">{report.viewsTracked ? nf(p.views, lang) : "–"}</td>
                            <td className="r">{nf(p.leads, lang)}</td>
                            <td className="r">{report.viewsTracked ? `${p.conversionPercent.toLocaleString(lang === "de" ? "de-DE" : "en-GB")} %` : "–"}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>
            </>
          )}
        </>
      )}
    </div>
  );
}

function Delta({ kpi, lang, text }: { kpi: Kpi; lang: Lang; text: (typeof TEXT)["en"] }) {
  if (kpi.changePercent === null) return <div className="pf-delta flat">{text.noEarlier}</div>;
  const up = kpi.changePercent >= 0;
  const Icon = up ? TrendingUp : TrendingDown;
  return (
    <div className={`pf-delta ${up ? "up" : "down"}`} title={text.vs}>
      <Icon size={13} />
      <span>{up ? "+" : "−"}{Math.abs(kpi.changePercent).toLocaleString(lang === "de" ? "de-DE" : "en-GB")} %</span>
    </div>
  );
}

function Chart({ report, lang, text }: { report: PerformanceReport; lang: Lang; text: (typeof TEXT)["en"] }) {
  const W = 640, H = 190, L = 34, R = 8, T = 12, B = 26;
  const series = report.series;

  const geometry = useMemo(() => {
    const max = Math.max(1, ...series.map((p) => p.views));
    const nice = max <= 4 ? 4 : Math.ceil(max / 4) * 4;
    const x = (i: number) => L + (series.length <= 1 ? 0 : (i * (W - L - R)) / (series.length - 1));
    const y = (v: number) => T + (H - T - B) * (1 - v / nice);
    const line = series.map((p, i) => `${i === 0 ? "M" : "L"}${x(i).toFixed(1)},${y(p.views).toFixed(1)}`).join(" ");
    const area = `${line} L${x(series.length - 1).toFixed(1)},${(H - B).toFixed(1)} L${x(0).toFixed(1)},${(H - B).toFixed(1)} Z`;
    return { nice, x, y, line, area };
  }, [series]);

  const total = series.reduce((s, p) => s + p.views, 0);
  const marks = [0, Math.floor((series.length - 1) / 2), series.length - 1].filter((v, i, a) => a.indexOf(v) === i);

  return (
    <div className="pf-card">
      <div className="pf-chart-head"><h3>{text.perDay}</h3><span className="pf-sub">{text.peak}: {nf(Math.max(0, ...series.map((p) => p.views)), lang)}</span></div>
      {total === 0 ? <p className="pf-empty">{text.none}</p> : (
        <svg viewBox={`0 0 ${W} ${H}`} className="pf-chart" role="img" aria-label={text.perDay}>
          <defs>
            <linearGradient id="pf-fill" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="#0ea5e9" stopOpacity="0.28" /><stop offset="100%" stopColor="#0ea5e9" stopOpacity="0.02" />
            </linearGradient>
          </defs>
          {[0, 1, 2, 3, 4].map((g) => {
            const v = (geometry.nice * g) / 4;
            return (
              <g key={g}>
                <line x1={L} x2={W - R} y1={geometry.y(v)} y2={geometry.y(v)} stroke="#e5e7eb" strokeDasharray={g === 0 ? undefined : "3 4"} />
                <text x={L - 6} y={geometry.y(v) + 3.5} textAnchor="end" fontSize="10" fill="#6b7280">{nf(Math.round(v), lang)}</text>
              </g>
            );
          })}
          <path d={geometry.area} fill="url(#pf-fill)" />
          <path d={geometry.line} fill="none" stroke="#0284c7" strokeWidth="2" strokeLinejoin="round" strokeLinecap="round" />
          {series.map((p, i) => (
            <g key={p.day}>
              {p.views > 0 && series.length <= 45 && <circle cx={geometry.x(i)} cy={geometry.y(p.views)} r="2.6" fill="#0284c7" />}
              {p.leads > 0 && <circle cx={geometry.x(i)} cy={H - B - 5} r={3 + Math.min(p.leads, 4)} fill="#f59e0b" stroke="#fff" strokeWidth="1.2" />}
              <rect x={geometry.x(i) - 6} y={T} width="12" height={H - T - B} fill="transparent">
                <title>{`${dayLabel(p.day, lang)}: ${nf(p.views, lang)} ${text.unit}${p.leads ? `, ${p.leads} ${text.leadUnit}` : ""}`}</title>
              </rect>
            </g>
          ))}
          {marks.map((i) => (
            <text key={i} x={geometry.x(i)} y={H - 7} textAnchor={i === 0 ? "start" : i === series.length - 1 ? "end" : "middle"} fontSize="10" fill="#6b7280">{dayLabel(series[i].day, lang)}</text>
          ))}
        </svg>
      )}
      <div className="pf-legend"><span><i style={{ background: "#0284c7" }} /> {text.views}</span><span><i style={{ background: "#f59e0b" }} /> {text.leadsDay}</span></div>
    </div>
  );
}

function TypeBars({ rows, lang, text }: { rows: PerformanceReport["byType"]; lang: Lang; text: (typeof TEXT)["en"] }) {
  const top = Math.max(1, ...rows.map((r) => r.conversionPercent));
  return (
    <div className="pf-types">
      {rows.map((r) => (
        <div key={r.type} className="pf-type">
          <div className="pf-type-head">
            <strong>{text.types[r.type] || r.type}</strong>
            <span>{r.conversionPercent.toLocaleString(lang === "de" ? "de-DE" : "en-GB")} %</span>
          </div>
          <div className="pf-track"><div className={`pf-fill ${r.type}`} style={{ width: `${Math.max(2, (r.conversionPercent / top) * 100)}%` }} /></div>
          <div className="pf-type-sub">{nf(r.views, lang)} {text.unit} · {nf(r.leads, lang)} {text.leadUnit} · {r.pieces} {lang === "de" ? (r.pieces === 1 ? "Inhalt" : "Inhalte") : (r.pieces === 1 ? "piece" : "pieces")}</div>
        </div>
      ))}
    </div>
  );
}

const CSS = `
.pf-root { font-family: inherit; color:#111827; }
.pf-bar { display:flex; justify-content:space-between; align-items:center; gap:12px; flex-wrap:wrap; margin-bottom:10px; }
.pf-chips { display:flex; gap:8px; flex-wrap:wrap; }
.pf-chip { border:1px solid #e5e7eb; background:#fff; border-radius:999px; padding:7px 14px; font-family:inherit; font-size:12.5px; font-weight:700; color:#374151; cursor:pointer; transition:all .15s; }
.pf-chip:hover { background:#f0f9ff; border-color:#7dd3fc; }
.pf-chip[aria-pressed="true"] { background:#111827; border-color:#111827; color:#fff; }
.pf-btn { display:inline-flex; align-items:center; gap:7px; border:1px solid #111827; background:#111827; color:#fff; border-radius:999px; padding:8px 16px; font-family:inherit; font-size:12.5px; font-weight:700; cursor:pointer; }
.pf-btn:disabled { opacity:.5; cursor:not-allowed; }
.pf-range { margin:0 0 12px; font-size:12.5px; color:#6b7280; font-weight:600; }
.pf-card { background:#fff; border:1px solid #e5e7eb; border-radius:18px; padding:20px 22px; margin-bottom:14px; box-shadow:0 1px 3px rgba(15,23,42,.04); }
.pf-card h3 { display:flex; align-items:center; gap:7px; margin:0 0 10px; font-size:14px; font-weight:800; letter-spacing:-.01em; }
.pf-center { display:flex; align-items:center; gap:10px; color:#374151; }
.pf-error { color:#b91c1c; background:#fef2f2; border-color:#fecaca; }
.pf-note { display:flex; align-items:flex-start; gap:10px; background:#f0f9ff; border-color:#bae6fd; color:#0c4a6e; font-size:13.5px; line-height:1.5; }
.pf-note svg { flex-shrink:0; margin-top:2px; }
.pf-kpis { display:grid; grid-template-columns:repeat(5, minmax(0,1fr)); gap:12px; margin-bottom:14px; }
.pf-kpi { background:#fff; border:1px solid #e5e7eb; border-radius:16px; padding:14px 16px; box-shadow:0 1px 3px rgba(15,23,42,.04); }
.pf-kpi-top { display:flex; align-items:center; gap:8px; margin-bottom:8px; }
.pf-kpi-icon { display:inline-flex; width:26px; height:26px; align-items:center; justify-content:center; border-radius:8px; background:#f0f9ff; color:#0284c7; }
.pf-kpi-label { font-size:11.5px; font-weight:700; color:#6b7280; line-height:1.2; }
.pf-kpi-value { font-size:27px; font-weight:800; letter-spacing:-.02em; line-height:1.1; }
.pf-delta { display:inline-flex; align-items:center; gap:4px; margin-top:6px; font-size:11.5px; font-weight:700; }
.pf-delta.up { color:#047857; } .pf-delta.down { color:#b91c1c; } .pf-delta.flat { color:#9ca3af; font-weight:600; }
.pf-summary { background:linear-gradient(180deg,#f8fafc,#fff); }
.pf-summary p { margin:0; font-size:14.5px; line-height:1.65; color:#374151; }
.pf-chart-head { display:flex; justify-content:space-between; align-items:baseline; }
.pf-chart-head h3 { margin-bottom:6px; }
.pf-chart { width:100%; height:auto; display:block; }
.pf-legend { display:flex; gap:16px; margin-top:6px; font-size:11.5px; color:#6b7280; font-weight:600; }
.pf-legend i { display:inline-block; width:9px; height:9px; border-radius:50%; margin-right:5px; }
.pf-sub { margin:0 0 12px; font-size:12px; color:#6b7280; }
.pf-chart-head .pf-sub { margin:0; }
.pf-empty { margin:6px 0 0; font-size:13px; color:#6b7280; }
.pf-two { display:grid; grid-template-columns:1fr 1fr; gap:14px; }
.pf-tips { margin:0; padding:0; list-style:none; display:grid; gap:10px; }
.pf-tips li { position:relative; padding:10px 12px 10px 34px; background:#fffbeb; border:1px solid #fde68a; border-radius:12px; font-size:13.5px; line-height:1.5; color:#78350f; }
.pf-tips li::before { content:"✦"; position:absolute; left:12px; top:10px; color:#d97706; font-size:13px; }
.pf-types { display:grid; gap:14px; }
.pf-type-head { display:flex; justify-content:space-between; font-size:13px; margin-bottom:5px; }
.pf-track { height:9px; background:#f3f4f6; border-radius:999px; overflow:hidden; }
.pf-fill { height:100%; border-radius:999px; background:#0284c7; transition:width .5s ease; }
.pf-fill.webinar { background:#7c3aed; } .pf-fill.article { background:#0d9488; }
.pf-type-sub { margin-top:4px; font-size:11.5px; color:#6b7280; }
.pf-table-wrap { overflow-x:auto; }
.pf-table { width:100%; border-collapse:collapse; font-size:13px; }
.pf-table th { text-align:left; font-size:11px; text-transform:uppercase; letter-spacing:.05em; color:#6b7280; padding:0 10px 8px; border-bottom:1px solid #e5e7eb; }
.pf-table td { padding:10px; border-bottom:1px solid #f3f4f6; }
.pf-table th.r, .pf-table td.r { text-align:right; font-variant-numeric:tabular-nums; }
.pf-table td.title { font-weight:700; max-width:340px; }
.pf-tag { display:inline-block; padding:2px 9px; border-radius:999px; font-size:11.5px; font-weight:700; background:#e0f2fe; color:#075985; }
.pf-tag.webinar { background:#ede9fe; color:#5b21b6; } .pf-tag.article { background:#ccfbf1; color:#115e59; }
.pf-sk { border-radius:10px; background:linear-gradient(90deg,#eef0f3 25%,#f8f9fb 37%,#eef0f3 63%); background-size:400% 100%; animation:pf-shimmer 1.4s ease infinite; }
.pf-sk-line { height:12px; border-radius:999px; }
@keyframes pf-shimmer { 0% { background-position:100% 50%; } 100% { background-position:0 50%; } }
@media (prefers-reduced-motion: reduce) { .pf-sk { animation:none; } }
.pf-spin { animation:pf-rot 1s linear infinite; } @keyframes pf-rot { to { transform:rotate(360deg); } }
@media (max-width: 900px) { .pf-kpis { grid-template-columns:repeat(2, minmax(0,1fr)); } .pf-two { grid-template-columns:1fr; } }
`;
