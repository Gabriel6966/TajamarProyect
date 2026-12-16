// App instalable. Solo guarda la página de «sin conexión»: nada con datos personales.
const CACHE = "tajacar-v3";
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

// Las páginas se piden siempre a la red revalidando caché; si no hay conexión, se muestra el aviso.
self.addEventListener("fetch", evento => {
  if (evento.request.mode !== "navigate" || evento.request.method !== "GET") return;
  if (new URL(evento.request.url).origin !== self.location.origin) return;
  evento.respondWith(
    fetch(evento.request.url, { credentials: "same-origin", cache: "no-cache", redirect: "manual" })
      .catch(() => caches.match(SIN_CONEXION))
  );
});

const ETIQUETA_TRAYECTO = "avisos-trayecto";
const RUTA_AVISOS_TRAYECTO = "/agenda.html#avisos-trayecto";

// El servidor confirma que el aviso sigue correspondiendo a la sesión de este navegador.
async function mostrarAvisoTrayecto(datos) {
  if (datos?.tipo !== "novedad-trayecto" || typeof datos.ticket !== "string" ||
      !/^[A-Za-z0-9_-]{1,2048}$/.test(datos.ticket)) return;

  try {
    const permiso = await fetch("/api/push/trayectos/entrega", {
      credentials: "same-origin",
      cache: "no-store",
      redirect: "error",
      headers: { "X-Tajamar-Push": datos.ticket }
    });
    if (permiso.status !== 204) return;
    await self.registration.showNotification("Hay una novedad en tu trayecto", {
      icon: "/img/icono-192.png",
      tag: ETIQUETA_TRAYECTO
    });
  } catch {
    // Si la sesión no se puede comprobar, el aviso sigue disponible en la bandeja.
  }
}

self.addEventListener("push", evento => {
  if (evento.data) {
    try {
      evento.waitUntil(mostrarAvisoTrayecto(evento.data.json()));
    } catch {
      // Un mensaje inesperado no aporta texto ni enlaces a la notificación.
    }
    return;
  }

  evento.waitUntil(self.registration.showNotification("TajaCar", {
    body: "Tienes un aviso nuevo en Mi agenda.",
    icon: "/img/icono-192.png",
    tag: "avisos"
  }));
});

self.addEventListener("notificationclick", evento => {
  const deTrayecto = evento.notification.tag === ETIQUETA_TRAYECTO;
  const destino = deTrayecto ? RUTA_AVISOS_TRAYECTO : "/agenda.html";
  evento.notification.close();

  evento.waitUntil((async () => {
    const ventanas = await self.clients.matchAll({ type: "window" });
    const agenda = ventanas.find(ventana => new URL(ventana.url).pathname === "/agenda.html");
    if (!agenda) {
      await self.clients.openWindow(destino);
      return;
    }
    if (!deTrayecto) {
      await agenda.focus();
      return;
    }
    if (new URL(agenda.url).hash !== "#avisos-trayecto") {
      const actual = await agenda.navigate(destino);
      await actual?.focus();
      return;
    }
    await agenda.focus();
    agenda.postMessage({ tipo: ETIQUETA_TRAYECTO });
  })());
});
