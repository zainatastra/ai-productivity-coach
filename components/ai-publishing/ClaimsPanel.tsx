"use client";

import { Fragment, useCallback, useEffect, useMemo, useState } from "react";
import { ArrowDown, ArrowUp, BadgeCheck, Check, ChevronDown, ChevronLeft, ChevronRight, Loader2, Search, X } from "lucide-react";
import { CONTENT_ERRORS, ERRORS, EXTRA_ERRORS, Lang, tr } from "./aiPublishingText";
import { rt, type RKey } from "./reviewText";
import type { Api } from "./DraftWorkspace";

type Claim = {
  id: string; companyName?: string; companyId?: string; name?: string; email?: string; position?: string; phone?: string; message?: string;
  createdAt?: string; state?: string; decidedAt?: string; decisionNote?: string;
};

type Filter = "all" | "pending" | "approved" | "rejected";

const PAGE_SIZE = 10;

// Texts for the history table (the older single-card texts stay in reviewText).
const L = {
  all: { de: "Alle", en: "All" },
  pending: { de: "Offen", en: "Pending" },
  approved: { de: "Freigegeben", en: "Approved" },
  rejected: { de: "Abgelehnt", en: "Rejected" },
  search: { de: "Firma, Name oder E-Mail suchen", en: "Search company, name or email" },
  company: { de: "Unternehmen", en: "Company" },
  claimant: { de: "Antragsteller", en: "Claimant" },
  submitted: { de: "Eingegangen", en: "Submitted" },
  status: { de: "Status", en: "Status" },
  decided: { de: "Entschieden", en: "Decided" },
  actions: { de: "Aktion", en: "Action" },
  details: { de: "Details", en: "Details" },
  message: { de: "Nachricht", en: "Message" },
  note: { de: "Begründung", en: "Reason given" },
  none: { de: "Keine Anfragen für diese Auswahl.", en: "No requests match this selection." },
  total: { de: "Gesamt", en: "Total" },
  showing: { de: "Zeige", en: "Showing" },
  of: { de: "von", en: "of" },
  reset: { de: "Filter zurücksetzen", en: "Reset filters" },
  refresh: { de: "Aktualisieren", en: "Refresh" },
  prev: { de: "Zurück", en: "Previous" },
  next: { de: "Weiter", en: "Next" },
  newest: { de: "Neueste zuerst", en: "Newest first" },
  oldest: { de: "Älteste zuerst", en: "Oldest first" },
} as const;
const l = (key: keyof typeof L, lang: Lang) => L[key][lang];

const STATE_TONE: Record<string, string> = { pending: "amber", approved: "green", rejected: "red" };

const fmt = (iso: string | undefined, lang: Lang) =>
  iso ? new Date(iso).toLocaleString(lang === "de" ? "de-DE" : "en-GB", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" }) : "";

const errorOf = (res: { status: number; code?: string }, lang: Lang) => {
  if (res.status === 0) return rt("c_err_network", lang);
  if (res.status === 401 || res.status === 403) return rt("c_err_session", lang);
  return tr(res.code ? CONTENT_ERRORS[res.code] || ERRORS[res.code] || EXTRA_ERRORS[res.code] : undefined, lang, rt("c_err_generic", lang));
};

export default function ClaimsPanel({ lang, api, standalone = false }: { lang: Lang; api: Api; standalone?: boolean }) {
  const t = (key: RKey) => rt(key, lang);

  const [open, setOpen] = useState(standalone);
  const [claims, setClaims] = useState<Claim[] | null>(null);
  const [filter, setFilter] = useState<Filter>("all");
  const [query, setQuery] = useState("");
  const [newestFirst, setNewestFirst] = useState(true);
  const [page, setPage] = useState(1);
  const [expanded, setExpanded] = useState("");
  const [rejecting, setRejecting] = useState("");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState("");
  const [error, setError] = useState("");
  const [info, setInfo] = useState("");
  const [hint, setHint] = useState(false);

  const load = useCallback(async () => {
    setBusy((b) => b || "load");
    const res = await api("/api/ai/claims?state=all");
    setBusy((b) => (b === "load" ? "" : b));
    if (res.ok) { setClaims(res.data || []); setError(""); }
    else setError(errorOf(res, lang));
  }, [api, lang]);

  useEffect(() => {
    const timer = setTimeout(() => { void load(); }, 0);
    return () => clearTimeout(timer);
  }, [load]);

  const decide = async (claim: Claim, decision: "approve" | "reject") => {
    setBusy(`${decision}-${claim.id}`);
    setError("");
    setInfo("");
    setHint(false);

    const res = await api(`/api/ai/claims/${claim.id}/decision`, { method: "POST", body: JSON.stringify({ decision, note: reason }) });
    setBusy("");

    if (!res.ok) {
      setError(errorOf(res, lang));
      if (res.code === "no_publisher_account") setHint(true);
      return;
    }

    setRejecting("");
    setReason("");
    setInfo(decision === "approve" ? t("cl_approved") : t("cl_rejected"));
    await load();
  };

  const counts = useMemo(() => {
    const all = claims ?? [];
    return {
      all: all.length,
      pending: all.filter((c) => c.state === "pending").length,
      approved: all.filter((c) => c.state === "approved").length,
      rejected: all.filter((c) => c.state === "rejected").length,
    };
  }, [claims]);

  const rows = useMemo(() => {
    const needle = query.trim().toLowerCase();

    return (claims ?? [])
      .filter((c) => filter === "all" || c.state === filter)
      .filter((c) => !needle || [c.companyName, c.name, c.email, c.position].some((v) => (v || "").toLowerCase().includes(needle)))
      .sort((a, b) => {
        const diff = new Date(a.createdAt || 0).getTime() - new Date(b.createdAt || 0).getTime();
        return newestFirst ? -diff : diff;
      });
  }, [claims, filter, query, newestFirst]);

  const pages = Math.max(1, Math.ceil(rows.length / PAGE_SIZE));
  const current = Math.min(page, pages);
  const visible = rows.slice((current - 1) * PAGE_SIZE, current * PAGE_SIZE);
  const filtered = filter !== "all" || query.trim().length > 0;

  const tabs: Filter[] = ["all", "pending", "approved", "rejected"];
  const stateLabel = (state?: string) => l((state === "approved" || state === "rejected" ? state : "pending") as "pending", lang);

  return (
    <div className="aip-card">
      <div className="aip-card-head">
        <div>
          <h3 className="aip-h3">
            <BadgeCheck size={16} /> <span>{t("cl_title")}</span>
            {counts.pending > 0 && <span className="aip-pill amber"><span>{counts.pending} {l("pending", lang).toLowerCase()}</span></span>}
          </h3>
          <p className="aip-help">{t("cl_help")}</p>
        </div>
        {!standalone && <button className="aip-btn ghost" onClick={() => setOpen((v) => !v)}><span>{open ? t("es_close") : t("es_open")}</span></button>}
      </div>

      {open && (
        <>
          <div className="aip-stat-row">
            {tabs.map((key) => (
              <button key={key} className={`aip-stat ${filter === key ? "on" : ""}`} onClick={() => { setFilter(key); setPage(1); }}>
                <span className="aip-stat-num">{counts[key]}</span>
                <span className="aip-stat-label">{key === "all" ? l("total", lang) : l(key, lang)}</span>
              </button>
            ))}
          </div>

          <div className="aip-filter-bar">
            <div className="aip-search">
              <Search size={14} />
              <input value={query} placeholder={l("search", lang)} onChange={(e) => { setQuery(e.target.value); setPage(1); }} aria-label={l("search", lang)} />
              {query && <button onClick={() => setQuery("")} aria-label="clear"><X size={13} /></button>}
            </div>
            <button className="aip-btn ghost" onClick={() => void load()} disabled={busy === "load"}>
              {busy === "load" ? <Loader2 size={13} className="aip-spin" /> : null}<span>{l("refresh", lang)}</span>
            </button>
          </div>

          {claims === null && !error && <div className="aip-meta" style={{ marginTop: 12 }}><Loader2 size={13} className="aip-spin" /></div>}

          {claims !== null && (
            <div className="aip-table-wrap">
              <table className="aip-table aip-claims-table">
                <thead>
                  <tr>
                    <th>{l("company", lang)}</th>
                    <th>{l("claimant", lang)}</th>
                    <th>
                      <button className="aip-th-sort" onClick={() => setNewestFirst((v) => !v)} title={newestFirst ? l("newest", lang) : l("oldest", lang)}>
                        {l("submitted", lang)} {newestFirst ? <ArrowDown size={11} /> : <ArrowUp size={11} />}
                      </button>
                    </th>
                    <th>{l("status", lang)}</th>
                    <th>{l("decided", lang)}</th>
                    <th style={{ textAlign: "right" }}>{l("actions", lang)}</th>
                  </tr>
                </thead>
                <tbody>
                  {visible.length === 0 && (
                    <tr><td colSpan={6} style={{ textAlign: "center", color: "#9ca3af", padding: 28 }}>{filtered ? l("none", lang) : t("cl_none")}</td></tr>
                  )}

                  {visible.map((c) => {
                    const isOpen = expanded === c.id;
                    const pending = c.state === "pending";

                    return (
                      <Fragment key={c.id}>
                        <tr className={isOpen ? "aip-row-open" : ""}>
                          <td>
                            <button className="aip-row-toggle" onClick={() => setExpanded(isOpen ? "" : c.id)} aria-expanded={isOpen}>
                              <ChevronDown size={14} style={{ transition: "transform .2s", transform: isOpen ? "rotate(180deg)" : "none" }} />
                              <strong>{c.companyName || "–"}</strong>
                            </button>
                          </td>
                          <td>
                            <div style={{ fontWeight: 600 }}>{c.name || "–"}</div>
                            <div className="aip-meta">{c.email}</div>
                          </td>
                          <td style={{ whiteSpace: "nowrap" }}>{fmt(c.createdAt, lang)}</td>
                          <td><span className={`aip-pill ${STATE_TONE[c.state || "pending"] || "gray"}`} style={{ marginLeft: 0 }}><span>{stateLabel(c.state)}</span></span></td>
                          <td style={{ whiteSpace: "nowrap", color: "#6b7280" }}>{c.decidedAt ? fmt(c.decidedAt, lang) : "–"}</td>
                          <td style={{ textAlign: "right", whiteSpace: "nowrap" }}>
                            {pending ? (
                              <>
                                <button className="aip-btn" style={{ height: 30, fontSize: 12 }} disabled={!!busy} onClick={() => decide(c, "approve")}>
                                  {busy === `approve-${c.id}` ? <Loader2 size={12} className="aip-spin" /> : <Check size={12} />}
                                  <span>{t("cl_approve")}</span>
                                </button>{" "}
                                <button className="aip-btn ghost danger-text" style={{ height: 30, fontSize: 12 }} disabled={!!busy}
                                  onClick={() => { setReason(""); setRejecting(c.id); setExpanded(c.id); }}>
                                  <span>{t("cl_reject")}</span>
                                </button>
                              </>
                            ) : (
                              <button className="aip-btn ghost" style={{ height: 30, fontSize: 12 }} onClick={() => setExpanded(isOpen ? "" : c.id)}><span>{l("details", lang)}</span></button>
                            )}
                          </td>
                        </tr>

                        {isOpen && (
                          <tr className="aip-detail-row">
                            <td colSpan={6}>
                              <div className="aip-detail-grid">
                                <div><div className="aip-detail-k">{t("cl_position")}</div><div>{c.position || "–"}</div></div>
                                <div><div className="aip-detail-k">{t("cl_phone")}</div><div>{c.phone || "–"}</div></div>
                                <div><div className="aip-detail-k">{l("submitted", lang)}</div><div>{fmt(c.createdAt, lang) || "–"}</div></div>
                                {c.decidedAt && <div><div className="aip-detail-k">{l("decided", lang)}</div><div>{fmt(c.decidedAt, lang)}</div></div>}
                              </div>
                              {c.message && <div style={{ marginTop: 10 }}><div className="aip-detail-k">{l("message", lang)}</div><div className="aip-detail-text">{c.message}</div></div>}
                              {c.decisionNote && <div style={{ marginTop: 10 }}><div className="aip-detail-k">{l("note", lang)}</div><div className="aip-detail-text">{c.decisionNote}</div></div>}

                              {pending && rejecting === c.id && (
                                <div style={{ marginTop: 12, maxWidth: 560 }}>
                                  <label className="aip-label">{t("cl_reason")}</label>
                                  <textarea className="aip-input aip-area" rows={2} maxLength={1500} value={reason} onChange={(e) => setReason(e.target.value)} />
                                  <div className="aip-row wrap" style={{ marginTop: 8 }}>
                                    <button className="aip-btn danger" disabled={!!busy || reason.trim().length < 3} onClick={() => decide(c, "reject")}>
                                      {busy === `reject-${c.id}` ? <Loader2 size={13} className="aip-spin" /> : null}
                                      <span>{t("cl_confirmReject")}</span>
                                    </button>
                                    <button className="aip-btn ghost" aria-label="cancel" onClick={() => { setRejecting(""); setReason(""); }}><X size={14} /></button>
                                  </div>
                                </div>
                              )}
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}

          {claims !== null && rows.length > 0 && (
            <div className="aip-pager">
              <span className="aip-meta">
                {l("showing", lang)} {(current - 1) * PAGE_SIZE + 1}–{Math.min(current * PAGE_SIZE, rows.length)} {l("of", lang)} {rows.length}
                {filtered && <> · <button className="aip-link" onClick={() => { setFilter("all"); setQuery(""); setPage(1); }}>{l("reset", lang)}</button></>}
              </span>
              <div className="aip-row">
                <button className="aip-btn ghost" style={{ height: 30 }} disabled={current <= 1} onClick={() => setPage(current - 1)}><ChevronLeft size={13} /><span>{l("prev", lang)}</span></button>
                <span className="aip-meta">{current} / {pages}</span>
                <button className="aip-btn ghost" style={{ height: 30 }} disabled={current >= pages} onClick={() => setPage(current + 1)}><span>{l("next", lang)}</span><ChevronRight size={13} /></button>
              </div>
            </div>
          )}

          {error && <div className="aip-error-text" style={{ marginTop: 10 }}>{error}</div>}
          {hint && <div className="aip-banner warn" style={{ marginTop: 8 }}><span>{t("cl_noAccount")}</span></div>}
          {info && <div className="aip-ok-text" style={{ marginTop: 10 }}><Check size={13} /> <span>{info}</span></div>}
        </>
      )}
    </div>
  );
}
