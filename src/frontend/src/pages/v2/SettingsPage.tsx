import { DndContext, closestCenter, KeyboardSensor, PointerSensor, useSensor, useSensors, type DragEndEvent } from "@dnd-kit/core";
import { arrayMove, SortableContext, sortableKeyboardCoordinates, useSortable, verticalListSortingStrategy } from "@dnd-kit/sortable";
import { ArrowDown, ArrowUp, Check, ChevronsDown, ChevronsUp, Contrast, Gauge, GripVertical, LayoutDashboard, LayoutPanelLeft, Moon, RotateCcw, Rows3, Sun } from "lucide-react";
import type { CSSProperties } from "react";
import { PageHeader } from "../../components/ProductPrimitives";
import { ExternalLoginSection } from "./ExternalLoginSection";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { usePreferences, type DensityPreference, type ThemePreference } from "../../preferences/preferences-context";

const themes: { value: ThemePreference; label: string; icon: typeof Sun }[] = [{ value: "system", label: "Systeem", icon: Contrast }, { value: "light", label: "Licht", icon: Sun }, { value: "dark", label: "Donker", icon: Moon }];
const densities: { value: DensityPreference; label: string; description: string }[] = [{ value: "comfortable", label: "Comfortabel", description: "Meer ruimte voor lezen en focus." }, { value: "compact", label: "Compact", description: "Meer operationele data in beeld." }];
const navigationLabels: Record<string, string> = { "/": "Home", "/infrastructure": "Infrastructuur", "/infrastructure/services": "Services", "/projects": "Projecten", "/runbooks": "Runbooks", "/knowledge": "Kennisbank", "/activity": "Activiteit", "/search": "Zoeken" };
const widgetLabels: Record<string, string> = { server: "Unraid-overzicht", attention: "Operationele signalen", projects: "Projecten", activity: "Recente wijzigingen", runbooks: "Belangrijke runbooks", favorites: "Favoriete services", "quick-actions": "Dagelijkse acties" };
const landingPages = [{ value: "/", label: "Home" }, { value: "/infrastructure", label: "Infrastructuur" }, { value: "/infrastructure/services", label: "Services" }, { value: "/projects", label: "Projecten" }, { value: "/knowledge", label: "Kennisbank" }];
const defaultNavigationOrder = ["/", "/infrastructure", "/infrastructure/services", "/projects", "/runbooks", "/knowledge", "/activity", "/search"];
const defaultDashboardWidgetOrder = ["attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"];

function move(order: string[], id: string, offset: number) {
  const index = order.indexOf(id); const target = index + offset;
  if (index < 0 || target < 0 || target >= order.length) return order;
  const next = [...order]; [next[index], next[target]] = [next[target]!, next[index]!]; return next;
}

export default function SettingsPage() {
  useDocumentTitle("Instellingen");
  const preferences = usePreferences();
  return <main id="main-content" tabIndex={-1} className="workspace-page settings-page">
    <PageHeader eyebrow="Personalisatie" title="Instellingen" description="Pas de werkruimte aan zonder code- of configuratiewijzigingen." />
    <div className="preference-sync-status" role="status" aria-live="polite">
      <p>{syncStatusMessage(preferences.syncStatus)}</p>
      {preferences.syncStatus === "conflict" && <div>
        <button type="button" onClick={preferences.reloadServerPreferences}>Servervoorkeuren laden</button>
        <button type="button" onClick={preferences.retryPreferenceSync}>Lokale voorkeuren behouden en opnieuw proberen</button>
      </div>}
      {preferences.syncStatus === "offline" && <button type="button" onClick={preferences.retryPreferenceSync}>Opnieuw verbinden</button>}
    </div>
    <section className="settings-section"><div className="settings-copy"><Sun size={19} /><div><h2>Weergave</h2><p>Kies een thema of volg het besturingssysteem.</p></div></div><div className="option-grid">{themes.map((theme) => <button key={theme.value} type="button" className={preferences.theme === theme.value ? "option-card selected" : "option-card"} onClick={() => preferences.setTheme(theme.value)}><theme.icon size={20} /><strong>{theme.label}</strong>{preferences.theme === theme.value && <Check className="option-check" size={16} />}</button>)}</div></section>
    <section className="settings-section"><div className="settings-copy"><Rows3 size={19} /><div><h2>Datadichtheid</h2><p>Stem cards, tabellen en lijsten af op je werkstijl.</p></div></div><div className="option-grid density-options">{densities.map((density) => <button key={density.value} type="button" className={preferences.density === density.value ? "option-card selected" : "option-card"} onClick={() => preferences.setDensity(density.value)}><LayoutPanelLeft size={20} /><span><strong>{density.label}</strong><small>{density.description}</small></span>{preferences.density === density.value && <Check className="option-check" size={16} />}</button>)}</div><button type="button" className="settings-reset" onClick={() => preferences.setDensity("comfortable")}><RotateCcw size={15} />Dichtheid herstellen</button></section>
    <section className="settings-section"><div className="settings-copy"><LayoutPanelLeft size={19} /><div><h2>Werkruimtepanelen</h2><p>Deze voorkeuren worden met je account gesynchroniseerd.</p></div></div><div className="settings-toggles"><label><span><strong>Compacte hoofdnavigatie</strong><small>Toon alleen iconen op desktop.</small></span><input type="checkbox" checked={preferences.primaryNavigationCollapsed} onChange={(event) => preferences.setPrimaryNavigationCollapsed(event.target.checked)} /></label><label><span><strong>Contextpaneel</strong><small>Toon provenance, relaties en sneltoetsen.</small></span><input type="checkbox" checked={preferences.contextPanelOpen} onChange={(event) => preferences.setContextPanelOpen(event.target.checked)} /></label></div><button type="button" className="settings-reset" onClick={() => { preferences.setPrimaryNavigationCollapsed(false); preferences.setContextPanelOpen(false); }}><RotateCcw size={15} />Panelen herstellen</button></section>
    <section className="settings-section"><div className="settings-copy"><Gauge size={19} /><div><h2>Navigatie</h2><p>Bepaal je startpunt en de volgorde van hoofdsecties.</p></div></div><div className="preference-stack"><label>Standaardlandingspagina<select value={preferences.defaultLandingPage} onChange={(event) => preferences.setDefaultLandingPage(event.target.value)}>{landingPages.map((page) => <option key={page.value} value={page.value}>{page.label}</option>)}</select></label><ReorderList listLabel="Hoofdnavigatie" items={preferences.navigationOrder} labels={navigationLabels} onChange={preferences.setNavigationOrder} /></div><button type="button" className="settings-reset" onClick={() => { preferences.setDefaultLandingPage("/"); preferences.setNavigationOrder(defaultNavigationOrder); }}><RotateCcw size={15} />Navigatie herstellen</button></section>
    <section className="settings-section"><div className="settings-copy"><LayoutDashboard size={19} /><div><h2>Dashboardwidgets</h2><p>Toon, verberg en orden de operationele panelen.</p></div></div><ReorderList listLabel="Dashboardwidgets" items={preferences.dashboardWidgetOrder} labels={widgetLabels} hidden={preferences.hiddenDashboardWidgets} onHiddenChange={preferences.setHiddenDashboardWidgets} onChange={preferences.setDashboardWidgetOrder} /><button type="button" className="settings-reset" onClick={() => { preferences.setDashboardWidgetOrder(defaultDashboardWidgetOrder); preferences.setHiddenDashboardWidgets([]); }}><RotateCcw size={15} />Widgets herstellen</button></section>
    <ExternalLoginSection />
  </main>;
}

function syncStatusMessage(status: ReturnType<typeof usePreferences>["syncStatus"]) {
  switch (status) {
    case "local": return "Voorkeuren worden lokaal bewaard.";
    case "loading": return "Voorkeuren laden van de server…";
    case "synced": return "Voorkeuren gesynchroniseerd.";
    case "saving": return "Voorkeuren opslaan…";
    case "conflict": return "Voorkeuren zijn elders gewijzigd. Je lokale keuze is bewaard.";
    case "offline": return "Servervoorkeuren zijn niet bereikbaar. Je wijzigingen blijven lokaal bewaard.";
  }
}

function ReorderList({ listLabel, items, labels, hidden = [], onChange, onHiddenChange }: { listLabel: string; items: string[]; labels: Record<string, string>; hidden?: string[]; onChange: (items: string[]) => void; onHiddenChange?: (items: string[]) => void }) {
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 6 } }),
    useSensor(KeyboardSensor, { coordinateGetter: sortableKeyboardCoordinates })
  );
  function finishDrag(event: DragEndEvent) {
    const { active, over } = event;
    if (over && active.id !== over.id) onChange(arrayMove(items, items.indexOf(String(active.id)), items.indexOf(String(over.id))));
  }

  return <DndContext sensors={sensors} collisionDetection={closestCenter} onDragEnd={finishDrag}>
    <SortableContext items={items} strategy={verticalListSortingStrategy}>
      <ol className="preference-reorder-list" aria-label={listLabel}>
        {items.map((id, index) => <SortablePreferenceItem
          key={id}
          id={id}
          label={labels[id] ?? id}
          index={index}
          count={items.length}
          hidden={hidden.includes(id)}
          canHide={!!onHiddenChange}
          onToggleHidden={(visible) => onHiddenChange?.(visible ? hidden.filter((item) => item !== id) : [...hidden, id])}
          onMoveToStart={() => onChange([id, ...items.filter((item) => item !== id)])}
          onMoveUp={() => onChange(move(items, id, -1))}
          onMoveDown={() => onChange(move(items, id, 1))}
          onMoveToEnd={() => onChange([...items.filter((item) => item !== id), id])}
        />)}
      </ol>
    </SortableContext>
  </DndContext>;
}

function SortablePreferenceItem({ id, label, index, count, hidden, canHide, onToggleHidden, onMoveToStart, onMoveUp, onMoveDown, onMoveToEnd }: {
  id: string;
  label: string;
  index: number;
  count: number;
  hidden: boolean;
  canHide: boolean;
  onToggleHidden: (visible: boolean) => void;
  onMoveToStart: () => void;
  onMoveUp: () => void;
  onMoveDown: () => void;
  onMoveToEnd: () => void;
}) {
  const { attributes, isDragging, listeners, setNodeRef, transform, transition } = useSortable({ id });
  const style: CSSProperties = { transform: transform ? `translate3d(${transform.x}px, ${transform.y}px, 0)` : undefined, transition };
  return <li ref={setNodeRef} style={style} className={`preference-sortable-item${isDragging ? " is-dragging" : ""}`}>
    <button type="button" className="preference-drag-handle" {...attributes} {...listeners} aria-label={`Sleep om ${label} te verplaatsen`} title="Slepen om te verplaatsen"><GripVertical size={17} aria-hidden="true" /></button>
    <span>{label}</span>
    {canHide && <label><span className="sr-only">{label} tonen</span><input type="checkbox" checked={!hidden} onChange={(event) => onToggleHidden(event.target.checked)} /></label>}
    <div className="preference-reorder-controls" aria-label={`Volgorde voor ${label}`}>
      <button type="button" className="icon-button" disabled={index === 0} aria-label={`${label} naar begin`} onClick={onMoveToStart}><ChevronsUp size={15} /></button>
      <button type="button" className="icon-button" disabled={index === 0} aria-label={`${label} omhoog`} onClick={onMoveUp}><ArrowUp size={15} /></button>
      <button type="button" className="icon-button" disabled={index === count - 1} aria-label={`${label} omlaag`} onClick={onMoveDown}><ArrowDown size={15} /></button>
      <button type="button" className="icon-button" disabled={index === count - 1} aria-label={`${label} naar einde`} onClick={onMoveToEnd}><ChevronsDown size={15} /></button>
    </div>
  </li>;
}
