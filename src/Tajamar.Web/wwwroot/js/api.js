// Cliente común de la API para Tajamar (módulo ES).

const CLAVE_SESION = "tajamar.sesion.v1";
const CLAVE_HISTORIAL_UI = "tajamar.movilidad.ui.v1";

export class ErrorApi extends Error {
  constructor(status, mensaje, detalle = null) {
    super(mensaje);
    this.name = "ErrorApi";
    this.status = status;
    this.detalle = detalle;
  }
}

export function obtenerSesion() {
  try {
    const bruto = sessionStorage.getItem(CLAVE_SESION);
    if (!bruto) {
      return null;
    }

    const sesion = JSON.parse(bruto);
    if (!sesion || typeof sesion.accessToken !== "string" || !sesion.accessToken) {
      return null;
    }

    return sesion;
  } catch {
    return null;
  }
}

export function obtenerToken() {
  return obtenerSesion()?.accessToken ?? null;
}

export function guardarSesion(usuarioId, accessToken) {
  sessionStorage.setItem(
    CLAVE_SESION,
    JSON.stringify({ usuarioId: Number(usuarioId), accessToken })
  );
}

export function cerrarSesion() {
  sessionStorage.removeItem(CLAVE_SESION);
}

export function cargarEstadoMovilidad() {
  try {
    const bruto = sessionStorage.getItem(CLAVE_HISTORIAL_UI);
    if (!bruto) {
      return { solicitudes: [], conversaciones: [] };
    }

    const parsed = JSON.parse(bruto);
    return {
      solicitudes: Array.isArray(parsed?.solicitudes) ? parsed.solicitudes : [],
      conversaciones: Array.isArray(parsed?.conversaciones) ? parsed.conversaciones : []
    };
  } catch {
    return { solicitudes: [], conversaciones: [] };
  }
}

export function registrarSolicitudEnSesion(entrada) {
  const estado = cargarEstadoMovilidad();
  const sinDuplicado = estado.solicitudes.filter(
    item => !(item.trayectoId === entrada.trayectoId && item.solicitudId === entrada.solicitudId)
  );
  sinDuplicado.unshift(entrada);
  estado.solicitudes = sinDuplicado.slice(0, 25);
  if (entrada.conversacionId) {
    registrarConversacionEnLista(estado.conversaciones, {
      conversacionId: entrada.conversacionId,
      etiqueta: `Privado · Trayecto #${entrada.trayectoId} · Solicitud #${entrada.solicitudId}`,
      trayectoId: entrada.trayectoId,
      solicitudId: entrada.solicitudId
    });
  }
  sessionStorage.setItem(CLAVE_HISTORIAL_UI, JSON.stringify(estado));
}

export function registrarConversacionEnSesion(entrada) {
  const estado = cargarEstadoMovilidad();
  registrarConversacionEnLista(estado.conversaciones, entrada);
  sessionStorage.setItem(CLAVE_HISTORIAL_UI, JSON.stringify(estado));
}

function registrarConversacionEnLista(lista, entrada) {
  const idx = lista.findIndex(item => item.conversacionId === entrada.conversacionId);
  if (idx >= 0) {
    lista.splice(idx, 1);
  }
  lista.unshift(entrada);
  if (lista.length > 25) {
    lista.length = 25;
  }
}

function mensajePorDefecto(status) {
  switch (status) {
    case 400:
      return "Los datos enviados no son válidos (400).";
    case 401:
      return "Necesitas iniciar sesión para realizar esta operación (401).";
    case 403:
      return "No tienes permiso para realizar esta acción o tu cuenta está inactiva (403).";
    case 404:
      return "No se encontró el recurso solicitado o no tienes acceso (404).";
    case 409:
      return "La operación entra en conflicto con el estado actual (409).";
    default:
      return `Error inesperado del servidor (${status}).`;
  }
}

export async function solicitarApi(ruta, opciones = {}) {
  const { method = "GET", body = undefined, requiereAuth = true } = opciones;
  const headers = new Headers(opciones.headers ?? {});

  if (requiereAuth) {
    const token = obtenerToken();
    if (token) {
      headers.set("Authorization", `Bearer ${token}`);
    }
  }

  // Con la cuenta de Tajamar los cambios necesitan CSRF; en desarrollo esa ruta no existe (404).
  if (method !== "GET" && ruta.startsWith("/api/trayectos") && !headers.has("X-CSRF-TOKEN")) {
    try {
      const csrf = await fetch("/api/acceso/csrf", { cache: "no-store", headers: { Accept: "application/json" } });
      if (csrf.ok) {
        headers.set("X-CSRF-TOKEN", (await csrf.json()).token);
      }
    } catch {
      // Sin conexión: la petición principal informará del error.
    }
  }

  let cuerpo = body;
  if (body !== undefined && typeof body !== "string" && !(body instanceof FormData)) {
    headers.set("Content-Type", "application/json");
    cuerpo = JSON.stringify(body);
  }

  let respuesta;
  try {
    respuesta = await fetch(ruta, { method, headers, body: cuerpo });
  } catch {
    throw new ErrorApi(0, "No se pudo conectar con el servidor.");
  }

  const texto = await respuesta.text();
  let datos = null;
  if (texto) {
    try {
      datos = JSON.parse(texto);
    } catch {
      datos = texto;
    }
  }

  if (!respuesta.ok) {
    const mensajeServidor =
      datos && typeof datos === "object"
        ? datos.mensaje ?? datos.Mensaje ?? datos.title ?? null
        : null;
    const mensaje = mensajeServidor
      ? `${mensajeServidor} (${respuesta.status})`
      : mensajePorDefecto(respuesta.status);
    throw new ErrorApi(respuesta.status, mensaje, datos);
  }

  return datos;
}

export async function iniciarSesionDesarrollo(usuarioId) {
  const id = Number(usuarioId);
  if (!Number.isInteger(id) || id <= 0) {
    throw new ErrorApi(400, "Introduce un identificador de usuario válido.");
  }

  const datos = await solicitarApi("/api/desarrollo/sesion", {
    method: "POST",
    body: { usuarioId: id },
    requiereAuth: false
  });
  guardarSesion(id, datos.accessToken);
  return { usuarioId: id, accessToken: datos.accessToken };
}

export function buscarTrayectos(filtros = {}) {
  const params = new URLSearchParams();
  for (const [clave, valor] of Object.entries(filtros)) {
    if (valor !== undefined && valor !== null && valor !== "") {
      params.set(clave, String(valor));
    }
  }
  const query = params.toString();
  return solicitarApi(query ? `/api/trayectos?${query}` : "/api/trayectos");
}

export function consultarTrayecto(trayectoId) {
  return solicitarApi(`/api/trayectos/${Number(trayectoId)}`);
}

export function publicarTrayecto(payload) {
  return solicitarApi("/api/trayectos", { method: "POST", body: payload });
}

export function cancelarTrayecto(trayectoId) {
  return solicitarApi(`/api/trayectos/${Number(trayectoId)}/cancelar`, { method: "POST" });
}

export function crearSolicitud(trayectoId, aviso = undefined) {
  return solicitarApi(`/api/trayectos/${Number(trayectoId)}/solicitudes`, {
    method: "POST",
    body: aviso ? { aviso } : undefined
  });
}

export function consentirBloqueosEnTrayecto(trayectoId, aviso) {
  return solicitarApi(`/api/trayectos/${Number(trayectoId)}/consentimientos-bloqueo`, {
    method: "PUT",
    body: { aviso }
  });
}

export function consultarSolicitud(trayectoId, solicitudId) {
  return solicitarApi(`/api/trayectos/${Number(trayectoId)}/solicitudes/${Number(solicitudId)}`);
}

export function aceptarSolicitud(trayectoId, solicitudId) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/solicitudes/${Number(solicitudId)}/aceptar`,
    { method: "POST" }
  );
}

export function rechazarSolicitud(trayectoId, solicitudId) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/solicitudes/${Number(solicitudId)}/rechazar`,
    { method: "POST" }
  );
}

export function retirarSolicitud(trayectoId, solicitudId) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/solicitudes/${Number(solicitudId)}/retirar`,
    { method: "POST" }
  );
}

export function cancelarReserva(trayectoId, solicitudId) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/solicitudes/${Number(solicitudId)}/cancelar`,
    { method: "POST" }
  );
}

export function proponerParada(trayectoId, solicitudId, payload) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/solicitudes/${Number(solicitudId)}/paradas`,
    { method: "POST", body: payload }
  );
}

export function aceptarParada(trayectoId, paradaId) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/paradas/${Number(paradaId)}/aceptar`,
    { method: "POST" }
  );
}

export function rechazarParada(trayectoId, paradaId) {
  return solicitarApi(
    `/api/trayectos/${Number(trayectoId)}/paradas/${Number(paradaId)}/rechazar`,
    { method: "POST" }
  );
}

export function consultarAvisosCierres() {
  return solicitarApi("/api/avisos/cierres");
}

export function consultarConversacion(conversacionId, { antesDeId = null, limite = 50 } = {}) {
  const params = new URLSearchParams();
  if (antesDeId) {
    params.set("antesDeId", String(antesDeId));
  }
  if (limite) {
    params.set("limite", String(limite));
  }
  const query = params.toString();
  return solicitarApi(
    query
      ? `/api/conversaciones/${Number(conversacionId)}?${query}`
      : `/api/conversaciones/${Number(conversacionId)}`
  );
}

export function enviarMensaje(conversacionId, texto) {
  return solicitarApi(`/api/conversaciones/${Number(conversacionId)}/mensajes`, {
    method: "POST",
    body: { texto }
  });
}
