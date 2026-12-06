"use client";

import { useCallback } from "react";
import { API_BASE_URL } from "@/services/api";
import { AIP_CSS as CSS } from "./aipStyles";
import EmailSettingsPanel from "./EmailSettingsPanel";
import ClaimsPanel from "./ClaimsPanel";
import { PricingPanel } from "./BookingPanels";
import ImportPanel from "./ImportPanel";
import PerformanceAdminPanel from "./PerformanceAdminPanel";

export type AiSection = "email" | "claims" | "pricing" | "import" | "performance";

/**
 * One page of the AI Publishing sub-menu in the admin sidebar: email settings, claim requests,
 * prices & bookings, or CSV import. Each is the same panel that used to sit at the bottom of the
 * main AI Publishing page, now shown open on its own page.
 */
export default function AiPublishingSection({
  section, language, getToken,
}: {
  section: AiSection;
  language: "en" | "de";
  getToken: () => Promise<string | null>;
}) {
  const api = useCallback(
    async (path: string, init?: RequestInit) => {
      try {
        const token = await getToken();
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
        if (!token) return { ok: false, status: 401, data: null as any, code: "denied" };

        const res = await fetch(`${API_BASE_URL}${path}`, {
          ...init,
          cache: "no-store",
          headers: {
            Authorization: `Bearer ${token}`,
            ...(init?.body ? { "Content-Type": "application/json" } : {}),
            ...(init?.headers || {}),
          },
        });

        const data = res.status === 204 ? null : await res.json().catch(() => null);
        return { ok: res.ok, status: res.status, data, code: data?.code as string | undefined };
      } catch {
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
        return { ok: false, status: 0, data: null as any, code: "network" };
      }
    },
    [getToken]
  );

  return (
    <div className="aip-root" translate="no">
      <style>{CSS}</style>
      {section === "email" && <EmailSettingsPanel lang={language} api={api} standalone />}
      {section === "claims" && <ClaimsPanel lang={language} api={api} standalone />}
      {section === "pricing" && <PricingPanel lang={language} api={api} standalone />}
      {section === "performance" && <PerformanceAdminPanel lang={language} api={api} getToken={getToken} />}
      {section === "import" && <ImportPanel lang={language} api={api} onImported={() => undefined} standalone />}
    </div>
  );
}
