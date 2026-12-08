import { Star } from "lucide-react";
import { useState } from "react";
import { useFavoriteControls } from "./favoriteControls";

/** Personal favourite action for one page. Available to every workspace member,
 * including Readers; it never edits the page itself (ADR-038). */
export function FavoriteToggle({ pageId }: { pageId: string }) {
  const controls = useFavoriteControls();
  const [message, setMessage] = useState<{ kind: "status" | "error"; text: string } | null>(null);
  if (!controls) return null;

  if (controls.status === "error") {
    return (
      <div className="favorite-toggle">
        <button type="button" className="button secondary" onClick={controls.retry}>
          <Star aria-hidden="true" size={15} />
          Favorieten opnieuw laden
        </button>
      </div>
    );
  }

  const active = controls.isFavorite(pageId);
  const busy = controls.pendingPageId === pageId;
  async function toggle() {
    if (!controls) return;
    setMessage(null);
    try {
      await controls.setFavorite(pageId, !active);
      setMessage({ kind: "status", text: active ? "Verwijderd uit je favorieten." : "Toegevoegd aan je favorieten." });
    } catch (caught) {
      setMessage({ kind: "error", text: caught instanceof Error ? caught.message : "Favoriet bijwerken is mislukt." });
    }
  }

  return (
    <div className="favorite-toggle">
      <button
        type="button"
        className="button secondary"
        disabled={controls.status !== "ready" || busy}
        onClick={() => { void toggle(); }}
      >
        <Star aria-hidden="true" size={15} fill={active ? "currentColor" : "none"} />
        {busy ? "Bijwerken…" : active ? "Uit favorieten verwijderen" : "Aan favorieten toevoegen"}
      </button>
      {message && (
        <span className={message.kind === "error" ? "favorite-toggle-message error" : "favorite-toggle-message"} role={message.kind === "error" ? "alert" : "status"}>
          {message.text}
        </span>
      )}
    </div>
  );
}
