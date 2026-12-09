import type { LucideIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router";
import { statusValueLabels } from "./statusLabels";

export function PageHeader({ eyebrow, title, description, actions }: { eyebrow: string; title: string; description?: string; actions?: ReactNode }) {
  return <header className="workspace-header"><div><p className="eyebrow">{eyebrow}</p><h1>{title}</h1>{description && <p className="workspace-description">{description}</p>}</div>{actions && <div className="header-actions">{actions}</div>}</header>;
}

export function StatusBadge({ value, label }: { value: string; label?: string }) {
  const tone = /unhealthy|missing|blocked|critical|failed|stopped/i.test(value) ? "critical"
    : /^(healthy|active|present|running|verified|completed)$/i.test(value) ? "positive"
    : /degraded|proposed|paused|review|medium/i.test(value) ? "warning"
      : "neutral";
  // Explicit label wins; otherwise fall back to the shared Dutch translation table
  // (statusLabels.ts) before ever showing the raw backend enum value.
  return <span className={`status-badge ${tone}`}><span className="status-indicator" aria-hidden="true" />{label ?? statusValueLabels[value] ?? value}</span>;
}

/**
 * `to` is optional on purpose (OUX-4): a KPI becomes clickable only where a route
 * genuinely answers the number it shows. A card that navigates somewhere vaguely
 * related is worse than one that does not navigate at all.
 */
export function MetricCard({ label, value, detail, icon: Icon, tone = "default", to }: { label: string; value: string | number; detail: string; icon: LucideIcon; tone?: "default" | "warning" | "critical" | "positive"; to?: string }) {
  const body = <><div className="metric-icon"><Icon aria-hidden="true" size={18} /></div><div><span className="metric-label">{label}</span><strong>{value}</strong><small>{detail}</small></div></>;
  if (to) {
    return <Link to={to} className={`metric-card ${tone} metric-card-link`}>{body}</Link>;
  }
  return <article className={`metric-card ${tone}`}>{body}</article>;
}
