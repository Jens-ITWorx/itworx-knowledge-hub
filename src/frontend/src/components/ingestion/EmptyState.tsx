import { Inbox } from "lucide-react";
import type { JSX } from "react";

export function EmptyState({ message = "Geen voorstellen in de wachtrij." }: { message?: string }): JSX.Element {
  return <div className="ingestion-state" role="status" aria-live="polite" aria-atomic="true"><Inbox aria-hidden="true" size={20} /><span>{message}</span></div>;
}
