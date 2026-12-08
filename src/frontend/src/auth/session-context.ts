import { createContext, useContext } from "react";
import type { SessionResponse } from "../api/types";

export type SessionState =
  | { kind: "loading" }
  | { kind: "error" }
  | { kind: "ready"; session: SessionResponse };

export type SessionContextValue = {
  state: SessionState;
  refresh: () => Promise<void>;
};

export const SessionContext = createContext<SessionContextValue | null>(null);

export function useSession(): SessionContextValue {
  const context = useContext(SessionContext);
  if (!context) {
    throw new Error("useSession must be used within a SessionProvider.");
  }
  return context;
}
