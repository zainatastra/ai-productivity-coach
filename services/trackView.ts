import { API_BASE_URL } from "@/services/api";

type Kind = "profile" | "post" | "whitepaper" | "webinar";

/**
 * Tells the API that a public profile or piece was opened, once per visitor and page per browser
 * session (a reload does not count twice). It never throws and never waits: a failed counter must
 * not be visible on the page.
 */
export function trackView(slug: string | undefined, kind: Kind, pieceId?: string | null) {
  if (typeof window === "undefined" || !slug) return;
  if (kind !== "profile" && !pieceId) return;

  const key = `view:${slug}:${kind}:${pieceId || ""}`;

  try {
    if (window.sessionStorage.getItem(key)) return;
    window.sessionStorage.setItem(key, "1");
  } catch {
    // storage blocked: count it anyway
  }

  try {
    void fetch(`${API_BASE_URL}/api/providers/${encodeURIComponent(slug)}/track`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ kind, pieceId: pieceId || null }),
      keepalive: true,
    }).catch(() => undefined);
  } catch {
    // ignore
  }
}
