import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { apiPost, apiPut, ifMatchHeader } from "../../api/client";
import { adminQueryKeys, useDataSources } from "../../api/adminQueries";
import type { DataSourceErrorCode, DataSourceKind, DataSourceSummary, RegisterDataSourceRequest, ReportDataSourceRequest } from "../../api/platformTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";
import { GitSourcesSection } from "./GitSourcesSection";

const registerableKinds: Array<{ value: DataSourceKind; label: string }> = [
  { value: "Gitea", label: "Gitea" },
  { value: "KnowledgeClient", label: "Kennisclient" },
  { value: "ManualIntake", label: "Handmatige kennisintake" },
  { value: "LeafWiki", label: "LeafWiki" },
  { value: "CuratedPackage", label: "Gecureerd pakket" }
];
const errorCodes: Array<{ value: DataSourceErrorCode; label: string }> = [
  { value: "authentication", label: "Authenticatie" },
  { value: "connectivity", label: "Verbinding" },
  { value: "validation", label: "Validatie" },
  { value: "unexpected", label: "Onverwacht" }
];

export default function AdminIntegrationsPage() {
  useDocumentTitle("Integraties");
  const client = useQueryClient();
  const [cursors, setCursors] = useState<Array<string | null>>([null]);
  const cursor = cursors.at(-1) ?? null;
  const sources = useDataSources(cursor);
  const [registerOpen, setRegisterOpen] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const registerMutation = useMutation({
    mutationFn: (body: RegisterDataSourceRequest) => apiPost<DataSourceSummary>("/api/v1/admin/data-sources", body),
    onSuccess: async () => {
      setRegisterOpen(false);
      setMessage("Externe gegevensbron geregistreerd.");
      setError(null);
      setCursors([null]);
      await client.invalidateQueries({ queryKey: adminQueryKeys.sources });
    },
    onError: () => { setError("De bron kon niet worden geregistreerd."); setMessage(null); }
  });

  if (sources.isPending && !sources.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Externe bronnen laden…" /></main>;
  if (sources.isError && !sources.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Externe bronnen konden niet worden geladen." onRetry={() => void sources.refetch()} /></main>;

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-integrations-page">
    <PageHeader eyebrow="Beheer · Integraties" title="Externe gegevensbronnen" description="Registreer connectoren en beoordeel hun laatst gerapporteerde waarnemingen." actions={<button type="button" className="button primary" onClick={() => setRegisterOpen((open) => !open)}>{registerOpen ? "Bron toevoegen sluiten" : "Bron toevoegen"}</button>} />
    <GitSourcesSection />
    <div className="context-callout" role="note"><strong>Uitvoering is extern.</strong> Behalve voor Gitea-documenten hierboven gebeurt synchronisatie buiten de hub. Een waarneming wordt door een beheerder gerapporteerd; de hub voert geen verbindingstest of bronprobe uit.</div>
    {message && <p className="form-success" role="status">{message}</p>}
    {error && <p className="form-error-summary" role="alert">{error}</p>}
    {registerOpen && <RegisterDataSourceForm pending={registerMutation.isPending} onSubmit={(body) => { setError(null); registerMutation.mutate(body); }} />}
    {sources.data?.items.length === 0 ? <section className="surface-panel large-empty"><h2>Geen gegevensbronnen geregistreerd</h2><p>De actuele status van externe synchronisatie is onbekend.</p></section> : <div className="admin-list" aria-label="Geregistreerde gegevensbronnen">
      {sources.data?.items.map((source) => <DataSourceRow key={source.id} source={source} onChanged={() => void client.invalidateQueries({ queryKey: adminQueryKeys.sources })} onError={(text) => { setError(text); setMessage(null); }} onMessage={(text) => { setMessage(text); setError(null); }} />)}
    </div>}
    <div className="admin-pagination">
      <button type="button" className="secondary-action" disabled={cursors.length <= 1 || sources.isFetching} onClick={() => setCursors((items) => items.slice(0, -1))}>Vorige bronnen</button>
      <span>Pagina {cursors.length} · maximaal 50</span>
      <button type="button" className="secondary-action" disabled={!sources.data?.nextCursor || sources.isFetching} onClick={() => sources.data?.nextCursor && setCursors((items) => [...items, sources.data.nextCursor])}>Meer bronnen</button>
    </div>
  </main>;
}

function RegisterDataSourceForm({ pending, onSubmit }: { pending: boolean; onSubmit: (body: RegisterDataSourceRequest) => void }) {
  return <form className="admin-form" onSubmit={(event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    onSubmit({ sourceKey: formString(form, "sourceKey").trim(), displayName: formString(form, "displayName").trim(), kind: formString(form, "kind") as DataSourceKind, expectedIntervalHours: Number(formString(form, "expectedIntervalHours")) });
  }}>
    <h2>Externe bron registreren</h2>
    <div className="field"><label htmlFor="source-key">Unieke broncode</label><input id="source-key" name="sourceKey" required maxLength={120} autoCapitalize="none" spellCheck={false} /></div>
    <div className="field"><label htmlFor="source-name">Weergavenaam</label><input id="source-name" name="displayName" required maxLength={120} /></div>
    <div className="field"><label htmlFor="source-kind">Brontype</label><select id="source-kind" name="kind" defaultValue="Gitea">{registerableKinds.map((kind) => <option key={kind.value} value={kind.value}>{kind.label}</option>)}</select><small>Inventarisbronnen worden automatisch geregistreerd bij een succesvolle inventarissynchronisatie.</small></div>
    <div className="field"><label htmlFor="source-interval">Verwachte synchronisatie-interval (uur)</label><input id="source-interval" name="expectedIntervalHours" type="number" min={1} max={8760} defaultValue={24} required /></div>
    <button type="submit" className="primary-action" disabled={pending}>{pending ? "Registreren…" : "Bron registreren"}</button>
  </form>;
}

function formString(form: FormData, name: string) {
  const value = form.get(name);
  return typeof value === "string" ? value : "";
}

function DataSourceRow({ source, onChanged, onError, onMessage }: { source: DataSourceSummary; onChanged: () => void; onError: (message: string) => void; onMessage: (message: string) => void }) {
  const [displayName, setDisplayName] = useState(source.displayName);
  const [enabled, setEnabled] = useState(source.enabled);
  const [interval, setInterval] = useState(source.expectedIntervalHours);
  const [recordCount, setRecordCount] = useState(source.recordCount?.toString() ?? "");
  const [observationSuccess, setObservationSuccess] = useState(true);
  const [errorCode, setErrorCode] = useState<DataSourceErrorCode>("connectivity");
  const [correlationId, setCorrelationId] = useState("");

  const configure = useMutation({
    mutationFn: () => apiPut<DataSourceSummary>(`/api/v1/admin/data-sources/${source.id}`, { displayName, enabled, expectedIntervalHours: interval }, ifMatchHeader(source.eTag)),
    onSuccess: () => { onMessage(`Configuratie van ${source.displayName} opgeslagen.`); onChanged(); },
    onError: () => onError(`Configuratie van ${source.displayName} kon niet worden opgeslagen. De serverversie kan gewijzigd zijn; vernieuw de lijst.`)
  });
  const observe = useMutation({
    mutationFn: (body: ReportDataSourceRequest) => apiPost<DataSourceSummary>(`/api/v1/admin/data-sources/${source.id}/observations`, body, ifMatchHeader(source.eTag)),
    onSuccess: () => { onMessage(`Operatorwaarneming voor ${source.displayName} geregistreerd.`); onChanged(); },
    onError: () => onError(`Waarneming voor ${source.displayName} kon niet worden geregistreerd. Vernieuw de lijst en controleer de huidige versie.`)
  });

  function submitObservation(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const count = recordCount.trim() === "" ? null : Number(recordCount);
    observe.mutate({ success: observationSuccess, recordCount: count !== null && Number.isFinite(count) ? count : null, errorCode: observationSuccess ? null : errorCode, correlationId: correlationId.trim() || null });
  }

  return <article className="admin-row data-source-row">
    <div className="data-source-summary">
      <strong>{source.displayName}</strong>
      <span><code>{source.sourceKey}</code> · {source.kind}</span>
      <span>Gerapporteerde status: {stateLabel(source.state)} · bevoegdheid: {source.syncAuthority === "External" ? "extern" : source.syncAuthority}</span>
      <span>Configuratie: {configurationLabel(source.configurationState)}</span>
      <small>Laatste poging: {formatDate(source.lastAttemptAt)} · laatste geslaagde poging: {formatDate(source.lastSuccessAt)}</small>
      <small>Gegevens laatst waargenomen: {formatDate(source.dataObservedAt)}{source.recordCount === null ? "" : ` · ${source.recordCount} records`}</small>
      {source.lastErrorCode && <small>Laatste foutcode: {source.lastErrorCode}{source.lastCorrelationId ? ` · correlatie ${source.lastCorrelationId}` : ""}</small>}
    </div>
    <details>
      <summary>Configuratie aanpassen</summary>
      <form className="admin-form" onSubmit={(event) => { event.preventDefault(); configure.mutate(); }}>
        <div className="field"><label htmlFor={`source-display-${source.id}`}>Weergavenaam</label><input id={`source-display-${source.id}`} value={displayName} maxLength={120} required onChange={(event) => setDisplayName(event.target.value)} /></div>
        <div className="field"><label htmlFor={`source-interval-${source.id}`}>Verwachte interval (uur)</label><input id={`source-interval-${source.id}`} type="number" min={1} max={8760} value={interval} onChange={(event) => setInterval(Number(event.target.value))} /></div>
        <label className="checkbox-field"><input type="checkbox" checked={enabled} onChange={(event) => setEnabled(event.target.checked)} /><span>Bron ingeschakeld</span></label>
        <button type="submit" className="secondary-action" disabled={configure.isPending}>{configure.isPending ? "Opslaan…" : "Configuratie opslaan"}</button>
      </form>
    </details>
    <details>
      <summary>Operatorwaarneming registreren</summary>
      <p>Dit is een handmatige rapportage, geen automatische controle of verbindingsproef.</p>
      <form className="admin-form" onSubmit={submitObservation}>
        <label className="checkbox-field"><input type="checkbox" checked={observationSuccess} onChange={(event) => setObservationSuccess(event.target.checked)} /><span>Externe run is geslaagd</span></label>
        {!observationSuccess && <div className="field"><label htmlFor={`source-error-${source.id}`}>Foutcategorie</label><select id={`source-error-${source.id}`} value={errorCode} onChange={(event) => setErrorCode(event.target.value as DataSourceErrorCode)}>{errorCodes.map((code) => <option key={code.value} value={code.value}>{code.label}</option>)}</select></div>}
        <div className="field"><label htmlFor={`source-record-count-${source.id}`}>Waargenomen recordaantal</label><input id={`source-record-count-${source.id}`} type="number" min={0} value={recordCount} onChange={(event) => setRecordCount(event.target.value)} /><small>Laat leeg als het aantal niet bekend is.</small></div>
        <div className="field"><label htmlFor={`source-correlation-${source.id}`}>Correlatie-ID (optioneel)</label><input id={`source-correlation-${source.id}`} value={correlationId} maxLength={128} onChange={(event) => setCorrelationId(event.target.value)} /></div>
        <button type="submit" className="secondary-action" disabled={observe.isPending}>{observe.isPending ? "Registreren…" : "Waarneming opslaan"}</button>
      </form>
    </details>
  </article>;
}

function stateLabel(state: string) {
  switch (state) {
    case "Healthy": return "geslaagd gemeld";
    case "Degraded": return "gedeeltelijk gemeld";
    case "Failed": return "fout gemeld";
    case "Unknown": return "onbekend";
    default: return state;
  }
}

function configurationLabel(state: string) {
  switch (state) {
    case "Unknown": return "geen poging geregistreerd";
    case "NeedsAuthorization": return "autorisatie vereist";
    case "Reported": return "waarneming gerapporteerd";
    default: return state;
  }
}

function formatDate(value: string | null) {
  return value ? new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "geen waarneming";
}
