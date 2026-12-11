// Helpers comunes de UI y SignalR para evitar duplicación entre pantallas.
import {
  cerrarSesion,
  iniciarSesionDesarrollo,
  obtenerSesion,
  obtenerToken
} from "./api.js";

export function mostrarAviso(elemento, tipo, mensaje) {
  if (!elemento) {
    return;
  }

  if (!mensaje) {
    elemento.textContent = "";
    elemento.className = "aviso oculto";
    return;
  }

  elemento.textContent = mensaje;
  const claseTipo =
    tipo === "error" ? "aviso-error" : tipo === "ok" ? "aviso-ok" : "aviso-info";
  elemento.className = `aviso ${claseTipo}`;
}

export function formatearFecha(iso) {
  if (!iso) {
    return "Sin fecha";
  }

  const fecha = new Date(iso);
  if (Number.isNaN(fecha.getTime())) {
    return String(iso);
  }

  return new Intl.DateTimeFormat("es-ES", {
    dateStyle: "medium",
    timeStyle: "short"
  }).format(fecha);
}

export function crearElementoTexto(etiqueta, texto, clase = "") {
  const el = document.createElement(etiqueta);
  if (clase) {
    el.className = clase;
  }
  el.textContent = texto ?? "";
  return el;
}

export function vincularBarraSesion({
  formulario,
  inputUsuarioId,
  botonCerrar,
  estadoElemento,
  avisoElemento,
  alCambiarSesion
}) {
  const pintarEstado = () => {
    const sesion = obtenerSesion();
    if (sesion) {
      estadoElemento.textContent = `Sesión activa · Usuario #${sesion.usuarioId}`;
      inputUsuarioId.value = String(sesion.usuarioId);
      botonCerrar.disabled = false;
    } else {
      estadoElemento.textContent = "Sin sesión iniciada";
      botonCerrar.disabled = true;
    }
  };

  formulario.addEventListener("submit", async evento => {
    evento.preventDefault();
    mostrarAviso(avisoElemento, "info", "");
    try {
      const sesion = await iniciarSesionDesarrollo(inputUsuarioId.value);
      pintarEstado();
      mostrarAviso(avisoElemento, "ok", `Sesión iniciada como usuario #${sesion.usuarioId}.`);
      await alCambiarSesion(sesion);
    } catch (error) {
      mostrarAviso(avisoElemento, "error", error.message);
    }
  });

  botonCerrar.addEventListener("click", async () => {
    cerrarSesion();
    pintarEstado();
    mostrarAviso(avisoElemento, "info", "Sesión cerrada en este navegador.");
    await alCambiarSesion(null);
  });

  pintarEstado();
  return { pintarEstado };
}

export async function conectarHubReservas({
  alCambiarEstado,
  alReconectar,
  manejadores = {}
}) {
  const token = obtenerToken();
  if (!token || typeof window.signalR === "undefined") {
    alCambiarEstado?.(
      typeof window.signalR === "undefined"
        ? "Cliente SignalR no disponible (modo HTTP)."
        : "Sin sesión para tiempo real."
    );
    return null;
  }

  const conexion = new window.signalR.HubConnectionBuilder()
    .withUrl("/hubs/reservas", {
      accessTokenFactory: () => obtenerToken() ?? ""
    })
    .withAutomaticReconnect()
    .build();

  for (const [evento, callback] of Object.entries(manejadores)) {
    conexion.on(evento, callback);
  }

  conexion.onreconnecting(() => {
    alCambiarEstado?.("Conexión en tiempo real interrumpida. Reconectando...");
  });

  conexion.onreconnected(async () => {
    alCambiarEstado?.("Tiempo real reconectado. Sincronizando estado...");
    if (alReconectar) {
      await alReconectar();
    }
    alCambiarEstado?.("Tiempo real conectado (/hubs/reservas).");
  });

  conexion.onclose(() => {
    alCambiarEstado?.("Tiempo real desconectado.");
  });

  try {
    await conexion.start();
    alCambiarEstado?.("Tiempo real conectado (/hubs/reservas).");
    return conexion;
  } catch {
    alCambiarEstado?.("No se pudo conectar por WebSocket; usa recarga HTTP.");
    return null;
  }
}
