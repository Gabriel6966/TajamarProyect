// Las pantallas de eventos funcionan con el acceso de Tajamar (cookie) y con el de desarrollo.
import { solicitarApi } from "./api.js";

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

// Sin sesión: enlace al login de Tajamar o, en desarrollo, el usuario de prueba.
export async function pedirSesion(aviso, formularioPrueba) {
  const { real } = await consultarAcceso();
  formularioPrueba.hidden = real;
  aviso.textContent = "Inicia sesión para continuar. ";
  if (real) {
    const enlace = document.createElement("a");
    enlace.href = "/login.html";
    enlace.className = "text-light-primary hover:underline";
    enlace.textContent = "Ir a iniciar sesión";
    aviso.append(enlace);
  }
  aviso.hidden = false;
  aviso.classList.remove("hidden");
}
