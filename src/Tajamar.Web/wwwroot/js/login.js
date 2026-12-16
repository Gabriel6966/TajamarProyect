import { dejarDeRecibirPush } from "./push-dispositivo.js";

const formulario = document.querySelector("#acceso-formulario");
const campos = document.querySelector("#acceso-campos");
const usuario = document.querySelector("#acceso-usuario");
const contrasena = document.querySelector("#acceso-contrasena");
const verContrasena = document.querySelector("#acceso-ver");
const entrar = document.querySelector("#acceso-entrar");
const salir = document.querySelector("#acceso-salir");
const titulo = document.querySelector("#acceso-titulo");
const introduccion = document.querySelector("#acceso-intro");
const alerta = document.querySelector("#acceso-error");
const estado = document.querySelector("#acceso-estado");

const tituloInicial = titulo.textContent;
const servicioNoDisponible = "El servicio de acceso no está disponible. Vuelve a intentarlo en unos minutos.";
let solicitudEnCurso = false;

verContrasena.addEventListener("click", () => {
  mostrarContrasena(contrasena.type === "password");
});

usuario.addEventListener("input", () => usuario.setCustomValidity(""));

formulario.addEventListener("submit", async (evento) => {
  evento.preventDefault();
  if (solicitudEnCurso) return;

  if (!usuario.value.trim()) {
    usuario.setCustomValidity("Introduce tu usuario de Tajamar.");
    usuario.reportValidity();
    return;
  }

  comenzar(entrar, "Iniciando sesión.");
  campos.disabled = true;

  let inicioConfirmado = false;
  try {
    const respuesta = await cambiarSesion("POST", {
      userName: usuario.value,
      password: contrasena.value
    });

    switch (respuesta.status) {
      case 204:
        inicioConfirmado = true;
        formulario.reset();
        mostrarSesionIniciada(true);
        location.replace("/index.html");
        break;
      case 401:
        alerta.textContent = "No se pudo iniciar sesión. Revisa tu usuario y contraseña.";
        break;
      case 400:
        alerta.textContent = "No se pudo completar el acceso. Vuelve a intentarlo.";
        break;
      default:
        alerta.textContent = servicioNoDisponible;
    }
  } catch {
    alerta.textContent = servicioNoDisponible;
  } finally {
    contrasena.value = "";
    mostrarContrasena(false);
    campos.disabled = false;
    terminar(entrar);
    if (inicioConfirmado) {
      titulo.focus();
    } else {
      contrasena.focus();
    }
  }
});

salir.addEventListener("click", async () => {
  if (solicitudEnCurso) return;

  comenzar(salir, "Cerrando sesión.");
  let cierreConfirmado = false;
  try {
    const respuesta = await cambiarSesion("DELETE");
    if (respuesta.status === 204) {
      cierreConfirmado = true;
      await dejarDeRecibirPush();
      mostrarSesionIniciada(false);
    }
  } catch {
    // Conserva el botón para poder reintentar un cierre sin confirmar.
  } finally {
    terminar(salir);
    if (cierreConfirmado) {
      estado.textContent = "Has cerrado sesión.";
      usuario.focus();
    } else {
      alerta.textContent = "No se pudo confirmar el cierre de sesión. Vuelve a intentarlo.";
      salir.focus();
    }
  }
});

campos.disabled = false;

function mostrarContrasena(visible) {
  contrasena.type = visible ? "text" : "password";
  verContrasena.setAttribute("aria-label", visible ? "Ocultar contraseña" : "Mostrar contraseña");
}

function mostrarSesionIniciada(iniciada) {
  titulo.textContent = iniciada ? "Sesión iniciada" : tituloInicial;
  introduccion.hidden = iniciada;
  formulario.hidden = iniciada;
  salir.hidden = !iniciada;
}

function comenzar(boton, mensaje) {
  solicitudEnCurso = true;
  alerta.textContent = "";
  estado.textContent = mensaje;
  indicarCarga(boton, true);
}

function terminar(boton) {
  indicarCarga(boton, false);
  estado.textContent = "";
  solicitudEnCurso = false;
}

function indicarCarga(boton, cargando) {
  boton.disabled = cargando;
  boton.querySelector(".acceso-etiqueta").hidden = cargando;
  boton.querySelector(".acceso-progreso").hidden = !cargando;
}

async function cambiarSesion(metodo, datos) {
  const opciones = {
    mode: "same-origin",
    credentials: "same-origin",
    redirect: "error",
    cache: "no-store"
  };
  const csrf = await fetch("/api/acceso/csrf", {
    ...opciones,
    headers: { Accept: "application/json" }
  });
  if (!csrf.ok) throw new Error("Protección de la petición no disponible");

  const { token } = await csrf.json();
  if (typeof token !== "string" || !token) throw new Error("Protección de la petición no disponible");

  const headers = { "X-CSRF-TOKEN": token };
  const peticion = { ...opciones, method: metodo, headers };
  if (datos) {
    headers["Content-Type"] = "application/json";
    peticion.body = JSON.stringify(datos);
  }

  return fetch(formulario.action, peticion);
}
