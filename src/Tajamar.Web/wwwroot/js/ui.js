// Helpers comunes de UI y SignalR para evitar duplicación entre pantallas.
import {
  cerrarSesion,
  iniciarSesionDesarrollo,
  obtenerSesion,
  obtenerToken,
  solicitarApi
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

export function textoAvisoCierre(aviso) {
  if (!aviso.bajaViajero) {
    return `Aviso #${aviso.id} · Trayecto #${aviso.trayectoId} · Solicitud #${aviso.solicitudId}`;
  }
  return aviso.nombreViajeroDesactivado
    ? `La cuenta de ${aviso.nombreViajeroDesactivado} se ha desactivado.`
    : "Se ha desactivado la cuenta de un viajero.";
}

export async function conectarHubReservas({
  usarCookie = false,
  alCambiarEstado,
  alReconectar,
  alDesactivar,
  alCerrar,
  manejadores = {}
}) {
  if (typeof window.signalR === "undefined" || (!usarCookie && !obtenerToken())) {
    alCambiarEstado?.(
      typeof window.signalR === "undefined"
        ? "Cliente SignalR no disponible (modo HTTP)."
        : "Sin sesión para tiempo real."
    );
    return null;
  }

  const opciones = usarCookie
    ? { withCredentials: true }
    : { accessTokenFactory: () => obtenerToken() ?? "" };
  const conexion = new window.signalR.HubConnectionBuilder()
    .withUrl("/hubs/reservas", opciones)
    .withAutomaticReconnect()
    .build();

  let cuentaDesactivada = false;
  let ultimoAviso = 0;
  const mostrarBajaDeViajero = aviso => {
    if (!cuentaDesactivada && aviso?.bajaViajero && aviso.id > ultimoAviso) {
      ultimoAviso = aviso.id;
      mostrarAviso(document.getElementById("aviso-global"), "info", textoAvisoCierre(aviso));
    }
  };

  const consultarBajasDeViajeros = async () => {
    try {
      const avisos = await solicitarApi("/api/avisos/cierres", { requiereAuth: !usarCookie });
      mostrarBajaDeViajero(avisos.find(aviso => aviso.bajaViajero));
    } catch {
      // Si falla la consulta, la conexión aún puede mostrar los avisos en directo.
    }
  };

  conexion.on("ReservaAfectadaPorDesactivacion", mostrarBajaDeViajero);

  const avisosDeBloqueos = new Set();
  conexion.on("ViajeroBloqueadoSeUne", aviso => {
    if (cuentaDesactivada || !Number.isInteger(aviso?.id) || !Number.isInteger(aviso.trayectoId) ||
        avisosDeBloqueos.has(aviso.id)) {
      return;
    }
    avisosDeBloqueos.add(aviso.id);
    mostrarAviso(document.getElementById("aviso-global"), "info",
      `Un viajero al que has bloqueado se ha unido al trayecto #${aviso.trayectoId}.`);
  });

  conexion.on("CuentaDesactivada", aviso => {
    cuentaDesactivada = true;
    const mensaje = typeof aviso?.mensaje === "string" && aviso.mensaje
      ? aviso.mensaje
      : "Tu cuenta se ha desactivado";
    const motivo = typeof aviso?.motivoPublico === "string" ? aviso.motivoPublico.trim() : "";
    mostrarAviso(
      document.getElementById("aviso-global"),
      "error",
      motivo ? `${mensaje}. ${motivo}` : mensaje
    );
    alDesactivar?.();
    return true;
  });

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
    await consultarBajasDeViajeros();
  });

  conexion.onclose(async () => {
    alCambiarEstado?.("Tiempo real desconectado.");
    await alCerrar?.();
  });

  try {
    await conexion.start();
    alCambiarEstado?.("Tiempo real conectado (/hubs/reservas).");
    await consultarBajasDeViajeros();
    return conexion;
  } catch {
    alCambiarEstado?.("No se pudo conectar por WebSocket; usa recarga HTTP.");
    await alCerrar?.();
    return null;
  }
}
