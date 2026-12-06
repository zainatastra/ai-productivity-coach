"use client";

import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { AnimatePresence, motion } from "framer-motion";
import { AlertTriangle } from "lucide-react";
import { TEXT } from "./aiPublishingText";

type Tone = "info" | "success" | "warning" | "danger";

/**
 * The same consent dialog the rest of the admin uses (blurred backdrop, rounded card, icon, two buttons),
 * instead of the browser's own alert. Escape or a click outside cancels.
 */
export type AskOptions = {
  title: string;
  text: string;
  confirmLabel: string;
  cancelLabel?: string;
  tone?: Tone;
  icon?: ReactNode;
  /** A notice only has one button (OK), like a browser alert. */
  noticeOnly?: boolean;
};

/**
 * Replaces window.confirm / window.alert: `const ok = await ask({...})` resolves true on confirm and false on cancel.
 * Render the returned `dialog` once in the component.
 */
export function useConfirm() {
  // The text stays in place after closing so it does not vanish while the dialog fades out.
  const [options, setOptions] = useState<AskOptions | null>(null);
  const [open, setOpen] = useState(false);
  const resolver = useRef<((value: boolean) => void) | null>(null);

  const finish = useCallback((value: boolean) => {
    resolver.current?.(value);
    resolver.current = null;
    setOpen(false);
  }, []);

  const ask = useCallback((next: AskOptions) => new Promise<boolean>((resolve) => {
    resolver.current?.(false);
    resolver.current = resolve;
    setOptions(next);
    setOpen(true);
  }), []);

  const shown = options;

  const dialog = (
    <ConfirmModal
      open={open}
      title={shown?.title ?? ""}
      text={shown?.text ?? ""}
      confirmLabel={shown?.confirmLabel ?? "OK"}
      cancelLabel={shown?.cancelLabel ?? "Cancel"}
      tone={shown?.tone}
      icon={shown?.icon}
      hideCancel={shown?.noticeOnly}
      onConfirm={() => finish(true)}
      onCancel={() => finish(false)}
    />
  );

  return { ask, dialog };
}

export default function ConfirmModal({
  open, title, text, confirmLabel, cancelLabel, tone = "info", icon, busy = false, hideCancel = false, onConfirm, onCancel,
}: {
  open: boolean;
  title: string;
  text: string;
  confirmLabel: string;
  cancelLabel: string;
  tone?: Tone;
  icon?: ReactNode;
  busy?: boolean;
  hideCancel?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  const confirmRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (!open) return;
    confirmRef.current?.focus();
    const onKey = (event: KeyboardEvent) => { if (event.key === "Escape" && !busy) onCancel(); };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [open, busy, onCancel]);

  return (
    <AnimatePresence>
      {open && (
        <motion.div
          className="cm-overlay"
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          onMouseDown={(e) => { if (e.target === e.currentTarget && !busy) onCancel(); }}
        >
          <style>{CSS}</style>
          <motion.div
            className="cm-modal"
            role="alertdialog"
            aria-modal="true"
            aria-labelledby="cm-title"
            aria-describedby="cm-text"
            initial={{ opacity: 0, y: 14, scale: 0.985 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 8, scale: 0.99 }}
            transition={{ duration: 0.2, ease: [0.22, 1, 0.36, 1] }}
          >
            {icon && <div className={`cm-icon ${tone}`}>{icon}</div>}
            <h3 id="cm-title" className="cm-title">{title}</h3>
            <p id="cm-text" className="cm-text">{text}</p>
            <div className="cm-actions">
              {!hideCancel && <button type="button" className="cm-cancel" onClick={onCancel} disabled={busy}>{cancelLabel}</button>}
              <button ref={confirmRef} type="button" className={`cm-submit ${tone}`} onClick={onConfirm} disabled={busy}>{confirmLabel}</button>
            </div>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}

const CSS = `
.cm-overlay { position:fixed; inset:0; z-index:200; display:flex; align-items:center; justify-content:center; padding:20px; background:rgba(15,23,42,.34); backdrop-filter:blur(10px); -webkit-backdrop-filter:blur(10px); font-family:inherit; }
.cm-modal { width:min(430px,94vw); background:#fff; border:1px solid rgba(15,23,42,.08); border-radius:24px; padding:24px; box-shadow:0 28px 90px rgba(15,23,42,.22); }
.cm-icon { width:46px; height:46px; border-radius:15px; display:flex; align-items:center; justify-content:center; margin-bottom:16px; background:#f5f7fa; border:1px solid #e8ebef; color:#111827; }
.cm-icon.success { background:#f0fdf4; border-color:#bbf7d0; color:#15803d; }
.cm-icon.info { background:#eff6ff; border-color:#bfdbfe; color:#1d4ed8; }
.cm-icon.warning { background:#fffbeb; border-color:#fde68a; color:#92400e; }
.cm-icon.danger { background:#fef2f2; border-color:#fecaca; color:#b91c1c; }
.cm-title { margin:0 0 8px; font-size:18px; line-height:1.25; font-weight:800; color:#111827; letter-spacing:-.03em; }
.cm-text { margin:0; font-size:12.5px; line-height:1.65; color:#6b7280; }
.cm-actions { display:flex; align-items:center; justify-content:flex-end; gap:9px; margin-top:22px; }
.cm-cancel, .cm-submit { min-height:40px; padding:0 16px; border-radius:999px; font-family:inherit; font-size:12px; font-weight:800; cursor:pointer; }
.cm-cancel { border:1px solid #e5e7eb; background:#fff; color:#4b5563; }
.cm-submit { border:1px solid #111827; background:#111827; color:#fff; display:inline-flex; align-items:center; justify-content:center; gap:6px; }
.cm-submit.success { background:#15803d; border-color:#15803d; }
.cm-submit.info { background:#1d4ed8; border-color:#1d4ed8; }
.cm-submit.warning { background:#92400e; border-color:#92400e; }
.cm-submit.danger { background:#b91c1c; border-color:#b91c1c; }
.cm-submit:focus-visible, .cm-cancel:focus-visible { outline:2px solid #0ea5e9; outline-offset:2px; }
.cm-submit:disabled, .cm-cancel:disabled { opacity:.48; cursor:not-allowed; }
`;

/** The "you have unsaved changes" question, in the user's language. */
export function leaveOptions(lang: "de" | "en"): AskOptions {
  return {
    title: TEXT.editLeaveTitle[lang],
    text: TEXT.editLeaveConfirm[lang],
    confirmLabel: TEXT.editLeaveButton[lang],
    cancelLabel: TEXT.editLeaveStay[lang],
    tone: "warning",
    icon: <AlertTriangle size={19} />,
  };
}
