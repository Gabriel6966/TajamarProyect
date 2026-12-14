// Activar o desactivar las notificaciones en este dispositivo desde «Mi agenda».
import { peticion } from "./sesion.js";

const $ = id => document.getElementById(id);
const disponible = window.isSecureContext && "serviceWorker" in navigator && "PushManager" in window &&
  "Notification" in window;
const permisoBloqueado = "El navegador tiene bloqueadas las notificaciones de esta web.";

const bytes = texto => Uint8Array.from(
  atob(texto.replace(/-/g, "+").replace(/_/g, "/")), c => c.charCodeAt(0));

async function suscripcion() {
  const registro = await navigator.serviceWorker.ready;
  return registro.pushManager.getSubscription();
}

function estado(activo, mensaje) {
  $("push-estado").textContent = mensaje ?? (activo
    ? "Activadas en este dispositivo."
    : "Si quieres, te avisamos con una notificación en este dispositivo.");
  $("push-activar").hidden = activo;
  $("push-quitar").hidden = !activo;
}

function mientrasSolicita(enCurso) {
  $("push-activar").disabled = enCurso || Notification.permission === "denied";
  $("push-quitar").disabled = enCurso;
}

export async function pintarPush() {
  if (!disponible) return;
  $("push").hidden = false;
  if (Notification.permission === "denied") {
    estado(false, permisoBloqueado);
    mientrasSolicita(false);
    return;
  }
  const actual = await suscripcion();
  const activo = actual
    ? (await peticion("/api/push/estado", { method: "POST", body: { direccion: actual.endpoint } })).activo
    : false;
  estado(activo);
}

$("push-activar").addEventListener("click", async () => {
  mientrasSolicita(true);
  try {
    if (await Notification.requestPermission() !== "granted") {
      estado(false, permisoBloqueado);
      return;
    }

    const { clave } = await peticion("/api/push");
    const registro = await navigator.serviceWorker.ready;
    const nueva = await registro.pushManager.getSubscription() ?? await registro.pushManager.subscribe({
      userVisibleOnly: true, applicationServerKey: bytes(clave)
    });
    await peticion("/api/push", {
      method: "POST", body: { direccion: nueva.endpoint, claves: nueva.toJSON().keys }
    });
    estado(true);
  } catch {
    estado(false, "No se pudieron activar las notificaciones en este dispositivo.");
  } finally {
    mientrasSolicita(false);
  }
});

$("push-quitar").addEventListener("click", async () => {
  mientrasSolicita(true);
  try {
    const actual = await suscripcion();
    if (actual) {
      await peticion("/api/push/baja", { method: "POST", body: { direccion: actual.endpoint } });
      await actual.unsubscribe();
    }
    estado(false);
  } catch {
    estado(true, "No se pudieron desactivar las notificaciones. Vuelve a intentarlo.");
  } finally {
    mientrasSolicita(false);
  }
});
