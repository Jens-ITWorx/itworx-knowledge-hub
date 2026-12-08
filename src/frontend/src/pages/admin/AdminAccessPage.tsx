import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { apiPost } from "../../api/client";
import type { CreatedServiceAccountToken, ServiceAccountSummary } from "../../api/adminTypes";
import { adminQueryKeys, useServiceAccounts } from "../../api/adminQueries";
import { copyText } from "../../lib/clipboard";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

const presets = [
  { id: "quizmonitor", label: "QuizMonitor read-only token aanmaken", name: "QuizMonitor kennislezer", description: "Alleen zoeken en kennisdocumenten lezen voor QuizMonitor.", scopes: ["knowledge:search", "pages:read"] },
  { id: "knowledge-intake", label: "Kennisintegratie serviceaccount aanmaken", name: "Kennisintegratie", description: "Kennis zoeken en lezen, met documentvoorstellen ter menselijke beoordeling.", scopes: ["knowledge:search", "pages:read", "projects:read", "ingestion:write"] },
  { id: "page-import", label: "Importserviceaccount aanmaken (pagina's en bijlagen)", name: "Kennisimport", description: "Tijdelijke minimaal-scoped serviceaccount voor gecontroleerde kennisimport.", scopes: ["pages:read", "pages:write", "attachments:read", "attachments:write"] },
  { id: "automation", label: "Automatiseringsserviceaccount aanmaken (infrastructuur, projecten, runbooks)", name: "Infrastructuur- en projectbeheer", description: "Tijdelijke minimaal-scoped serviceaccount voor synchronisatie en publicatie.", scopes: ["infrastructure:read", "infrastructure:write", "projects:read", "projects:write", "project-updates:append", "runbooks:read", "runbooks:write"] },
  { id: "migration", label: "Migratieserviceaccount aanmaken (LeafWiki-import)", name: "LeafWiki-migratie", description: "Tijdelijke minimaal-scoped serviceaccount voor een gecontroleerde eenmalige LeafWiki-migratie.", scopes: ["imports:read", "imports:execute"] }
] as const;

export default function AdminAccessPage() {
  useDocumentTitle("Toegangsbeheer");
  const client = useQueryClient();
  const accounts = useServiceAccounts();
  const [createdToken, setCreatedToken] = useState<CreatedServiceAccountToken | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const createMutation = useMutation({
    mutationFn: (preset: typeof presets[number]) => apiPost<CreatedServiceAccountToken>("/api/v1/service-accounts", {
      name: `${preset.name} ${new Date().toISOString().slice(0, 10)}`,
      description: preset.description,
      scopes: [...preset.scopes]
    }),
    onSuccess: async (token) => {
      setCreatedToken(token);
      setMessage("Serviceaccount is aangemaakt. Bewaar het token nu; het wordt niet opnieuw getoond.");
      setError(null);
      await client.invalidateQueries({ queryKey: adminQueryKeys.access });
    },
    onError: () => { setError("Serviceaccount aanmaken is mislukt."); setMessage(null); }
  });
  const revokeMutation = useMutation({
    mutationFn: (tokenId: string) => apiPost(`/api/v1/service-accounts/tokens/${tokenId}/revoke`),
    onSuccess: async (_, tokenId) => {
      if (createdToken?.tokenId === tokenId) setCreatedToken(null);
      setMessage("Serviceaccounttoken is ingetrokken.");
      setError(null);
      await client.invalidateQueries({ queryKey: adminQueryKeys.access });
    },
    onError: () => { setError("Serviceaccounttoken intrekken is mislukt."); setMessage(null); }
  });

  if (accounts.isPending && !accounts.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Serviceaccounts laden…" /></main>;
  if (accounts.isError && !accounts.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Serviceaccounts konden niet worden geladen." onRetry={() => void accounts.refetch()} /></main>;

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-access-page">
    <PageHeader eyebrow="Beheer · Toegang" title="Serviceaccounts en tokens" description="Geef automatiseringen beperkte rechten. Tokens worden alleen direct na aanmaak getoond." />
    {message && <p role="status" className="form-success">{message}</p>}{error && <p role="alert" className="form-error-summary">{error}</p>}
    <section className="status-card admin-section" aria-labelledby="token-presets-title">
      <div className="section-heading"><div><p className="eyebrow">Minimale rechten</p><h2 id="token-presets-title">Serviceaccount aanmaken</h2><p>Kies een taakpreset; scopes kunnen niet door het token zelf worden uitgebreid.</p></div></div>
      <div className="admin-token-actions">{presets.map((preset) => <button key={preset.id} type="button" className="secondary-action" disabled={createMutation.isPending} onClick={() => { setCreatedToken(null); createMutation.mutate(preset); }}>{createMutation.isPending ? "Aanmaken…" : preset.label}</button>)}</div>
    </section>
    {createdToken && <section className="admin-token-panel" aria-labelledby="created-token-title">
      <h2 id="created-token-title">Eenmalig serviceaccounttoken</h2>
      <p>Dit token wordt na het sluiten niet opnieuw getoond. Kopieer en bewaar het nu.</p>
      <code data-testid="service-account-token">{createdToken.rawToken}</code>
      <div className="admin-token-actions"><button type="button" className="primary-action" onClick={() => void copyCreatedToken(createdToken, setMessage, setError)}>Token kopiëren</button><button type="button" className="secondary-action" onClick={() => setCreatedToken(null)}>Sluiten</button></div>
    </section>}
    {(accounts.data?.items.length ?? 0) === 0 ? <section className="surface-panel large-empty"><h2>Nog geen serviceaccounts</h2><p>Geregistreerde automatiseringen verschijnen hier.</p></section> : <div className="admin-list" aria-label="Serviceaccountlijst">
      {accounts.data?.items.map((account) => <AccountRow key={account.id} account={account} revoking={revokeMutation.isPending} onRevoke={(id) => revokeMutation.mutate(id)} />)}
    </div>}
  </main>;
}

function AccountRow({ account, revoking, onRevoke }: { account: ServiceAccountSummary; revoking: boolean; onRevoke: (id: string) => void }) {
  const activeTokens = account.tokens.filter((token) => !token.revokedAt);
  return <article className="admin-row">
    <div><strong>{account.name}</strong><span>{account.description}</span><small>{account.tokens.length} token(s) · aangemaakt {formatDate(account.createdAt)}</small></div>
    <div className="admin-token-actions">{activeTokens.map((token) => <div key={token.id} className="admin-token-row">
      <small>Laatst gebruikt: {token.lastUsedAt ? formatDate(token.lastUsedAt) : "nooit"}{rotationHint(token) && <span className="status-chip warning"> · {rotationHint(token)}</span>}</small>
      <span>Scopes: {token.scopes.join(", ")}</span>
      <button type="button" className="secondary-action" disabled={revoking} onClick={() => onRevoke(token.id)}>Token {token.publicId} intrekken</button>
    </div>)}{activeTokens.length === 0 && <span className="status-chip">Geen actief token</span>}</div>
  </article>;
}

function rotationHint(token: { createdAt: string; lastUsedAt: string | null }): string | null {
  const referenceDate = new Date(token.lastUsedAt ?? token.createdAt);
  const days = (Date.now() - referenceDate.getTime()) / 86_400_000;
  if (!token.lastUsedAt && days > 30) return "Nooit gebruikt sinds aanmaak — controleer of dit token nog nodig is.";
  if (token.lastUsedAt && days > 30) return `Niet meer gebruikt sinds ${formatDate(token.lastUsedAt)} — overweeg rotatie of intrekking.`;
  return null;
}

function formatDate(value: string) { return new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)); }

async function copyCreatedToken(token: CreatedServiceAccountToken, setMessage: (value: string | null) => void, setError: (value: string | null) => void) {
  if (await copyText(token.rawToken)) setMessage("Token is naar het klembord gekopieerd.");
  else setError("Kopiëren naar het klembord is mislukt. Selecteer en kopieer het token voordat je dit scherm verlaat.");
}
