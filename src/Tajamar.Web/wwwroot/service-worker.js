// App instalable. Solo guarda la página de «sin conexión»: nada con datos personales.
const CACHE = "tajacar-v2";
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

// La notificación llega sin datos; el detalle se ve en «Mi agenda», con la sesión iniciada.
self.addEventListener("push", evento => {
  evento.waitUntil(self.registration.showNotification("TajaCar", {
    body: "Tienes un aviso nuevo en Mi agenda.",
    icon: "/img/icono-192.png",
    tag: "avisos"
  }));
});

self.addEventListener("notificationclick", evento => {
  evento.notification.close();
  evento.waitUntil(self.clients.matchAll({ type: "window" }).then(ventanas => {
    const agenda = ventanas.find(v => new URL(v.url).pathname === "/agenda.html");
    return agenda ? agenda.focus() : self.clients.openWindow("/agenda.html");
  }));
});
