import { useEffect, useMemo, useState } from "react";
import type { ReactNode } from "react";
import { apiGet } from "../api/client";
import type { SessionResponse } from "../api/types";
import { SessionContext, type SessionState } from "./session-context";

async function loadSession(): Promise<SessionState> {
  try {
    const session = await apiGet<SessionResponse>("/api/v1/auth/session");
    return { kind: "ready", session };
  } catch {
    return { kind: "error" };
  }
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<SessionState>({ kind: "loading" });

  useEffect(() => {
    let cancelled = false;

    // Data fetched on mount to hydrate this dedicated session/query layer; setState
    // happens after the async gap (never synchronously in the effect body), and the
    // cancellation flag guards against setting state after unmount.
    loadSession()
      .then((next) => {
        if (!cancelled) {
          setState(next);
        }
      })
      .catch(() => {
        if (!cancelled) {
          setState({ kind: "error" });
        }
      });

    return () => {
      cancelled = true;
    };
  }, []);

  const value = useMemo(
    () => ({
      state,
      refresh: async () => {
        const next = await loadSession();
        setState(next);
      }
    }),
    [state]
  );

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}
