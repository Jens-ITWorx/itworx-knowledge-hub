// A synced hostname commonly carries a "Name — address" shape (e.g. "Unraid —
// 192.0.2.10") — useful detail on the full infrastructure record, but
// more than a compact label (a dashboard metric card, a small node in ServerMap)
// needs to carry: the short name alone reads clearly at a glance, and the full
// value stays available on the dedicated /infrastructure page (its own page title
// and the labelled "Hostname" fact row there). Falls back to the untouched value
// when there's no such separator to split on, rather than guessing.
//
// Kept in its own module (not exported alongside a component) so files that only
// export components stay eligible for React Fast Refresh.
export function shortHostLabel(hostname: string): string {
  const [name] = hostname.split(/\s+[—-]\s+/u);
  return name || hostname;
}
