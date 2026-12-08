import { createContext, useContext } from "react";

export type ThemePreference = "system" | "light" | "dark";
export type DensityPreference = "comfortable" | "compact";
/** Whether the service and project catalogs open as a scannable list or as
 * recognition-oriented cards. Browser-local, like every other preference here
 * (docs/adr/ADR-030-oux-catalog-trust-and-density.md, decision 4). */
export type CatalogViewPreference = "list" | "grid";

export const KnowledgeTreeWidthBounds = { minimum: 260, maximum: 500, default: 340 } as const;

export type PreferenceValues = {
  theme: ThemePreference;
  density: DensityPreference;
  primaryNavigationCollapsed: boolean;
  contextPanelOpen: boolean;
  navigationOrder: string[];
  dashboardWidgetOrder: string[];
  hiddenDashboardWidgets: string[];
  defaultLandingPage: string;
  catalogView: CatalogViewPreference;
  contextPanelWidth: number;
  navigationWidth: number;
  /** Desktop width of the knowledge document tree, 260–500 px (M10 L06). */
  knowledgeTreeWidth: number;
};

export type PreferencesSyncStatus = "local" | "loading" | "synced" | "saving" | "conflict" | "offline";

export type PreferencesResponse = PreferenceValues & {
  schemaVersion: 1;
  eTag: string;
  isDefault: boolean;
  updatedAt?: string | null;
};

export type Preferences = PreferenceValues & {
  setTheme: (theme: ThemePreference) => void;
  setDensity: (density: DensityPreference) => void;
  setPrimaryNavigationCollapsed: (collapsed: boolean) => void;
  setContextPanelOpen: (open: boolean) => void;
  setNavigationOrder: (order: string[]) => void;
  setDashboardWidgetOrder: (order: string[]) => void;
  setHiddenDashboardWidgets: (hidden: string[]) => void;
  setDefaultLandingPage: (path: string) => void;
  setCatalogView: (view: CatalogViewPreference) => void;
  setContextPanelWidth: (width: number) => void;
  setNavigationWidth: (width: number) => void;
  setKnowledgeTreeWidth: (width: number) => void;
  syncStatus: PreferencesSyncStatus;
  reloadServerPreferences: () => void;
  retryPreferenceSync: () => void;
};

export const PreferencesContext = createContext<Preferences | null>(null);

export function usePreferences(): Preferences {
  const value = useContext(PreferencesContext);
  if (!value) {
    throw new Error("usePreferences must be used within PreferencesProvider.");
  }
  return value;
}
