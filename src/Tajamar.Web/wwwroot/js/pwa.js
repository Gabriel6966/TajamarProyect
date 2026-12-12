// Registra el service worker para poder instalar la web como aplicación.
if ("serviceWorker" in navigator) {
  navigator.serviceWorker.register("/service-worker.js").catch(() => {
    // Sin él la web funciona igual.
  });
}
