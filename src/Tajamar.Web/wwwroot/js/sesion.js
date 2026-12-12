// Las pantallas de eventos funcionan con el acceso de Tajamar (cookie) y con el de desarrollo.
import { cerrarSesion, solicitarApi } from "./api.js";

// El token CSRF solo existe con el acceso real; en desarrollo la ruta no está y responde 404.
async function consultarAcceso() {
  try {
    const respuesta = await fetch("/api/acceso/csrf", {
      credentials: "same-origin", cache: "no-store", headers: { Accept: "application/json" }
    });
    if (respuesta.status === 404) return { real: false, token: null };
    const datos = respuesta.ok ? await respuesta.json() : null;
    return { real: true, token: datos?.token ?? null };
  } catch {
    return { real: false, token: null };
  }
}

// Como solicitarApi, añadiendo el token CSRF a las peticiones que cambian datos.
export async function peticion(ruta, opciones = {}) {
  if (!opciones.method || opciones.method === "GET") {
    return solicitarApi(ruta, opciones);
  }

  const { token } = await consultarAcceso();
  const headers = token ? { "X-CSRF-TOKEN": token } : {};
  return solicitarApi(ruta, { ...opciones, headers });
}

// Sin sesión: se va al login de Tajamar o, en desarrollo, se pide el usuario de prueba.
export async function pedirSesion(aviso, formularioPrueba) {
  const { real } = await consultarAcceso();
  if (real) {
    location.replace("/login.html");
    return;
  }

  formularioPrueba.hidden = false;
  aviso.textContent = "Inicia sesión para continuar.";
  aviso.hidden = false;
  aviso.classList.remove("hidden");
}

// "Salir" cierra la sesión de verdad; el enlace solo, sin esto, únicamente abría el login.
document.querySelector('header a[title="Cerrar sesión"]')?.addEventListener("click", async evento => {
  evento.preventDefault();
  // Al salir, este dispositivo deja de recibir las notificaciones de la cuenta.
  try {
    const registro = await navigator.serviceWorker?.getRegistration();
    await (await registro?.pushManager?.getSubscription())?.unsubscribe();
  } catch {
    // Si falla, se cierra la sesión igualmente.
  }
  const { real } = await consultarAcceso();
  if (!real) {
    cerrarSesion();
    location.reload();
    return;
  }

  try {
    await peticion("/api/acceso/sesion", { method: "DELETE" });
  } catch (error) {
    // Un 401 significa que ya no había sesión.
    if (error.status !== 401) {
      alert("No se pudo cerrar la sesión. Vuelve a intentarlo.");
      return;
    }
  }
  location.assign("/login.html");
});
