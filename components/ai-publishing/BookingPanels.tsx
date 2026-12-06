"use client";

import { Fragment, useCallback, useEffect, useMemo, useState } from "react";
import { Check, ChevronDown, ChevronLeft, ChevronRight, Loader2, Save, Search, Tag, X } from "lucide-react";
import { CONTENT_ERRORS, ERRORS, EXTRA_ERRORS, Lang, tr } from "./aiPublishingText";
import { rt, type RKey } from "./reviewText";
import type { Api } from "./DraftWorkspace";

/* eslint-disable @typescript-eslint/no-explicit-any */

const errorOf = (res: { status: number; code?: string }, lang: Lang) => {
  if (res.status === 0) return rt("c_err_network", lang);
  if (res.status === 401 || res.status === 403) return rt("c_err_session", lang);
  return tr(res.code ? CONTENT_ERRORS[res.code] || ERRORS[res.code] || EXTRA_ERRORS[res.code] : undefined, lang, rt("c_err_generic", lang));
};

// Cents shown the way a person types them ("1234,50"); the server does the real parsing and calculation.
const centsToInput = (cents?: number | null) => (cents ? (cents / 100).toFixed(2).replace(".", ",") : "");
const money = (cents: number, lang: Lang) =>
  lang === "de"
    ? `${(cents / 100).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} €`
    : `€${(cents / 100).toLocaleString("en-GB", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

const fmt = (iso: string | undefined, lang: Lang) =>
  iso ? new Date(iso).toLocaleString(lang === "de" ? "de-DE" : "en-GB", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" }) : "";

type Booking = {
  id: string; providerName?: string; contentTitle?: string; contentType?: string; createdByEmail?: string;
  date?: string; timePeriod?: string; leads?: number; targetGroup?: string; priceCents?: number; createdAt?: string;
};

/* ═════════════ admin: default prices, notification address and the bookings list ═════════════ */

const PL = {
  defaults: { de: "Standardpreise", en: "Default prices" },
  defaultsHelp: { de: "Gelten für jedes Whitepaper und Webinar ohne eigenen Preis. Einzelne Stücke können einen eigenen Preis erhalten.", en: "Used for every whitepaper and webinar that has no price of its own. A single piece can still get its own price." },
  wpBaseHelp: { de: "Fester Betrag pro gebuchtem Whitepaper", en: "Fixed amount per whitepaper booking" },
  perLeadHelp: { de: "Kommt für jeden gewünschten Lead dazu", en: "Added for every requested lead" },
  webinarHelp: { de: "Fester Betrag pro gebuchtem Webinar", en: "Fixed amount per webinar booking" },
  example: { de: "Beispiel", en: "Example" },
  exampleWp: { de: "Ein Whitepaper mit 100 Leads kostet", en: "A whitepaper with 100 leads costs" },
  exampleWebinar: { de: "Ein Webinar kostet", en: "A webinar costs" },
  notify: { de: "Benachrichtigungen", en: "Notifications" },
  notifyHelp: { de: "An diese Adresse gehen neue Buchungen und Claim-Anfragen.", en: "New bookings and claim requests are sent to this address." },
  emailSet: { de: "E-Mail aktiv", en: "Email on" },
  emailUnset: { de: "Nur im Admin-Bereich", en: "In-app only" },
  unsaved: { de: "Nicht gespeicherte Änderungen", en: "Unsaved changes" },
  discard: { de: "Verwerfen", en: "Discard" },
  bookings: { de: "Eingegangene Buchungen", en: "Received bookings" },
  total: { de: "Buchungen", en: "Bookings" },
  value: { de: "Gesamtwert", en: "Total value" },
  leadsTotal: { de: "Angefragte Leads", en: "Leads requested" },
  all: { de: "Alle", en: "All" },
  search: { de: "Titel, Firma oder E-Mail suchen", en: "Search title, company or email" },
  piece: { de: "Inhalt", en: "Content" },
  company: { de: "Unternehmen", en: "Company" },
  slot: { de: "Termin", en: "Slot" },
  leads: { de: "Leads", en: "Leads" },
  price: { de: "Preis", en: "Price" },
  booked: { de: "Gebucht am", en: "Booked on" },
  bookedBy: { de: "Gebucht von", en: "Booked by" },
  target: { de: "Zielgruppe", en: "Target group" },
  none: { de: "Keine Buchungen für diese Auswahl.", en: "No bookings match this selection." },
  showing: { de: "Zeige", en: "Showing" },
  of: { de: "von", en: "of" },
  prev: { de: "Zurück", en: "Previous" },
  next: { de: "Weiter", en: "Next" },
  refresh: { de: "Aktualisieren", en: "Refresh" },
} as const;
const pl = (key: keyof typeof PL, lang: Lang) => PL[key][lang];

const PAGE = 10;

// A forgiving read of what the admin typed, only for the live example. The server does the real, strict parsing.
const previewCents = (text: string): number | null => {
  const clean = text.trim().replace(/\s/g, "");
  if (!clean) return null;
  const comma = clean.lastIndexOf(",");
  const dot = clean.lastIndexOf(".");
  const mark = Math.max(comma, dot);
  const tail = mark >= 0 ? clean.length - mark - 1 : 0;
  const decimal = mark >= 0 && tail >= 1 && tail <= 2;
  const whole = (decimal ? clean.slice(0, mark) : clean).replace(/[.,]/g, "");
  const fraction = decimal ? clean.slice(mark + 1) : "";
  if (!/^\d+$/.test(whole) || !/^\d*$/.test(fraction)) return null;
  return Number(whole) * 100 + (fraction ? Number(fraction.padEnd(2, "0")) : 0);
};

export function PricingPanel({ lang, api, standalone = false }: { lang: Lang; api: Api; standalone?: boolean }) {
  const t = (key: RKey) => rt(key, lang);

  const [open, setOpen] = useState(standalone);
  const [loaded, setLoaded] = useState(false);
  const [form, setForm] = useState({ whitepaperBase: "", pricePerLead: "", webinarBase: "", adminEmail: "" });
  const [base, setBase] = useState(form);
  const [emailConfigured, setEmailConfigured] = useState(true);
  const [bookings, setBookings] = useState<Booking[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [info, setInfo] = useState("");

  const [typeFilter, setTypeFilter] = useState<"all" | "whitepaper" | "webinar">("all");
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const [expanded, setExpanded] = useState("");

  const load = useCallback(async () => {
    const [settings, list] = await Promise.all([api("/api/ai/settings/pricing"), api("/api/ai/bookings")]);

    if (settings.ok) {
      const next = {
        whitepaperBase: centsToInput(settings.data.whitepaperBaseCents),
        pricePerLead: centsToInput(settings.data.pricePerLeadCents),
        webinarBase: centsToInput(settings.data.webinarBaseCents),
        adminEmail: settings.data.adminEmail || "",
      };
      setForm(next);
      setBase(next);
      setEmailConfigured(!!settings.data.emailConfigured);
      setError("");
    } else {
      setError(errorOf(settings, lang));
    }

    if (list.ok) setBookings(list.data || []);
    setLoaded(true);
  }, [api, lang]);

  useEffect(() => {
    if (!open || loaded) return;
    const timer = setTimeout(() => { void load(); }, 0);
    return () => clearTimeout(timer);
  }, [open, loaded, load]);

  const dirty = JSON.stringify(form) !== JSON.stringify(base);

  const save = async () => {
    setBusy(true);
    setError("");
    setInfo("");
    const res = await api("/api/ai/settings/pricing", { method: "PUT", body: JSON.stringify(form) });
    setBusy(false);

    if (!res.ok) { setError(errorOf(res, lang)); return; }

    await load();
    setInfo(rt("es_saved", lang));
  };

  const change = (key: keyof typeof form, value: string) => { setInfo(""); setForm((f) => ({ ...f, [key]: value })); };

  const priceField = (key: "whitepaperBase" | "pricePerLead" | "webinarBase", label: RKey, help: keyof typeof PL) => (
    <div className="aip-price-field">
      <label className="aip-label">{t(label).replace(/\s*\(€\)\s*$/, "")}</label>
      <div className="aip-money">
        <span>€</span>
        <input type="text" inputMode="decimal" value={form[key]} maxLength={20} placeholder="0,00" disabled={busy}
          onChange={(e) => change(key, e.target.value)} />
      </div>
      <div className="aip-help" style={{ marginTop: 4 }}>{pl(help, lang)}</div>
    </div>
  );

  const wpBase = previewCents(form.whitepaperBase);
  const perLead = previewCents(form.pricePerLead);
  const webinar = previewCents(form.webinarBase);
  const wpExample = wpBase !== null || perLead !== null ? (wpBase ?? 0) + (perLead ?? 0) * 100 : null;

  /* bookings: summary, filters, table */
  const stats = useMemo(() => ({
    count: bookings.length,
    value: bookings.reduce((sum, b) => sum + (b.priceCents ?? 0), 0),
    leads: bookings.reduce((sum, b) => sum + (b.leads ?? 0), 0),
  }), [bookings]);

  const rows = useMemo(() => {
    const needle = query.trim().toLowerCase();

    return bookings
      .filter((b) => typeFilter === "all" || b.contentType === typeFilter)
      .filter((b) => !needle || [b.contentTitle, b.providerName, b.createdByEmail].some((v) => (v || "").toLowerCase().includes(needle)))
      .sort((a, b) => new Date(b.createdAt || 0).getTime() - new Date(a.createdAt || 0).getTime());
  }, [bookings, typeFilter, query]);

  const pages = Math.max(1, Math.ceil(rows.length / PAGE));
  const current = Math.min(page, pages);
  const visible = rows.slice((current - 1) * PAGE, current * PAGE);
  const typeLabel = (type?: string) => (type === "webinar" ? "Webinar" : "Whitepaper");
  const periodLabel = (p?: string) => t(`bk_${p}` as RKey);

  return (
    <>
      <div className="aip-card">
        <div className="aip-card-head">
          <div>
            <h3 className="aip-h3"><Tag size={16} /> <span>{t("pr_title")}</span></h3>
            <p className="aip-help">{t("pr_help")}</p>
          </div>
          {!standalone && <button className="aip-btn ghost" onClick={() => setOpen((v) => !v)}><span>{open ? t("es_close") : t("es_open")}</span></button>}
        </div>

        {open && !loaded && !error && <div className="aip-meta"><Loader2 size={13} className="aip-spin" /></div>}
        {error && <div className="aip-error-text">{error}</div>}

        {open && loaded && (
          <>
            <div className="aip-section">
              <div className="aip-section-title">{pl("defaults", lang)}</div>
              <div className="aip-help" style={{ marginBottom: 12 }}>{pl("defaultsHelp", lang)}</div>
              <div className="aip-price-grid">
                {priceField("whitepaperBase", "pr_whitepaperBase", "wpBaseHelp")}
                {priceField("pricePerLead", "pr_perLead", "perLeadHelp")}
                {priceField("webinarBase", "pr_webinarBase", "webinarHelp")}
              </div>

              {(wpExample !== null || webinar !== null) && (
                <div className="aip-example">
                  <span className="aip-detail-k" style={{ margin: 0 }}>{pl("example", lang)}</span>
                  {wpExample !== null && <span>{pl("exampleWp", lang)} <strong>{money(wpExample, lang)}</strong></span>}
                  {webinar !== null && <span>{pl("exampleWebinar", lang)} <strong>{money(webinar, lang)}</strong></span>}
                </div>
              )}
            </div>

            <div className="aip-section">
              <div className="aip-section-title" style={{ display: "flex", alignItems: "center", gap: 8 }}>
                {pl("notify", lang)}
                <span className={`aip-pill ${form.adminEmail.trim() ? "green" : "gray"}`} style={{ marginLeft: 0 }}>
                  <span>{form.adminEmail.trim() ? pl("emailSet", lang) : pl("emailUnset", lang)}</span>
                </span>
              </div>
              <div className="aip-help" style={{ marginBottom: 10 }}>{pl("notifyHelp", lang)}</div>
              <div style={{ maxWidth: 460 }}>
                <label className="aip-label">{t("pr_adminEmail")}</label>
                <input className="aip-input" style={{ width: "100%" }} type="email" inputMode="email" value={form.adminEmail} maxLength={120}
                  placeholder="name@company.com" disabled={busy} onChange={(e) => change("adminEmail", e.target.value)} />
              </div>
              {!form.adminEmail.trim() && <div className="aip-meta" style={{ marginTop: 6 }}>{t("pr_noEmail")}</div>}
              {!emailConfigured && <div className="aip-banner warn" style={{ marginTop: 8 }}><span>{t("es_notConfigured")}</span></div>}
            </div>

            <div className="aip-savebar">
              <button className="aip-btn" onClick={save} disabled={busy || !dirty}>
                {busy ? <Loader2 size={13} className="aip-spin" /> : <Save size={13} />}
                <span>{t("pr_save")}</span>
              </button>
              {dirty && !busy && (
                <>
                  <button className="aip-btn ghost" onClick={() => { setForm(base); setInfo(""); }}><span>{pl("discard", lang)}</span></button>
                  <span className="aip-pill amber" style={{ marginLeft: 0 }}><span>{pl("unsaved", lang)}</span></span>
                </>
              )}
              {info && !dirty && <span className="aip-ok-text" style={{ margin: 0 }}><Check size={13} /> <span>{info}</span></span>}
            </div>
          </>
        )}
      </div>

      {open && loaded && (
        <div className="aip-card">
          <div className="aip-card-head">
            <div>
              <h3 className="aip-h3"><span>{pl("bookings", lang)}</span></h3>
            </div>
            <button className="aip-btn ghost" onClick={() => void load()}><span>{pl("refresh", lang)}</span></button>
          </div>

          <div className="aip-stat-row" style={{ gridTemplateColumns: "repeat(3,1fr)", marginTop: 4 }}>
            <div className="aip-stat static"><span className="aip-stat-num">{stats.count}</span><span className="aip-stat-label">{pl("total", lang)}</span></div>
            <div className="aip-stat static"><span className="aip-stat-num">{money(stats.value, lang)}</span><span className="aip-stat-label">{pl("value", lang)}</span></div>
            <div className="aip-stat static"><span className="aip-stat-num">{stats.leads.toLocaleString(lang === "de" ? "de-DE" : "en-GB")}</span><span className="aip-stat-label">{pl("leadsTotal", lang)}</span></div>
          </div>

          <div className="aip-filter-bar">
            <div className="aip-search">
              <Search size={14} />
              <input value={query} placeholder={pl("search", lang)} onChange={(e) => { setQuery(e.target.value); setPage(1); }} aria-label={pl("search", lang)} />
              {query && <button onClick={() => setQuery("")} aria-label="clear"><X size={13} /></button>}
            </div>
            <div className="aip-tabs">
              {(["all", "whitepaper", "webinar"] as const).map((key) => (
                <button key={key} className={typeFilter === key ? "on" : ""} onClick={() => { setTypeFilter(key); setPage(1); }}>
                  {key === "all" ? pl("all", lang) : typeLabel(key)}
                </button>
              ))}
            </div>
          </div>

          <div className="aip-table-wrap">
            <table className="aip-table aip-claims-table">
              <thead>
                <tr>
                  <th>{pl("piece", lang)}</th>
                  <th>{pl("company", lang)}</th>
                  <th>{pl("slot", lang)}</th>
                  <th style={{ textAlign: "right" }}>{pl("leads", lang)}</th>
                  <th style={{ textAlign: "right" }}>{pl("price", lang)}</th>
                  <th>{pl("booked", lang)}</th>
                </tr>
              </thead>
              <tbody>
                {visible.length === 0 && (
                  <tr><td colSpan={6} style={{ textAlign: "center", color: "#9ca3af", padding: 28 }}>{bookings.length === 0 ? t("pr_noBookings") : pl("none", lang)}</td></tr>
                )}

                {visible.map((b) => {
                  const isOpen = expanded === b.id;

                  return (
                    <Fragment key={b.id}>
                      <tr className={isOpen ? "aip-row-open" : ""}>
                        <td style={{ maxWidth: 320 }}>
                          <button className="aip-row-toggle" onClick={() => setExpanded(isOpen ? "" : b.id)} aria-expanded={isOpen}>
                            <ChevronDown size={14} style={{ flexShrink: 0, transition: "transform .2s", transform: isOpen ? "rotate(180deg)" : "none" }} />
                            <span>
                              <strong style={{ display: "block" }}>{b.contentTitle}</strong>
                              <span className="aip-pill gray" style={{ marginLeft: 0, marginTop: 4 }}><span>{typeLabel(b.contentType)}</span></span>
                            </span>
                          </button>
                        </td>
                        <td>{b.providerName || "–"}</td>
                        <td style={{ whiteSpace: "nowrap" }}>{b.date}<div className="aip-meta">{periodLabel(b.timePeriod)}</div></td>
                        <td style={{ textAlign: "right" }}>{(b.leads ?? 0).toLocaleString(lang === "de" ? "de-DE" : "en-GB")}</td>
                        <td style={{ textAlign: "right", whiteSpace: "nowrap" }}><span className="aip-pill green" style={{ marginLeft: 0 }}><span>{money(b.priceCents ?? 0, lang)}</span></span></td>
                        <td style={{ whiteSpace: "nowrap", color: "#6b7280" }}>{fmt(b.createdAt, lang)}</td>
                      </tr>

                      {isOpen && (
                        <tr className="aip-detail-row">
                          <td colSpan={6}>
                            <div className="aip-detail-grid">
                              <div><div className="aip-detail-k">{pl("bookedBy", lang)}</div><div>{b.createdByEmail || "–"}</div></div>
                              <div><div className="aip-detail-k">{pl("slot", lang)}</div><div>{b.date} · {periodLabel(b.timePeriod)}</div></div>
                              <div><div className="aip-detail-k">{pl("price", lang)}</div><div>{money(b.priceCents ?? 0, lang)}</div></div>
                            </div>
                            {b.targetGroup && <div style={{ marginTop: 10 }}><div className="aip-detail-k">{pl("target", lang)}</div><div className="aip-detail-text">{b.targetGroup}</div></div>}
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  );
                })}
              </tbody>
            </table>
          </div>

          {rows.length > 0 && (
            <div className="aip-pager">
              <span className="aip-meta">{pl("showing", lang)} {(current - 1) * PAGE + 1}–{Math.min(current * PAGE, rows.length)} {pl("of", lang)} {rows.length}</span>
              <div className="aip-row">
                <button className="aip-btn ghost" style={{ height: 30 }} disabled={current <= 1} onClick={() => setPage(current - 1)}><ChevronLeft size={13} /><span>{pl("prev", lang)}</span></button>
                <span className="aip-meta">{current} / {pages}</span>
                <button className="aip-btn ghost" style={{ height: 30 }} disabled={current >= pages} onClick={() => setPage(current + 1)}><span>{pl("next", lang)}</span><ChevronRight size={13} /></button>
              </div>
            </div>
          )}
        </div>
      )}
    </>
  );
}

/* ═════════════ admin: the price of one piece (empty = default) ═════════════ */

export function PiecePricing(props: {
  lang: Lang; api: Api; contentId: string; type: string; pricing?: { baseCents?: number; perLeadCents?: number } | null;
}) {
  const { lang, api, contentId, type } = props;
  const t = (key: RKey) => rt(key, lang);

  const initial = { base: centsToInput(props.pricing?.baseCents), perLead: centsToInput(props.pricing?.perLeadCents) };
  const [form, setForm] = useState(initial);
  const [base, setBase] = useState(initial);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [info, setInfo] = useState("");

  useEffect(() => {
    const next = { base: centsToInput(props.pricing?.baseCents), perLead: centsToInput(props.pricing?.perLeadCents) };
    const timer = setTimeout(() => { setForm(next); setBase(next); }, 0);
    return () => clearTimeout(timer);
  }, [contentId, props.pricing?.baseCents, props.pricing?.perLeadCents]);

  if (type !== "whitepaper" && type !== "webinar") return null;

  const dirty = JSON.stringify(form) !== JSON.stringify(base);

  const save = async () => {
    setBusy(true);
    setError("");
    setInfo("");
    const res = await api(`/api/ai/content/${contentId}/pricing`, { method: "PUT", body: JSON.stringify({ base: form.base, perLead: form.perLead }) });
    setBusy(false);

    if (!res.ok) { setError(errorOf(res, lang)); return; }

    setBase(form);
    setInfo(rt("es_saved", lang));
  };

  return (
    <div className="aip-review-action" style={{ marginTop: 14 }}>
      <strong>{t("pr_pieceTitle")}</strong>
      <p className="aip-help" style={{ margin: "4px 0 8px" }}>{t("pr_pieceHelp")}</p>
      <div className="aip-row wrap" style={{ margin: 0 }}>
        <div>
          <label className="aip-label">{t("bk_basePrice")} (€)</label>
          <input className="aip-input" inputMode="decimal" placeholder={t("pr_default")} value={form.base} maxLength={20} disabled={busy}
            onChange={(e) => { setInfo(""); setForm((f) => ({ ...f, base: e.target.value })); }} />
        </div>
        {type === "whitepaper" && (
          <div>
            <label className="aip-label">{t("bk_perLead")} (€)</label>
            <input className="aip-input" inputMode="decimal" placeholder={t("pr_default")} value={form.perLead} maxLength={20} disabled={busy}
              onChange={(e) => { setInfo(""); setForm((f) => ({ ...f, perLead: e.target.value })); }} />
          </div>
        )}
        <button className="aip-btn ghost" style={{ alignSelf: "flex-end" }} onClick={save} disabled={busy || !dirty}>
          {busy ? <Loader2 size={13} className="aip-spin" /> : <Save size={13} />}
          <span>{t("pr_pieceSave")}</span>
        </button>
      </div>
      {error && <div className="aip-error-text">{error}</div>}
      {info && <div className="aip-ok-text" style={{ marginTop: 8 }}><Check size={13} /> <span>{info}</span></div>}
    </div>
  );
}

/* ═════════════ company: the Book form (company page styles) ═════════════ */

export function BookingForm(props: { lang: Lang; api: Api; contentId: string; type: string }) {
  const { lang, api, contentId, type } = props;
  const t = (key: RKey) => rt(key, lang);

  const [info, setInfo] = useState<any>(null);
  const [date, setDate] = useState("");
  const [period, setPeriod] = useState("morning");
  const [leads, setLeads] = useState("");
  const [target, setTarget] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [done, setDone] = useState(false);

  const load = useCallback(async () => {
    const res = await api(`/api/ai/company/contents/${contentId}/booking`);
    if (res.ok) setInfo(res.data);
  }, [api, contentId]);

  useEffect(() => {
    const timer = setTimeout(() => { void load(); }, 0);
    return () => clearTimeout(timer);
  }, [load]);

  if (!info) return null;

  const count = Math.max(0, parseInt(leads, 10) || 0);
  // Only a preview: the server calculates the real price when the booking is made.
  const preview = type === "whitepaper" ? info.baseCents + info.perLeadCents * count : info.baseCents;
  const today = new Date().toISOString().slice(0, 10);

  const book = async () => {
    setBusy(true);
    setError("");
    setDone(false);
    const res = await api(`/api/ai/company/contents/${contentId}/booking`, {
      method: "POST",
      body: JSON.stringify({ date, timePeriod: period, leads: count, targetGroup: target }),
    });
    setBusy(false);

    if (!res.ok) { setError(errorOf(res, lang)); return; }

    setDone(true);
    setDate("");
    setLeads("");
    setTarget("");
    await load();
  };

  return (
    <div className="cr-card">
      <h3 className="cr-h3"><Tag size={15} /> <span>{t("bk_title")}</span></h3>
      <p className="cr-help">{t("bk_help")}</p>

      {!info.priced ? (
        <div className="cr-banner gray"><span>{t("bk_notPriced")}</span></div>
      ) : (
        <>
          <label className="cr-label">{type === "webinar" ? t("bk_dateWebinar") : t("bk_dateWhitepaper")}</label>
          <div className="cr-row">
            <input className="cr-input" style={{ maxWidth: 190 }} type="date" min={today} value={date} disabled={busy} onChange={(e) => setDate(e.target.value)} />
            <select className="cr-input" style={{ maxWidth: 190 }} value={period} disabled={busy} onChange={(e) => setPeriod(e.target.value)} aria-label={t("bk_period")}>
              {(info.timePeriods as string[]).map((p) => <option key={p} value={p}>{t(`bk_${p}` as RKey)}</option>)}
            </select>
          </div>

          <label className="cr-label" style={{ marginTop: 12 }}>{t("bk_leads")}</label>
          <input className="cr-input" style={{ maxWidth: 190 }} type="number" min={1} max={100000} value={leads} disabled={busy} onChange={(e) => setLeads(e.target.value)} />

          <label className="cr-label" style={{ marginTop: 12 }}>{t("bk_target")}</label>
          <textarea className="cr-input" rows={3} maxLength={1000} value={target} disabled={busy} onChange={(e) => setTarget(e.target.value)} />

          <div className="cr-note" style={{ marginTop: 14 }}>
            <strong>{t("bk_price")}: {money(preview, lang)}</strong>
            <div className="cr-meta" style={{ margin: "4px 0 0" }}>
              {type === "whitepaper"
                ? `${t("bk_formulaWhitepaper")} (${money(info.baseCents, lang)} + ${money(info.perLeadCents, lang)} × ${count})`
                : t("bk_formulaWebinar")}
            </div>
            <div className="cr-meta" style={{ margin: "2px 0 0" }}>{t("bk_previewNote")}</div>
          </div>

          <button className="cr-btn" style={{ marginTop: 12 }} onClick={book} disabled={busy || !date || count < 1 || target.trim().length < 3}>
            {busy ? <Loader2 size={14} className="cr-spin" /> : <Check size={14} />} <span>{t("bk_book")}</span>
          </button>
        </>
      )}

      {done && <div className="cr-ok" style={{ marginTop: 10 }}><Check size={14} /> <span>{t("bk_done")}</span></div>}
      {error && <div className="cr-error" style={{ marginTop: 10 }}>{error}</div>}

      {(info.bookings || []).length > 0 && (
        <>
          <div className="cr-label" style={{ marginTop: 16 }}>{t("bk_existing")}</div>
          <ul className="cr-versions">
            {info.bookings.map((b: any) => (
              <li key={b.id}>{b.date} · {t(`bk_${b.timePeriod}` as RKey)} · {b.leads} Leads · {money(b.priceCents ?? 0, lang)} · {fmt(b.createdAt, lang)}</li>
            ))}
          </ul>
        </>
      )}
    </div>
  );
}
