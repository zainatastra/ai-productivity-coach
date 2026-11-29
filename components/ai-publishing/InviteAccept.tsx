"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { useSearchParams } from "next/navigation";
import { getAuth, onAuthStateChanged, signInWithEmailAndPassword, signOut, type User } from "firebase/auth";
import { Check, Loader2 } from "lucide-react";
import { publisherApp } from "@/services/firebase";
import { API_BASE_URL } from "@/services/api";
import { CONTENT_ERRORS, ERRORS, EXTRA_ERRORS, Lang, tr } from "./aiPublishingText";
import { rt, type RKey } from "./reviewText";


type Preview = { valid: boolean; email?: string; providerName?: string; accountExists?: boolean; accountKind?: "none" | "publisher" | "user" | "admin" | "disabled" };

function InviteContent() {
  const params = useSearchParams();
  const token = params.get("token") || "";
  const auth = getAuth(publisherApp);

  const [lang, setLang] = useState<Lang>("de");
  const t = (key: RKey) => rt(key, lang);

  const [preview, setPreview] = useState<Preview | null>(null);
  const [user, setUser] = useState<User | null | undefined>(undefined);
  const [name, setName] = useState("");
  const [password, setPassword] = useState("");
  const [password2, setPassword2] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [done, setDone] = useState<null | "created" | "accepted">(null);
  const [signingIn, setSigningIn] = useState(false);
  const [existingPassword, setExistingPassword] = useState("");
  // Where a MIDRANGE contact goes after accepting: the preview of their page on the MIDRANGE site (when it is switched on).
  const [previewUrl, setPreviewUrl] = useState("");
  // The role of the signed-in account (from its token): undefined while it is being read.
  const [role, setRole] = useState<string | undefined>(undefined);

  useEffect(() => onAuthStateChanged(auth, (u) => setUser(u)), [auth]);

  useEffect(() => {
    let cancelled = false;

    const timer = setTimeout(async () => {
      if (!user) { if (!cancelled) setRole(undefined); return; }

      try {
        const result = await user.getIdTokenResult();
        // A regular account stays "user" here even if it carries the company flag: the flag only counts while it
        // still has an active membership, so accepting always goes through the server's own check.
        if (!cancelled) setRole(String(result.claims.role || "user"));
      } catch {
        if (!cancelled) setRole("user");
      }
    }, 0);

    return () => { cancelled = true; clearTimeout(timer); };
  }, [user]);

  useEffect(() => {
    let cancelled = false;

    const timer = setTimeout(async () => {
      try {
        const res = await fetch(`${API_BASE_URL}/api/ai/invitations/preview?token=${encodeURIComponent(token)}`, { cache: "no-store" });
        const data = await res.json().catch(() => ({ valid: false }));
        if (!cancelled) setPreview(res.ok ? data : { valid: false });
      } catch {
        if (!cancelled) setPreview({ valid: false });
      }
    }, 0);

    return () => { cancelled = true; clearTimeout(timer); };
  }, [token]);

  const errorText = useCallback((code?: string) => {
    if (code === "weak_password") return rt("i_err_weak", lang);
    if (code === "account_exists") return rt("i_err_exists", lang);
    if (code === "too_many_attempts") return rt("i_err_many", lang);
    if (code === "wrong_account") return rt("i_wrongAccount", lang);
    return tr(code ? CONTENT_ERRORS[code] || ERRORS[code] || EXTRA_ERRORS[code] : undefined, lang, rt("c_err_generic", lang));
  }, [lang]);

  const createAccount = async (e: React.FormEvent) => {
    e.preventDefault();
    if (busy) return;

    setError("");
    if (password !== password2) { setError(t("i_pwMismatch")); return; }

    setBusy(true);
    try {
      const res = await fetch(`${API_BASE_URL}/api/ai/invitations/accept-new`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ token, password, fullName: name }),
      });
      const data = await res.json().catch(() => null);

      if (!res.ok) { setError(errorText(data?.code)); return; }
      setDone("created");

      // Sign the new person in right away, so there is no separate login step that can go wrong.
      setSigningIn(true);
      try {
        const signedIn = await signInWithEmailAndPassword(auth, preview?.email || data?.email, password);
        const idToken = await signedIn.user.getIdToken(true);   // fresh token: it carries the new role
        const access = await fetch(`${API_BASE_URL}/api/auth/access`, { headers: { Authorization: `Bearer ${idToken}` }, cache: "no-store" });
        const info = access.ok ? await access.json().catch(() => null) : null;

        if (info?.authenticated && info.role === "publisher" && info.status === "active") {
          window.location.assign(data?.previewUrl || "/publisher/ai-review");
          return;
        }
      } catch {
        // fall through: the person can still sign in by hand
      }
      setSigningIn(false);
    } catch {
      setError(t("c_err_network"));
    } finally {
      setBusy(false);
    }
  };

  // After accepting, a MIDRANGE contact is taken to the preview of their page; the button stays as a fallback.
  const goAfterAccept = (url?: string) => {
    setDone("accepted");
    if (!url) return;

    setPreviewUrl(url);
    setTimeout(() => window.location.assign(url), 1500);
  };

  const acceptExisting = async () => {
    if (!user || busy) return;

    setBusy(true);
    setError("");
    try {
      const idToken = await user.getIdToken();
      const res = await fetch(`${API_BASE_URL}/api/ai/company/invitations/accept`, {
        method: "POST",
        headers: { "Content-Type": "application/json", Authorization: `Bearer ${idToken}` },
        body: JSON.stringify({ token }),
      });
      const data = await res.json().catch(() => null);

      if (!res.ok) { setError(res.status === 401 || res.status === 403 ? t("c_err_session") : errorText(data?.code)); return; }
      goAfterAccept(data?.previewUrl);
    } catch {
      setError(t("c_err_network"));
    } finally {
      setBusy(false);
    }
  };

  // An existing account signs in right here (the company login refuses regular accounts).
  const signInExisting = async (e: React.FormEvent) => {
    e.preventDefault();
    if (busy || !preview?.email) return;

    setBusy(true);
    setError("");
    try {
      await signInWithEmailAndPassword(auth, preview.email, existingPassword);
      setExistingPassword("");
    } catch {
      setError(t("i_err_signin"));
    } finally {
      setBusy(false);
    }
  };

  // A regular account also gets company access (same login), on the owner's explicit confirmation.
  const convertAndAccept = async () => {
    if (!user || busy) return;

    setBusy(true);
    setError("");
    try {
      const idToken = await user.getIdToken();
      const res = await fetch(`${API_BASE_URL}/api/ai/invitations/upgrade`, {
        method: "POST",
        headers: { "Content-Type": "application/json", Authorization: `Bearer ${idToken}` },
        body: JSON.stringify({ token, confirm: true }),
      });
      const data = await res.json().catch(() => null);

      if (!res.ok) { setError(res.status === 401 ? t("c_err_session") : errorText(data?.code)); return; }

      await user.getIdToken(true);   // fresh token: it carries the new company flag
      goAfterAccept(data?.previewUrl);
    } catch {
      setError(t("c_err_network"));
    } finally {
      setBusy(false);
    }
  };

  const loginHref = `/publisher/login?next=${encodeURIComponent(`/publisher/invite?token=${token}`)}`;

  return (
    <div className="iv-root">
      <style>{CSS}</style>
      <div className="iv-card">
        <div className="iv-top">
          <h1 className="iv-h1">{t("i_title")}</h1>
          <div className="iv-lang" role="group" aria-label="Language">
            <button className={lang === "de" ? "on" : ""} onClick={() => setLang("de")}>DE</button>
            <button className={lang === "en" ? "on" : ""} onClick={() => setLang("en")}>EN</button>
          </div>
        </div>

        {preview === null && <div className="iv-row"><Loader2 size={16} className="iv-spin" /> <span>{t("c_loading")}</span></div>}

        {preview && !preview.valid && <p className="iv-error">{t("i_invalid")}</p>}

        {preview?.valid && !done && (
          <>
            <p className="iv-lead">{t("i_for")} <strong>{preview.providerName}</strong>.</p>

            {!preview.accountExists ? (
              <form onSubmit={createAccount}>
                <label className="iv-label">{t("i_email")}</label>
                <input className="iv-input" value={preview.email} readOnly />

                <label className="iv-label">{t("i_name")}</label>
                <input className="iv-input" value={name} maxLength={100} autoComplete="name" onChange={(e) => setName(e.target.value)} />

                <label className="iv-label">{t("i_password")}</label>
                <input className="iv-input" type="password" value={password} autoComplete="new-password" onChange={(e) => setPassword(e.target.value)} />
                <div className="iv-hint">{t("i_pwHint")}</div>

                <label className="iv-label">{t("i_password2")}</label>
                <input className="iv-input" type="password" value={password2} autoComplete="new-password" onChange={(e) => setPassword2(e.target.value)} />

                {error && <p className="iv-error">{error}</p>}

                <button className="iv-btn" type="submit" disabled={busy || password.length < 10 || !password2}>
                  {busy ? <Loader2 size={14} className="iv-spin" /> : null}
                  <span>{busy ? t("i_creating") : t("i_create")}</span>
                </button>
              </form>
            ) : (
              <>
                <p className="iv-hint" style={{ fontSize: 13.5 }}>{t("i_existing")}</p>
                {preview.accountKind === "admin" ? (
                  <p className="iv-error">{t("i_adminAccount")}</p>
                ) : preview.accountKind === "disabled" ? (
                  <p className="iv-error">{t("i_disabledAccount")}</p>
                ) : user && !sameEmail(user.email, preview.email) ? (
                  <>
                    {/* Somebody else is signed in on this browser: accepting would be refused, so offer a way out instead. */}
                    <p className="iv-error">{rt("i_wrongAccountMsg", lang, { email: preview.email || "", current: user.email || "" })}</p>
                    <button className="iv-btn" onClick={() => { setError(""); void signOut(auth); }}>
                      <span>{t("i_switchAccount")}</span>
                    </button>
                  </>
                ) : user && role === undefined ? (
                  <div className="iv-row"><Loader2 size={16} className="iv-spin" /> <span>{t("c_loading")}</span></div>
                ) : user && role === "admin" ? (
                  <>
                    <p className="iv-error">{t("i_adminAccount")}</p>
                    <button className="iv-btn" onClick={() => { setError(""); void signOut(auth); }}><span>{t("i_switchAccount")}</span></button>
                  </>
                ) : user && role !== "publisher" ? (
                  <>
                    {/* A regular user account: the same login can be given company access too. */}
                    <p className="iv-hint" style={{ fontSize: 13.5 }}><strong>{t("i_convertTitle")}</strong></p>
                    <p className="iv-hint" style={{ fontSize: 13.5 }}>{t("i_convertHelp")}</p>
                    <p className="iv-hint">{t("i_signedAs")} <strong>{user.email}</strong></p>
                    {error && <p className="iv-error">{error}</p>}
                    <button className="iv-btn" disabled={busy} onClick={convertAndAccept}>
                      {busy ? <Loader2 size={14} className="iv-spin" /> : null} <span>{t("i_convertBtn")}</span>
                    </button>
                  </>
                ) : user ? (
                  <>
                    <p className="iv-hint">{t("i_signedAs")} <strong>{user.email}</strong></p>
                    {error && <p className="iv-error">{error}</p>}
                    <button className="iv-btn" disabled={busy} onClick={acceptExisting}>
                      {busy ? <Loader2 size={14} className="iv-spin" /> : null} <span>{t("i_acceptExisting")}</span>
                    </button>
                  </>
                ) : (
                  <form onSubmit={signInExisting}>
                    <label className="iv-label">{t("i_email")}</label>
                    <input className="iv-input" value={preview.email} readOnly />

                    <label className="iv-label">{t("i_passwordLogin")}</label>
                    <input className="iv-input" type="password" value={existingPassword} autoComplete="current-password" onChange={(e) => setExistingPassword(e.target.value)} />

                    {error && <p className="iv-error">{error}</p>}

                    <button className="iv-btn" type="submit" disabled={busy || !existingPassword}>
                      {busy ? <Loader2 size={14} className="iv-spin" /> : null} <span>{t("i_signIn")}</span>
                    </button>
                    {preview.accountKind === "publisher" && (
                      <a className="iv-hint" style={{ display: "block", textAlign: "center", marginTop: 12 }} href={loginHref}>{t("i_forgot")}</a>
                    )}
                  </form>
                )}
              </>
            )}
          </>
        )}

        {done === "created" && (
          <>
            <p className="iv-ok"><Check size={16} /> <span>{t("i_done")}</span></p>
            {signingIn ? (
              <div className="iv-row"><Loader2 size={16} className="iv-spin" /> <span>{t("i_signingIn")}</span></div>
            ) : (
              <>
                <p className="iv-hint" style={{ fontSize: 13.5 }}>{t("i_doneHelp")}</p>
                <a className="iv-btn" href="/publisher/login?next=/publisher/ai-review"><span>{t("i_goLogin")}</span></a>
              </>
            )}
          </>
        )}

        {done === "accepted" && (
          <>
            <p className="iv-ok"><Check size={16} /> <span>{t("i_accepted")}</span></p>
            {previewUrl && (
              <>
                <p className="iv-hint" style={{ fontSize: 13.5 }}>{t("pv_help")}</p>
                <a className="iv-btn" href={previewUrl}><span>{t("pv_open")}</span></a>
                <div style={{ height: 10 }} />
              </>
            )}
            <a className={previewUrl ? "iv-hint" : "iv-btn"} style={previewUrl ? { display: "block", textAlign: "center" } : undefined} href="/publisher/ai-review"><span>{t("i_openReview")}</span></a>
          </>
        )}
      </div>
    </div>
  );
}

const sameEmail = (a?: string | null, b?: string | null) =>
  !!a && !!b && a.trim().toLowerCase() === b.trim().toLowerCase();

export default function InviteAccept() {
  return (
    <Suspense fallback={null}>
      <InviteContent />
    </Suspense>
  );
}

const CSS = `
.iv-root { min-height:100vh; display:flex; align-items:center; justify-content:center; background:#f7f8fa; padding:24px 16px; font-family:"Plus Jakarta Sans",system-ui,sans-serif; }
.iv-card { width:100%; max-width:440px; background:#fff; border:1px solid #e5e7eb; border-radius:20px; padding:30px; box-shadow:0 10px 40px rgba(15,23,42,.08); }
.iv-top { display:flex; justify-content:space-between; align-items:center; margin-bottom:14px; }
.iv-h1 { font-size:22px; font-weight:800; letter-spacing:-.02em; margin:0; color:#111827; }
.iv-lang { display:inline-flex; background:#f3f4f6; border-radius:999px; padding:3px; }
.iv-lang button { border:0; background:transparent; padding:5px 11px; border-radius:999px; font-size:12px; font-weight:800; color:#6b7280; cursor:pointer; font-family:inherit; }
.iv-lang button.on { background:#fff; color:#111827; box-shadow:0 1px 3px rgba(0,0,0,.12); }
.iv-lead { font-size:14.5px; color:#374151; line-height:1.55; margin:0 0 16px; }
.iv-label { display:block; font-size:11px; font-weight:800; letter-spacing:.05em; text-transform:uppercase; color:#6b7280; margin:14px 0 6px; }
.iv-input { width:100%; box-sizing:border-box; height:44px; padding:0 14px; border:1.5px solid #e5e7eb; border-radius:12px; font-family:inherit; font-size:14px; background:#fff; color:#111827; }
.iv-input[readonly] { background:#f9fafb; color:#6b7280; }
.iv-input:focus { outline:none; border-color:#78d2f5; box-shadow:0 0 0 3px rgba(120,210,245,.22); }
.iv-hint { font-size:12px; color:#9ca3af; margin-top:5px; }
.iv-error { color:#dc2626; font-size:13px; font-weight:700; margin:14px 0 0; }
.iv-ok { display:flex; align-items:center; gap:8px; color:#059669; font-weight:800; font-size:15px; margin:6px 0; }
.iv-btn { margin-top:18px; width:100%; height:46px; display:inline-flex; align-items:center; justify-content:center; gap:8px; border-radius:999px; border:0; background:#111; color:#fff; font-family:inherit; font-size:14px; font-weight:800; cursor:pointer; text-decoration:none; }
.iv-btn:disabled { opacity:.45; cursor:not-allowed; }
.iv-row { display:flex; align-items:center; gap:8px; color:#6b7280; font-size:14px; }
.iv-spin { animation:ivspin 1s linear infinite; } @keyframes ivspin { to { transform:rotate(360deg); } }
`;
