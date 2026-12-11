// Lógica de inicio y cierre de sesión de desarrollo en login.html.
import {
  cerrarSesion,
  consultarSesionActual,
  iniciarSesionDesarrollo,
  obtenerToken
} from "./api.js";

const form = document.getElementById("login-form");
const inputUsuarioId = document.getElementById("usuario-id-input");
const submitBtn = document.getElementById("submit-btn");
const errorBox = document.getElementById("auth-error");
const errorMsg = document.getElementById("auth-error-msg");
const sessionBox = document.getElementById("auth-session");
const sessionMsg = document.getElementById("auth-session-msg");
const logoutBtn = document.getElementById("logout-btn");

function mostrarError(mensaje) {
  if (!mensaje) {
    errorBox.classList.add("hidden");
    errorMsg.textContent = "";
    return;
  }

  errorMsg.textContent = mensaje;
  errorBox.classList.remove("hidden");
}

function mostrarSesionActiva(datos) {
  if (!datos) {
    sessionBox.classList.add("hidden");
    sessionMsg.textContent = "";
    return;
  }

  sessionMsg.textContent = `Sesión activa: ${datos.nombre} (Usuario #${datos.usuarioId})`;
  sessionBox.classList.remove("hidden");
}

async function sincronizarSesion() {
  if (!obtenerToken()) {
    mostrarSesionActiva(null);
    return;
  }

  try {
    const actual = await consultarSesionActual();
    mostrarSesionActiva(actual);
  } catch {
    cerrarSesion();
    mostrarSesionActiva(null);
  }
}

form.addEventListener("submit", async evento => {
  evento.preventDefault();
  mostrarError("");
  submitBtn.disabled = true;

  try {
    await iniciarSesionDesarrollo(inputUsuarioId.value);
    const actual = await consultarSesionActual();
    mostrarSesionActiva(actual);

    const destino = new URLSearchParams(window.location.search).get("next");
    if (destino && destino.startsWith("/") && !destino.startsWith("//")) {
      window.location.assign(destino);
    }
  } catch (error) {
    mostrarSesionActiva(null);
    mostrarError(error.message);
  } finally {
    submitBtn.disabled = false;
  }
});

logoutBtn.addEventListener("click", () => {
  cerrarSesion();
  mostrarSesionActiva(null);
  mostrarError("");
});

await sincronizarSesion();
