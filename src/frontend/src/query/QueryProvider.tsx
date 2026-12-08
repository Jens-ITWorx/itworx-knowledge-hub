import { QueryClientProvider, type QueryClient } from "@tanstack/react-query";
import { useEffect, useState, type ReactNode } from "react";
import { createQueryClient } from "./queryClient";

export function QueryProvider({ children, client: suppliedClient }: { children: ReactNode; client?: QueryClient }) {
  const [client] = useState(() => suppliedClient ?? createQueryClient());
  useEffect(() => () => { client.clear(); }, [client]);
  return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}
