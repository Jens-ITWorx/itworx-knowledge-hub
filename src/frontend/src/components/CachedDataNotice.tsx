export function CachedDataNotice({ failed, onRetry }: { failed: boolean; onRetry: () => void }) {
  if (!failed) return null;
  return <div role="status" className="query-cache-notice">
    <span>Vernieuwen is mislukt. De laatst geladen gegevens blijven zichtbaar.</span>
    <button type="button" className="secondary-action" onClick={onRetry}>Opnieuw proberen</button>
  </div>;
}
