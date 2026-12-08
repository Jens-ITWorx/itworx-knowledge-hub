export function LoadingScreen() {
  return (
    <main id="main-content" tabIndex={-1} className="status-screen">
      <p role="status">Sessiestatus wordt gecontroleerd…</p>
    </main>
  );
}

export function SessionErrorScreen() {
  return (
    <main id="main-content" tabIndex={-1} className="status-screen">
      <div className="system-result error" role="alert">
        <strong>API niet bereikbaar</strong>
        <span>Controleer of de ASP.NET-applicatie en de database actief zijn.</span>
      </div>
    </main>
  );
}
