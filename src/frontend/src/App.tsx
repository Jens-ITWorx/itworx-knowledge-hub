import { BrowserRouter } from "react-router";
import { SessionProvider } from "./auth/SessionContext";
import { useSession } from "./auth/session-context";
import { TooltipProvider } from "./components/Tooltip";
import { ErrorBoundary } from "./notifications/ErrorBoundary";
import { OfflineBanner } from "./notifications/OfflineBanner";
import { ToastProvider } from "./notifications/ToastProvider";
import { PreferencesProvider } from "./preferences/PreferencesContext";
import { AuthenticatedRoutes } from "./router/AuthenticatedRoutes";
import { LoginPage } from "./pages/LoginPage";
import { SetupPage } from "./pages/SetupPage";
import { LoadingScreen, SessionErrorScreen } from "./pages/StatusScreens";
import { QueryProvider } from "./query/QueryProvider";

export function App() {
  return (
    <BrowserRouter>
      {/* Global recoverable error boundary + notification queue (docs/adr/ADR-025-
          v2-r1-data-integrity-remediation.md, audit finding M4) — outside
          SessionProvider so even a crash while resolving the session itself still
          shows a recoverable fallback instead of a blank page. OfflineBanner is
          mounted at this same top level (V2-R3) so it is visible on every screen,
          including pre-authentication and while the session is still resolving. */}
      <ErrorBoundary label="ItWorx Knowledge Hub kon niet worden geladen">
        <OfflineBanner />
        <ToastProvider>
          {/* Icon-only controls explain themselves on hover *and* keyboard focus
              (OUX-3). One provider at the root keeps the open/close delay
              consistent everywhere, including the pre-authentication screens. */}
          <TooltipProvider>
            <SessionProvider>
              <SessionRouter />
            </SessionProvider>
          </TooltipProvider>
        </ToastProvider>
      </ErrorBoundary>
    </BrowserRouter>
  );
}

function SessionRouter() {
  const { state } = useSession();

  if (state.kind === "loading") {
    return (
      <PreferencesProvider storageScope="anonymous">
        <LoadingScreen />
      </PreferencesProvider>
    );
  }

  if (state.kind === "error") {
    return (
      <PreferencesProvider storageScope="anonymous">
        <SessionErrorScreen />
      </PreferencesProvider>
    );
  }

  if (state.session.setupRequired) {
    return (
      <PreferencesProvider storageScope="anonymous">
        <SetupPage />
      </PreferencesProvider>
    );
  }

  if (!state.session.authenticated) {
    return (
      <PreferencesProvider storageScope="anonymous">
        <LoginPage />
      </PreferencesProvider>
    );
  }

  return (
    <PreferencesProvider
      key={state.session.userId}
      storageScope={state.session.userId!}
    >
      <QueryProvider key={state.session.userId}>
        <AuthenticatedRoutes session={state.session} />
      </QueryProvider>
    </PreferencesProvider>
  );
}
