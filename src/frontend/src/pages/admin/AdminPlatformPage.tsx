import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, apiPut, ifMatchHeader } from "../../api/client";
import { adminQueryKeys, usePlatformSettings } from "../../api/adminQueries";
import type { PlatformSettingsRequest, PlatformSettingsResponse } from "../../api/platformTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

export default function AdminPlatformPage() {
  useDocumentTitle("Platforminstellingen");
  const queryClient = useQueryClient();
  const settings = usePlatformSettings();
  const [draft, setDraft] = useState<PlatformSettingsRequest | null>(null);
  const [dirty, setDirty] = useState(false);
  const [conflict, setConflict] = useState(false);
  const [saved, setSaved] = useState(false);
  const current = settings.data;
  const draftValue = draft ?? (current ? toRequest(current) : null);

  const saveMutation = useMutation({
    mutationFn: ({ eTag, body }: { eTag: string; body: PlatformSettingsRequest }) =>
      apiPut<PlatformSettingsResponse>("/api/v1/admin/platform-settings", body, ifMatchHeader(eTag)),
    onSuccess: (response) => {
      queryClient.setQueryData(adminQueryKeys.platformSettings, response);
      setDraft(toRequest(response));
      setDirty(false);
      setConflict(false);
      setSaved(true);
    },
    onError: async (error) => {
      setSaved(false);
      if (error instanceof ApiError && error.status === 412) {
        setConflict(true);
        await queryClient.invalidateQueries({ queryKey: adminQueryKeys.platformSettings });
      }
    }
  });

  if (settings.isPending && !settings.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Platforminstellingen worden geladen…" /></main>;
  if (settings.isError && !settings.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Platforminstellingen konden niet worden geladen." onRetry={() => void settings.refetch()} /></main>;

  if (!draftValue || !current) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Platforminstellingen zijn niet beschikbaar." onRetry={() => void settings.refetch()} /></main>;
  const editableDraft = draftValue;

  function update<K extends keyof PlatformSettingsRequest>(key: K, value: PlatformSettingsRequest[K]) {
    setDraft((old) => ({ ...(old ?? editableDraft), [key]: value }));
    setDirty(true);
    setSaved(false);
  }
  function updateIngestion<K extends keyof PlatformSettingsRequest["ingestionProposals"]>(key: K, value: PlatformSettingsRequest["ingestionProposals"][K]) {
    setDraft((old) => {
      const base = old ?? editableDraft;
      return { ...base, ingestionProposals: { ...base.ingestionProposals, [key]: value } };
    });
    setDirty(true);
    setSaved(false);
  }
  function updateBackup<K extends keyof PlatformSettingsRequest["backupPolicyExpectation"]>(key: K, value: PlatformSettingsRequest["backupPolicyExpectation"][K]) {
    setDraft((old) => {
      const base = old ?? editableDraft;
      return { ...base, backupPolicyExpectation: { ...base.backupPolicyExpectation, [key]: value } };
    });
    setDirty(true);
    setSaved(false);
  }

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-platform-page">
    <PageHeader eyebrow="Beheer · Platform" title="Platforminstellingen" description="Beheer effectieve platformidentiteit en operationele verwachtingen." />
    {current.isDefault && <p className="context-callout" role="note">Er is nog geen opgeslagen beheerbeleid. De waarden hieronder zijn de effectieve standaardinstellingen.</p>}
    {saved && <p role="status" className="form-success">Platforminstellingen opgeslagen.</p>}
    {conflict && <section className="form-error-summary" role="alert">
      <p>Platforminstellingen zijn elders gewijzigd. Je bewerkingen zijn bewaard.</p>
      <button type="button" className="secondary-action" onClick={() => { setDraft(toRequest(current)); setDirty(false); setConflict(false); }}>Serverwaarden laden</button>
      <button type="button" className="secondary-action" disabled={saveMutation.isPending} onClick={() => saveMutation.mutate({ eTag: current.eTag, body: draftValue })}>Mijn waarden opnieuw opslaan</button>
    </section>}
    {saveMutation.isError && !conflict && <p role="alert" className="form-error-summary">Instellingen konden niet worden opgeslagen. Je bewerkingen blijven staan.</p>}
    <form className="admin-form platform-settings-form" onSubmit={(event) => { event.preventDefault(); saveMutation.mutate({ eTag: current.eTag, body: draftValue }); }}>
      <section className="status-card admin-section" aria-labelledby="platform-identity-title">
        <h2 id="platform-identity-title">Platformidentiteit</h2>
        <div className="field"><label htmlFor="platform-display-name">Weergavenaam</label><input id="platform-display-name" value={draftValue.displayName} maxLength={120} required onChange={(event) => update("displayName", event.target.value)} /></div>
        <div className="field"><label htmlFor="platform-locale">Primaire locale</label><input id="platform-locale" value={draftValue.primaryLocale} maxLength={32} required onChange={(event) => update("primaryLocale", event.target.value)} /><small>Bijvoorbeeld nl-BE.</small></div>
        <div className="field"><label htmlFor="platform-timezone">Tijdzone</label><input id="platform-timezone" value={draftValue.timeZone} maxLength={100} required onChange={(event) => update("timeZone", event.target.value)} /><small>Gebruik een IANA-identificatie zoals Europe/Brussels.</small></div>
      </section>
      <section className="status-card admin-section" aria-labelledby="platform-ingestion-title">
        <h2 id="platform-ingestion-title">Kennisintake</h2>
        <label className="checkbox-field"><input type="checkbox" checked={draftValue.ingestionProposals.enabled} onChange={(event) => updateIngestion("enabled", event.target.checked)} /><span>Voorstellen voor kennisintake inschakelen</span></label>
        <NumberField id="intake-source-count" label="Maximumaantal bronnen per voorstel" value={draftValue.ingestionProposals.maximumSourceCount} min={1} max={100} onChange={(value) => updateIngestion("maximumSourceCount", value)} />
        <NumberField id="intake-source-bytes" label="Maximale bronbytes" value={draftValue.ingestionProposals.maximumSourceBytes} min={1} max={1_073_741_824} onChange={(value) => updateIngestion("maximumSourceBytes", value)} />
        <NumberField id="intake-retry-limit" label="Maximale foutretry's" value={draftValue.ingestionProposals.failedRetryLimit} min={0} max={10} onChange={(value) => updateIngestion("failedRetryLimit", value)} />
      </section>
      <section className="status-card admin-section" aria-labelledby="platform-backup-title">
        <h2 id="platform-backup-title">Back-upverwachting</h2>
        <p role="note">Dit legt een externe operationele verwachting vast. De hub plant of voert deze back-ups niet automatisch uit.</p>
        <NumberField id="backup-interval" label="Verwachte interval (uur)" value={draftValue.backupPolicyExpectation.expectedIntervalHours} min={1} max={8760} onChange={(value) => updateBackup("expectedIntervalHours", value)} />
        <div className="field"><label htmlFor="backup-schedule">Schemaomschrijving</label><input id="backup-schedule" value={draftValue.backupPolicyExpectation.scheduleDescription} maxLength={160} required onChange={(event) => updateBackup("scheduleDescription", event.target.value)} /></div>
        <NumberField id="backup-retain-daily" label="Dagelijkse retentie" value={draftValue.backupPolicyExpectation.dailyRetentionCount} min={0} max={365} onChange={(value) => updateBackup("dailyRetentionCount", value)} />
        <NumberField id="backup-retain-weekly" label="Wekelijkse retentie" value={draftValue.backupPolicyExpectation.weeklyRetentionCount} min={0} max={104} onChange={(value) => updateBackup("weeklyRetentionCount", value)} />
        <NumberField id="backup-retain-monthly" label="Maandelijkse retentie" value={draftValue.backupPolicyExpectation.monthlyRetentionCount} min={0} max={120} onChange={(value) => updateBackup("monthlyRetentionCount", value)} />
        <NumberField id="backup-protected" label="Verwachte beschermde back-ups" value={draftValue.backupPolicyExpectation.protectedBackupCount} min={0} max={365} onChange={(value) => updateBackup("protectedBackupCount", value)} />
        <NumberField id="backup-restore-age" label="Maximale ouderdom hersteltest (dagen)" value={draftValue.backupPolicyExpectation.restoreVerificationMaxAgeDays} min={1} max={3650} onChange={(value) => updateBackup("restoreVerificationMaxAgeDays", value)} />
      </section>
      <section className="status-card admin-section" aria-labelledby="platform-inventory-title">
        <h2 id="platform-inventory-title">Inventarisfreshness</h2>
        <NumberField id="inventory-warning-hours" label="Waarschuwen na (uur) zonder waarneming" value={draftValue.inventoryFreshnessPolicy.warningAfterHours} min={1} max={8760} onChange={(value) => update("inventoryFreshnessPolicy", { warningAfterHours: value })} />
      </section>
      <button type="submit" className="primary-action" disabled={saveMutation.isPending || !dirty || conflict}>{saveMutation.isPending ? "Opslaan…" : "Instellingen opslaan"}</button>
    </form>
    <p className="secondary-text">Beleidsversie {current.eTag}{current.updatedAt ? ` · bijgewerkt ${new Date(current.updatedAt).toLocaleString("nl-BE")}` : ""}</p>
  </main>;
}

function NumberField({ id, label, value, min, max, onChange }: { id: string; label: string; value: number; min: number; max: number; onChange: (value: number) => void }) {
  return <div className="field"><label htmlFor={id}>{label}</label><input id={id} type="number" min={min} max={max} value={value} required onChange={(event) => onChange(Number(event.target.value))} /></div>;
}

function toRequest(response: PlatformSettingsResponse): PlatformSettingsRequest {
  return {
    displayName: response.displayName,
    primaryLocale: response.primaryLocale,
    timeZone: response.timeZone,
    ingestionProposals: { ...response.ingestionProposals },
    backupPolicyExpectation: {
      expectedIntervalHours: response.backupPolicyExpectation.expectedIntervalHours,
      scheduleDescription: response.backupPolicyExpectation.scheduleDescription,
      dailyRetentionCount: response.backupPolicyExpectation.dailyRetentionCount,
      weeklyRetentionCount: response.backupPolicyExpectation.weeklyRetentionCount,
      monthlyRetentionCount: response.backupPolicyExpectation.monthlyRetentionCount,
      protectedBackupCount: response.backupPolicyExpectation.protectedBackupCount,
      restoreVerificationMaxAgeDays: response.backupPolicyExpectation.restoreVerificationMaxAgeDays
    },
    inventoryFreshnessPolicy: { ...response.inventoryFreshnessPolicy }
  };
}
