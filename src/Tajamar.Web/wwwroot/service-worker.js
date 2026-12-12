// App instalable. Solo guarda la página de «sin conexión»: nada con datos personales.
const CACHE = "tajacar-v1";
const SIN_CONEXION = "/sin-conexion.html";

self.addEventListener("install", evento => {
  evento.waitUntil(caches.open(CACHE).then(cache => cache.add(SIN_CONEXION)));
  self.skipWaiting();
});

self.addEventListener("activate", evento => {
  evento.waitUntil(caches.keys()
    .then(nombres => Promise.all(nombres.filter(n => n !== CACHE).map(n => caches.delete(n))))
    .then(() => self.clients.claim()));
});

// Las páginas se piden siempre a la red; si no hay, se muestra el aviso.
self.addEventListener("fetch", evento => {
  if (evento.request.mode !== "navigate") return;
  evento.respondWith(fetch(evento.request).catch(() => caches.match(SIN_CONEXION)));
});
