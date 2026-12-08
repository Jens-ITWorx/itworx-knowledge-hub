import { useState } from "react";
import { apiGet } from "../../api/client";
import type { BacklinksResponse } from "../../api/knowledgeTypes";

export type BacklinksProps = {
  pageId: string;
  onNavigate: (pageId: string) => void;
};

type State =
  | { kind: "idle" }
  | { kind: "loading" }
  | { kind: "error" }
  | { kind: "ready"; items: BacklinksResponse["items"] };

/** "What links here" — pages whose most recently published content contains a
 * resolved internal link to this page (M3-A03). */
export function Backlinks({ pageId, onNavigate }: BacklinksProps) {
  const [state, setState] = useState<State>({ kind: "idle" });

  function handleToggle(event: React.SyntheticEvent<HTMLDetailsElement>) {
    if (!event.currentTarget.open || state.kind !== "idle") {
      return;
    }

    setState({ kind: "loading" });
    apiGet<BacklinksResponse>(`/api/v1/pages/${pageId}/backlinks`)
      .then((response) => setState({ kind: "ready", items: response.items }))
      .catch(() => setState({ kind: "error" }));
  }

  return (
    <details className="backlinks" onToggle={handleToggle}>
      <summary>Pagina&apos;s die hierheen linken</summary>

      {state.kind === "loading" && <p role="status">Wordt geladen…</p>}
      {state.kind === "error" && (
        <p role="alert" className="tree-error">
          Kon niet worden geladen.
        </p>
      )}
      {state.kind === "ready" && state.items.length === 0 && <p>Geen pagina&apos;s linken hierheen.</p>}
      {state.kind === "ready" && state.items.length > 0 && (
        <ul className="backlinks-list">
          {state.items.map((item) => (
            <li key={item.id}>
              <button type="button" className="secondary-action" onClick={() => onNavigate(item.id)}>
                {item.title}
              </button>
            </li>
          ))}
        </ul>
      )}
    </details>
  );
}
