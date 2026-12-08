import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ApiError, apiGet, apiPut, ifMatchHeader } from "../api/client";
import {
  KnowledgeTreeWidthBounds,
  PreferencesContext,
  type CatalogViewPreference,
  type DensityPreference,
  type PreferenceValues,
  type Preferences,
  type PreferencesResponse,
  type ThemePreference,
} from "./preferences-context";

const preferenceKey = (scope: string, key: string) =>
  `itworx.preferences.v1.${scope}.${key}`;

const defaultNavigationOrder = ["/", "/infrastructure", "/infrastructure/services", "/projects", "/runbooks", "/knowledge", "/activity", "/search"];
const defaultDashboardWidgetOrder = ["attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"];
const defaultLandingPages = new Set(["/", "/infrastructure", "/infrastructure/services", "/projects", "/knowledge"]);
const navigationItems = new Set(defaultNavigationOrder);
const dashboardWidgets = new Set(defaultDashboardWidgetOrder);
const preferenceStorageKeys = [
  "theme", "density", "nav-collapsed", "context-open", "navigation-order",
  "dashboard-widget-order", "dashboard-hidden-widgets", "landing-page",
  "catalog-view", "context-width", "navigation-width", "knowledge-tree-width"
];

const defaults: PreferenceValues = {
  theme: "system",
  density: "comfortable",
  primaryNavigationCollapsed: false,
  contextPanelOpen: false,
  navigationOrder: defaultNavigationOrder,
  dashboardWidgetOrder: defaultDashboardWidgetOrder,
  hiddenDashboardWidgets: [],
  defaultLandingPage: "/",
  catalogView: "list",
  contextPanelWidth: 304,
  navigationWidth: 224,
  knowledgeTreeWidth: KnowledgeTreeWidthBounds.default
};

function readStringArray(scope: string, key: string, fallback: string[], mergeMissing = false) {
  try {
    const value = JSON.parse(storageGet(preferenceKey(scope, key)) ?? "null") as unknown;
    if (!Array.isArray(value) || !value.every((item) => typeof item === "string")) return fallback;
    const unique = [...new Set(value)];
    return mergeMissing ? [...unique.filter((item) => fallback.includes(item)), ...fallback.filter((item) => !unique.includes(item))] : unique;
  } catch { return fallback; }
}

function readPreference<T extends string>(scope: string, key: string, allowed: readonly T[], fallback: T): T {
  const value = storageGet(preferenceKey(scope, key)) ?? storageGet(`itworx.${key}`);
  return value && allowed.includes(value as T) ? value as T : fallback;
}

function readBoolean(scope: string, key: string, legacyKey: string) {
  return (storageGet(preferenceKey(scope, key)) ?? storageGet(legacyKey)) === "true";
}

function readWidth(scope: string, key: string, minimum: number, maximum: number, fallback: number) {
  const raw = storageGet(preferenceKey(scope, key));
  const width = raw ? Number(raw) : NaN;
  return Number.isFinite(width) ? clamp(width, minimum, maximum) : fallback;
}

function clamp(value: number, minimum: number, maximum: number) {
  return Math.min(maximum, Math.max(minimum, Math.round(value)));
}

function readLocalPreferences(scope: string): PreferenceValues {
  return {
    theme: readPreference(scope, "theme", ["system", "light", "dark"], defaults.theme),
    density: readPreference(scope, "density", ["comfortable", "compact"], defaults.density),
    primaryNavigationCollapsed: readBoolean(scope, "nav-collapsed", "itworx.nav-collapsed"),
    contextPanelOpen: readBoolean(scope, "context-open", "itworx.context-open"),
    navigationOrder: readStringArray(scope, "navigation-order", defaults.navigationOrder, true).filter((item) => navigationItems.has(item)),
    dashboardWidgetOrder: readStringArray(scope, "dashboard-widget-order", defaults.dashboardWidgetOrder, true).filter((item) => dashboardWidgets.has(item)),
    hiddenDashboardWidgets: readStringArray(scope, "dashboard-hidden-widgets", []).filter((item) => dashboardWidgets.has(item)),
    defaultLandingPage: readLandingPage(scope),
    catalogView: readPreference(scope, "catalog-view", ["list", "grid"], defaults.catalogView),
    contextPanelWidth: readWidth(scope, "context-width", 256, 440, defaults.contextPanelWidth),
    navigationWidth: readWidth(scope, "navigation-width", 192, 320, defaults.navigationWidth),
    knowledgeTreeWidth: readWidth(scope, "knowledge-tree-width", KnowledgeTreeWidthBounds.minimum, KnowledgeTreeWidthBounds.maximum, defaults.knowledgeTreeWidth)
  };
}

function hasStoredPreferences(scope: string) {
  return preferenceStorageKeys.some((key) => storageGet(preferenceKey(scope, key)) !== null) ||
    ["itworx.theme", "itworx.density", "itworx.nav-collapsed", "itworx.context-open"].some((key) => storageGet(key) !== null);
}

function clearStoredPreferences(scope: string) {
  for (const key of preferenceStorageKeys) storageRemove(preferenceKey(scope, key));
  for (const key of ["itworx.theme", "itworx.density", "itworx.nav-collapsed", "itworx.context-open"]) storageRemove(key);
}

function storageGet(key: string): string | null {
  try { return window.localStorage.getItem(key); } catch { return null; }
}

function storageSet(key: string, value: string) {
  try { window.localStorage.setItem(key, value); } catch { /* Preferences still work when storage is blocked or full. */ }
}

function storageRemove(key: string) {
  try { window.localStorage.removeItem(key); } catch { /* The server remains the preference source of truth. */ }
}

function readLandingPage(scope: string) {
  const value = storageGet(preferenceKey(scope, "landing-page"));
  return value && defaultLandingPages.has(value) ? value : defaults.defaultLandingPage;
}

function validatePreferencesResponse(value: unknown): PreferencesResponse {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    throw new Error("De server gaf ongeldige voorkeuren terug.");
  }
  const response = value as Record<string, unknown>;
  const validStringList = (candidate: unknown, allowed: Set<string>, maximum: number): candidate is string[] =>
    Array.isArray(candidate) && candidate.length <= maximum && candidate.every((item) => typeof item === "string" && allowed.has(item)) && new Set(candidate).size === candidate.length;
  const validUpdatedAt = response.updatedAt === undefined || response.updatedAt === null ||
    (typeof response.updatedAt === "string" && Number.isFinite(Date.parse(response.updatedAt)));
  const valid = response.schemaVersion === 1 && typeof response.eTag === "string" && response.eTag.trim().length > 0 &&
    typeof response.isDefault === "boolean" && ["system", "light", "dark"].includes(String(response.theme)) &&
    ["comfortable", "compact"].includes(String(response.density)) && typeof response.primaryNavigationCollapsed === "boolean" &&
    typeof response.contextPanelOpen === "boolean" && validStringList(response.navigationOrder, navigationItems, navigationItems.size) &&
    validStringList(response.dashboardWidgetOrder, dashboardWidgets, dashboardWidgets.size) &&
    validStringList(response.hiddenDashboardWidgets, dashboardWidgets, dashboardWidgets.size) &&
    typeof response.defaultLandingPage === "string" && defaultLandingPages.has(response.defaultLandingPage) &&
    ["list", "grid"].includes(String(response.catalogView)) && Number.isInteger(response.contextPanelWidth) &&
    Number(response.contextPanelWidth) >= 256 && Number(response.contextPanelWidth) <= 440 &&
    Number.isInteger(response.navigationWidth) && Number(response.navigationWidth) >= 192 && Number(response.navigationWidth) <= 320 &&
    (response.knowledgeTreeWidth === undefined || (Number.isInteger(response.knowledgeTreeWidth) &&
      Number(response.knowledgeTreeWidth) >= KnowledgeTreeWidthBounds.minimum && Number(response.knowledgeTreeWidth) <= KnowledgeTreeWidthBounds.maximum)) &&
    validUpdatedAt;
  if (!valid) throw new Error("De server gaf voorkeuren met een onbekend schema of ongeldige waarden terug.");
  const dashboardWidgetOrder = response.dashboardWidgetOrder as string[];
  const hiddenDashboardWidgets = response.hiddenDashboardWidgets as string[];
  if (!hiddenDashboardWidgets.every((item) => dashboardWidgetOrder.includes(item))) {
    throw new Error("De server gaf verborgen widgets terug die niet in de dashboardindeling staan.");
  }
  return value as PreferencesResponse;
}

function valuesFromResponse(response: PreferencesResponse): PreferenceValues {
  return {
    theme: response.theme,
    density: response.density,
    primaryNavigationCollapsed: response.primaryNavigationCollapsed,
    contextPanelOpen: response.contextPanelOpen,
    navigationOrder: response.navigationOrder,
    dashboardWidgetOrder: response.dashboardWidgetOrder,
    hiddenDashboardWidgets: response.hiddenDashboardWidgets,
    defaultLandingPage: response.defaultLandingPage,
    catalogView: response.catalogView,
    contextPanelWidth: clamp(response.contextPanelWidth, 256, 440),
    navigationWidth: clamp(response.navigationWidth, 192, 320),
    // A server that predates this preference omits it; fall back to the default.
    knowledgeTreeWidth: clamp(response.knowledgeTreeWidth ?? KnowledgeTreeWidthBounds.default, KnowledgeTreeWidthBounds.minimum, KnowledgeTreeWidthBounds.maximum)
  };
}

function payloadFromValues(values: PreferenceValues): PreferenceValues {
  return {
    ...values,
    navigationOrder: [...values.navigationOrder],
    dashboardWidgetOrder: [...values.dashboardWidgetOrder],
    hiddenDashboardWidgets: [...values.hiddenDashboardWidgets]
  };
}

function sameValues(left: PreferenceValues, right: PreferenceValues) {
  return JSON.stringify(left) === JSON.stringify(right);
}

export function PreferencesProvider({ children, storageScope }: { children: ReactNode; storageScope: string }) {
  const authenticated = storageScope !== "anonymous";
  const [values, setValues] = useState<PreferenceValues>(() => readLocalPreferences(storageScope));
  const valuesRef = useRef(values);
  const revisionRef = useRef(0);
  const [serverReady, setServerReady] = useState(!authenticated);
  const serverReadyRef = useRef(!authenticated);
  const [syncStatus, setSyncStatus] = useState<Preferences["syncStatus"]>(authenticated ? "loading" : "local");
  const etagRef = useRef<string | null>(null);
  const serverValuesRef = useRef<PreferenceValues | null>(null);
  const conflictValuesRef = useRef<PreferenceValues | null>(null);
  const [hasConflictSnapshot, setHasConflictSnapshot] = useState(false);
  const saveInFlightRef = useRef(false);
  const queuedSaveRef = useRef(false);
  const mountedRef = useRef(true);
  const conflictRef = useRef(false);

  const commitValues = useCallback((next: PreferenceValues) => {
    valuesRef.current = next;
    setValues(next);
  }, []);

  const update = useCallback(<K extends keyof PreferenceValues>(key: K, value: PreferenceValues[K]) => {
    revisionRef.current += 1;
    const next = { ...valuesRef.current, [key]: value };
    valuesRef.current = next;
    setValues(next);
  }, []);

  const persist = useCallback(async (candidate: PreferenceValues) => {
    if (!authenticated || !serverReadyRef.current || conflictRef.current) return;
    if (saveInFlightRef.current) {
      queuedSaveRef.current = true;
      return;
    }
    let expectedETag = etagRef.current;
    if (expectedETag === null) {
      setSyncStatus("offline");
      return;
    }

    saveInFlightRef.current = true;
    queuedSaveRef.current = false;
    try {
      let nextCandidate: PreferenceValues | null = candidate;
      while (nextCandidate) {
        const candidateToSave = nextCandidate;
        nextCandidate = null;
        queuedSaveRef.current = false;
        setSyncStatus("saving");
        try {
          const payload = payloadFromValues(candidateToSave);
          const saved = validatePreferencesResponse(await apiPut<unknown>("/api/v1/me/preferences", payload, ifMatchHeader(expectedETag)));
          etagRef.current = saved.eTag;
          expectedETag = saved.eTag;
          serverValuesRef.current = valuesFromResponse(saved);
          conflictValuesRef.current = null;
          conflictRef.current = false;
          setHasConflictSnapshot(false);
          clearStoredPreferences(storageScope);
          if (mountedRef.current) setSyncStatus("synced");
        } catch (error) {
          if (error instanceof ApiError && error.status === 412) {
            conflictRef.current = true;
            if (mountedRef.current) setSyncStatus("conflict");
            try {
              const currentServer = validatePreferencesResponse(await apiGet<unknown>("/api/v1/me/preferences"));
              etagRef.current = currentServer.eTag;
              conflictValuesRef.current = valuesFromResponse(currentServer);
              setHasConflictSnapshot(true);
            } catch {
              // Keep the local edit and conflict state; retry will refresh the server again.
            }
          } else if (mountedRef.current) {
            setSyncStatus("offline");
          }
          break;
        }
        const latest = valuesRef.current;
        if (queuedSaveRef.current && serverValuesRef.current && !sameValues(latest, serverValuesRef.current)) nextCandidate = latest;
      }
    } finally {
      saveInFlightRef.current = false;
      queuedSaveRef.current = false;
    }
  }, [authenticated, storageScope]);

  const loadServerPreferences = useCallback(async (preserveOfflineEdits = false) => {
    const revisionAtStart = revisionRef.current;
    try {
      const response = validatePreferencesResponse(await apiGet<unknown>("/api/v1/me/preferences"));
      const serverValues = valuesFromResponse(response);
      const userChangedWhileLoading = revisionRef.current > revisionAtStart || (preserveOfflineEdits && revisionAtStart > 0);
      etagRef.current = response.eTag;
      serverValuesRef.current = serverValues;
      serverReadyRef.current = true;
      setServerReady(true);
      conflictValuesRef.current = null;
      setHasConflictSnapshot(false);

      if (userChangedWhileLoading) {
        setSyncStatus("synced");
        return;
      }

      if (response.isDefault && hasStoredPreferences(storageScope)) {
        const localValues = readLocalPreferences(storageScope);
        commitValues(localValues);
        if (sameValues(localValues, serverValues)) {
          clearStoredPreferences(storageScope);
          setSyncStatus("synced");
        } else {
          setSyncStatus("synced");
        }
        return;
      }

      commitValues(serverValues);
      clearStoredPreferences(storageScope);
      setSyncStatus("synced");
    } catch {
      setSyncStatus("offline");
    }
  }, [commitValues, storageScope]);

  useEffect(() => {
    mountedRef.current = true;
    // Starts an asynchronous server read; state updates happen after the request settles.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    if (authenticated) void loadServerPreferences();
    return () => { mountedRef.current = false; };
  }, [authenticated, loadServerPreferences]);

  useEffect(() => {
    if (authenticated && serverReady && syncStatus !== "offline" && syncStatus !== "conflict" && syncStatus !== "saving" && syncStatus !== "loading" && serverValuesRef.current) {
      if (sameValues(values, serverValuesRef.current)) {
        return;
      }
      const timer = window.setTimeout(() => { void persist(valuesRef.current); }, 300);
      return () => window.clearTimeout(timer);
    }
    return undefined;
  }, [authenticated, persist, serverReady, syncStatus, values]);

  useEffect(() => {
    if (authenticated && serverReady && syncStatus !== "offline") return;
    storageSet(preferenceKey(storageScope, "theme"), values.theme);
    storageSet(preferenceKey(storageScope, "density"), values.density);
    storageSet(preferenceKey(storageScope, "nav-collapsed"), String(values.primaryNavigationCollapsed));
    storageSet(preferenceKey(storageScope, "context-open"), String(values.contextPanelOpen));
    storageSet(preferenceKey(storageScope, "navigation-order"), JSON.stringify(values.navigationOrder));
    storageSet(preferenceKey(storageScope, "dashboard-widget-order"), JSON.stringify(values.dashboardWidgetOrder));
    storageSet(preferenceKey(storageScope, "dashboard-hidden-widgets"), JSON.stringify(values.hiddenDashboardWidgets));
    storageSet(preferenceKey(storageScope, "landing-page"), values.defaultLandingPage);
    storageSet(preferenceKey(storageScope, "catalog-view"), values.catalogView);
    storageSet(preferenceKey(storageScope, "context-width"), String(values.contextPanelWidth));
    storageSet(preferenceKey(storageScope, "navigation-width"), String(values.navigationWidth));
    storageSet(preferenceKey(storageScope, "knowledge-tree-width"), String(values.knowledgeTreeWidth));
  }, [authenticated, serverReady, storageScope, syncStatus, values]);

  useEffect(() => {
    const root = document.documentElement;
    function applyResolvedTheme(prefersDark: boolean) {
      const resolvedTheme = values.theme === "system" ? (prefersDark ? "dark" : "light") : values.theme;
      root.dataset.theme = resolvedTheme;
      root.style.colorScheme = resolvedTheme;
    }

    root.dataset.density = values.density;
    if (typeof window.matchMedia !== "function") {
      applyResolvedTheme(false);
      return;
    }

    const media = window.matchMedia("(prefers-color-scheme: dark)");
    applyResolvedTheme(media.matches);
    if (values.theme !== "system") return;

    function onChange(event: MediaQueryListEvent) { applyResolvedTheme(event.matches); }
    media.addEventListener("change", onChange);
    return () => media.removeEventListener("change", onChange);
  }, [values.theme, values.density]);

  const retryPreferenceSync = useCallback(() => {
    if (syncStatus === "conflict") {
      if (hasConflictSnapshot && etagRef.current) {
        conflictRef.current = false;
        setSyncStatus("synced");
        void persist(valuesRef.current);
      } else {
        setSyncStatus("loading");
        void loadServerPreferences(true);
      }
      return;
    }
    setSyncStatus("loading");
    void loadServerPreferences(true);
  }, [hasConflictSnapshot, loadServerPreferences, persist, syncStatus]);

  const reloadServerPreferences = useCallback(() => {
    if (!conflictValuesRef.current) {
      setSyncStatus("loading");
      void loadServerPreferences();
      return;
    }
    commitValues(conflictValuesRef.current);
    serverValuesRef.current = conflictValuesRef.current;
    conflictValuesRef.current = null;
    conflictRef.current = false;
    setHasConflictSnapshot(false);
    clearStoredPreferences(storageScope);
    setSyncStatus("synced");
  }, [commitValues, loadServerPreferences, storageScope]);

  const value = useMemo<Preferences>(() => ({
    ...values,
    setTheme: (theme: ThemePreference) => update("theme", theme),
    setDensity: (density: DensityPreference) => update("density", density),
    setPrimaryNavigationCollapsed: (collapsed: boolean) => update("primaryNavigationCollapsed", collapsed),
    setContextPanelOpen: (open: boolean) => update("contextPanelOpen", open),
    setNavigationOrder: (order: string[]) => update("navigationOrder", order),
    setDashboardWidgetOrder: (order: string[]) => update("dashboardWidgetOrder", order),
    setHiddenDashboardWidgets: (hidden: string[]) => update("hiddenDashboardWidgets", hidden),
    setDefaultLandingPage: (path: string) => update("defaultLandingPage", path),
    setCatalogView: (view: CatalogViewPreference) => update("catalogView", view),
    setContextPanelWidth: (width: number) => update("contextPanelWidth", clamp(width, 256, 440)),
    setNavigationWidth: (width: number) => update("navigationWidth", clamp(width, 192, 320)),
    setKnowledgeTreeWidth: (width: number) => update("knowledgeTreeWidth", clamp(width, KnowledgeTreeWidthBounds.minimum, KnowledgeTreeWidthBounds.maximum)),
    syncStatus,
    reloadServerPreferences,
    retryPreferenceSync
  }), [reloadServerPreferences, retryPreferenceSync, syncStatus, update, values]);

  return <PreferencesContext.Provider value={value}>{children}</PreferencesContext.Provider>;
}
