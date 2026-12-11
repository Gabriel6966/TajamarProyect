// Historial paginado, envío con límite visible, acciones independientes por solicitud y SignalR.
import {
  aceptarSolicitud,
  cancelarReserva,
  cargarEstadoMovilidad,
  consultarAvisosCierres,
  consultarConversacion,
  consultarSolicitud,
  enviarMensaje,
  obtenerSesion,
  rechazarSolicitud,
  registrarConversacionEnSesion,
  registrarSolicitudEnSesion,
  retirarSolicitud
} from "./api.js";
import {
  conectarHubReservas,
  crearElementoTexto,
  formatearFecha,
  mostrarAviso,
  vincularBarraSesion
} from "./ui.js";

const LONGITUD_MAXIMA_MENSAJE = 1000;

const avisoGlobal = document.getElementById("aviso-global");
const estadoTiempoReal = document.getElementById("estado-tiempo-real");
const selectorConversacionesEl = document.getElementById("selector-conversaciones");
const avisoSoloLecturaEl = document.getElementById("aviso-solo-lectura");
const listaMensajesEl = document.getElementById("lista-mensajes");
const btnCargarAnteriores = document.getElementById("btn-cargar-anteriores");
const btnRecargarChat = document.getElementById("btn-recargar-chat");
const inputMensaje = document.getElementById("input-mensaje");
const contadorMensaje = document.getElementById("contador-mensaje");
const btnEnviarMensaje = document.getElementById("btn-enviar-mensaje");
const inputConversacionId = document.getElementById("input-conversacion-id");
const listaSolicitudesEl = document.getElementById("lista-solicitudes");
const listaAvisosEl = document.getElementById("lista-avisos");

let conversacionActivaId = null;
let estadoConversacion = null;
let mensajesActuales = [];
let conexionHub = null;

function actualizarContador() {
  const longitud = inputMensaje.value.length;
  contadorMensaje.textContent = `${longitud} / ${LONGITUD_MAXIMA_MENSAJE} caracteres`;
}

function renderizarSelectorConversaciones() {
  selectorConversacionesEl.replaceChildren();
  const { conversaciones } = cargarEstadoMovilidad();

  for (const item of conversaciones.slice(0, 8)) {
    const boton = crearElementoTexto("button", item.etiqueta ?? `Chat #${item.conversacionId}`, "boton boton-secundario");
    boton.type = "button";
    boton.addEventListener("click", () => abrirConversacion(item.conversacionId));
    selectorConversacionesEl.appendChild(boton);
  }
}

function renderizarMensajes() {
  listaMensajesEl.replaceChildren();

  if (!estadoConversacion) {
    listaMensajesEl.appendChild(
      crearElementoTexto(
        "p",
        "Selecciona o introduce un ID de conversación para consultar su historial.",
        "texto-suave"
      )
    );
    avisoSoloLecturaEl.classList.add("oculto");
    btnCargarAnteriores.disabled = true;
    btnRecargarChat.disabled = true;
    btnEnviarMensaje.disabled = true;
    inputMensaje.disabled = true;
    return;
  }

  btnRecargarChat.disabled = false;
  btnCargarAnteriores.disabled = !estadoConversacion.hayMasAnteriores;

  const soloLectura = Boolean(estadoConversacion.escrituraCerrada);
  avisoSoloLecturaEl.classList.toggle("oculto", !soloLectura);
  btnEnviarMensaje.disabled = soloLectura;
  inputMensaje.disabled = soloLectura;

  if (mensajesActuales.length === 0) {
    listaMensajesEl.appendChild(
      crearElementoTexto("p", "Todavía no hay mensajes en esta conversación.", "texto-suave")
    );
    return;
  }

  const sesion = obtenerSesion();
  for (const msg of mensajesActuales) {
    const propio = sesion && msg.autorId === sesion.usuarioId;
    const burbuja = document.createElement("div");
    burbuja.className = propio ? "mensaje-burbuja propio" : "mensaje-burbuja";

    const meta = crearElementoTexto(
      "div",
      `Usuario #${msg.autorId} · ${formatearFecha(msg.enviadoEn)}`,
      "mensaje-meta"
    );
    const cuerpo = crearElementoTexto("div", msg.texto);
    burbuja.append(meta, cuerpo);
    listaMensajesEl.appendChild(burbuja);
  }
}

async function abrirConversacion(conversacionId) {
  if (!obtenerSesion() || !conversacionId) {
    return;
  }

  conversacionActivaId = Number(conversacionId);
  inputConversacionId.value = String(conversacionActivaId);

  try {
    const datos = await consultarConversacion(conversacionActivaId, { limite: 50 });
    estadoConversacion = datos;
    mensajesActuales = Array.isArray(datos.mensajes) ? datos.mensajes : [];

    registrarConversacionEnSesion({
      conversacionId: datos.id,
      etiqueta: datos.trayectoId
        ? `Grupo #${datos.id} · Trayecto #${datos.trayectoId}`
        : `Privado #${datos.id} · Solicitud #${datos.solicitudId ?? "?"}`,
      trayectoId: datos.trayectoId ?? null,
      solicitudId: datos.solicitudId ?? null
    });
    renderizarSelectorConversaciones();
    renderizarMensajes();
  } catch (error) {
    estadoConversacion = null;
    mensajesActuales = [];
    renderizarMensajes();
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

async function cargarMensajesAnteriores() {
  if (!conversacionActivaId || !estadoConversacion?.siguienteCursorId) {
    return;
  }

  try {
    const datos = await consultarConversacion(conversacionActivaId, {
      antesDeId: estadoConversacion.siguienteCursorId,
      limite: 50
    });
    const idsExistentes = new Set(mensajesActuales.map(m => m.id));
    const nuevosAnteriores = (datos.mensajes ?? []).filter(m => !idsExistentes.has(m.id));
    mensajesActuales = [...nuevosAnteriores, ...mensajesActuales];
    estadoConversacion = {
      ...datos,
      mensajes: mensajesActuales
    };
    renderizarMensajes();
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

async function renderizarSolicitudes() {
  listaSolicitudesEl.replaceChildren();
  const { solicitudes } = cargarEstadoMovilidad();

  if (!obtenerSesion()) {
    listaSolicitudesEl.appendChild(
      crearElementoTexto("li", "Conecta una sesión para consultar o resolver solicitudes.", "texto-suave")
    );
    return;
  }

  if (solicitudes.length === 0) {
    listaSolicitudesEl.appendChild(
      crearElementoTexto(
        "li",
        "No hay solicitudes registradas en esta sesión. Introduce Trayecto ID y Solicitud ID arriba para cargar una.",
        "texto-suave"
      )
    );
    return;
  }

  for (const entrada of solicitudes) {
    const li = document.createElement("li");
    li.className = "item-lista";

    let detalle = null;
    let errorAcceso = null;
    try {
      detalle = await consultarSolicitud(entrada.trayectoId, entrada.solicitudId);
    } catch (error) {
      errorAcceso = error.message;
    }

    const estadoActual = detalle ? detalle.estado : entrada.estado ?? "Desconocido";
    li.appendChild(
      crearElementoTexto(
        "strong",
        `Trayecto #${entrada.trayectoId} · Solicitud #${entrada.solicitudId} · ${estadoActual}`
      )
    );

    if (errorAcceso) {
      li.appendChild(crearElementoTexto("p", errorAcceso, "texto-suave"));
      listaSolicitudesEl.appendChild(li);
      continue;
    }

    const acciones = document.createElement("div");
    acciones.className = "acciones";
    acciones.style.marginTop = ".5rem";

    if (entrada.conversacionId) {
      const btnPrivado = crearElementoTexto("button", `Chat privado #${entrada.conversacionId}`, "boton boton-secundario");
      btnPrivado.type = "button";
      btnPrivado.addEventListener("click", () => abrirConversacion(entrada.conversacionId));
      acciones.appendChild(btnPrivado);
    }

    if (detalle.grupoId) {
      registrarConversacionEnSesion({
        conversacionId: detalle.grupoId,
        etiqueta: `Grupo #${detalle.grupoId} · Trayecto #${entrada.trayectoId}`,
        trayectoId: entrada.trayectoId,
        solicitudId: null
      });
      renderizarSelectorConversaciones();
      const btnGrupo = crearElementoTexto("button", `Chat grupo #${detalle.grupoId}`, "boton");
      btnGrupo.type = "button";
      btnGrupo.addEventListener("click", () => abrirConversacion(detalle.grupoId));
      acciones.appendChild(btnGrupo);
    }

    const ejecutarAccion = async (fn, textoOk) => {
      try {
        const res = await fn(entrada.trayectoId, entrada.solicitudId);
        registrarSolicitudEnSesion({
          ...entrada,
          estado: res.estado,
          grupoId: res.grupoId ?? null
        });
        mostrarAviso(avisoGlobal, "ok", `${textoOk} (${res.estado}).`);
        await renderizarSolicitudes();
        if (conversacionActivaId) {
          await abrirConversacion(conversacionActivaId);
        }
      } catch (error) {
        mostrarAviso(avisoGlobal, "error", error.message);
      }
    };

    if (estadoActual === "Pendiente") {
      const btnAceptar = crearElementoTexto("button", "Aceptar", "boton boton-verde");
      btnAceptar.type = "button";
      btnAceptar.addEventListener("click", () =>
        ejecutarAccion(aceptarSolicitud, `Solicitud #${entrada.solicitudId} aceptada`)
      );

      const btnRechazar = crearElementoTexto("button", "Rechazar", "boton boton-peligro");
      btnRechazar.type = "button";
      btnRechazar.addEventListener("click", () =>
        ejecutarAccion(rechazarSolicitud, `Solicitud #${entrada.solicitudId} rechazada`)
      );

      const btnRetirar = crearElementoTexto("button", "Retirar", "boton boton-secundario");
      btnRetirar.type = "button";
      btnRetirar.addEventListener("click", () =>
        ejecutarAccion(retirarSolicitud, `Solicitud #${entrada.solicitudId} retirada`)
      );

      acciones.append(btnAceptar, btnRechazar, btnRetirar);
    } else if (estadoActual === "Aceptada") {
      const btnCancelarReserva = crearElementoTexto("button", "Cancelar reserva", "boton boton-peligro");
      btnCancelarReserva.type = "button";
      btnCancelarReserva.addEventListener("click", () =>
        ejecutarAccion(cancelarReserva, `Reserva #${entrada.solicitudId} cancelada`)
      );
      acciones.appendChild(btnCancelarReserva);
    }

    li.appendChild(acciones);
    listaSolicitudesEl.appendChild(li);
  }
}

async function cargarAvisos() {
  listaAvisosEl.replaceChildren();
  if (!obtenerSesion()) {
    listaAvisosEl.appendChild(
      crearElementoTexto("li", "Conecta una sesión para consultar avisos.", "texto-suave")
    );
    return;
  }

  try {
    const avisos = await consultarAvisosCierres();
    if (!Array.isArray(avisos) || avisos.length === 0) {
      listaAvisosEl.appendChild(
        crearElementoTexto("li", "No hay avisos de cierre o cancelación.", "texto-suave")
      );
      return;
    }

    for (const aviso of avisos) {
      const li = document.createElement("li");
      li.className = "item-lista";
      li.appendChild(
        crearElementoTexto(
          "strong",
          `Aviso #${aviso.id} · Trayecto #${aviso.trayectoId} · Solicitud #${aviso.solicitudId}`
        )
      );
      li.appendChild(
        crearElementoTexto("p", `Registrado: ${formatearFecha(aviso.creadoEn)}`, "texto-suave")
      );
      listaAvisosEl.appendChild(li);
    }
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

async function iniciarTiempoReal() {
  if (conexionHub) {
    try {
      await conexionHub.stop();
    } catch {
      // Sin efecto.
    }
    conexionHub = null;
  }

  conexionHub = await conectarHubReservas({
    alCambiarEstado: texto => {
      estadoTiempoReal.textContent = texto;
    },
    alReconectar: async () => {
      await Promise.all([
        conversacionActivaId ? abrirConversacion(conversacionActivaId) : Promise.resolve(),
        renderizarSolicitudes(),
        cargarAvisos()
      ]);
    },
    manejadores: {
      MensajePublicado: async evento => {
        if (conversacionActivaId === evento.conversacionId) {
          await abrirConversacion(evento.conversacionId);
        } else {
          mostrarAviso(
            avisoGlobal,
            "info",
            `Nuevo mensaje (#${evento.mensajeId}) en la conversación #${evento.conversacionId}.`
          );
        }
      },
      SolicitudAceptada: async evento => {
        mostrarAviso(
          avisoGlobal,
          "ok",
          `Solicitud #${evento.solicitudId} aceptada. Ya puedes usar el grupo #${evento.grupoId}.`
        );
        await renderizarSolicitudes();
        if (conversacionActivaId) {
          await abrirConversacion(conversacionActivaId);
        }
      },
      SolicitudCerrada: async evento => {
        mostrarAviso(
          avisoGlobal,
          "info",
          `Solicitud #${evento.solicitudId} cerrada en el trayecto #${evento.trayectoId}.`
        );
        await Promise.all([renderizarSolicitudes(), cargarAvisos()]);
        if (conversacionActivaId) {
          await abrirConversacion(conversacionActivaId);
        }
      },
      TrayectoCancelado: async evento => {
        mostrarAviso(
          avisoGlobal,
          "info",
          `El conductor ha cancelado el trayecto #${evento.trayectoId}.`
        );
        await Promise.all([renderizarSolicitudes(), cargarAvisos()]);
        if (conversacionActivaId) {
          await abrirConversacion(conversacionActivaId);
        }
      }
    }
  });
}

document.getElementById("form-abrir-conversacion").addEventListener("submit", async evento => {
  evento.preventDefault();
  mostrarAviso(avisoGlobal, "info", "");
  await abrirConversacion(Number(inputConversacionId.value));
});

btnCargarAnteriores.addEventListener("click", cargarMensajesAnteriores);
btnRecargarChat.addEventListener("click", async () => {
  if (conversacionActivaId) {
    await abrirConversacion(conversacionActivaId);
  }
});

inputMensaje.addEventListener("input", actualizarContador);

document.getElementById("form-enviar-mensaje").addEventListener("submit", async evento => {
  evento.preventDefault();
  if (!conversacionActivaId) {
    return;
  }

  const texto = inputMensaje.value.trim();
  if (!texto) {
    mostrarAviso(avisoGlobal, "error", "Escribe un mensaje antes de enviar.");
    return;
  }
  if (texto.length > LONGITUD_MAXIMA_MENSAJE) {
    mostrarAviso(
      avisoGlobal,
      "error",
      `El mensaje no puede superar los ${LONGITUD_MAXIMA_MENSAJE} caracteres.`
    );
    return;
  }

  mostrarAviso(avisoGlobal, "info", "");
  try {
    await enviarMensaje(conversacionActivaId, texto);
    inputMensaje.value = "";
    actualizarContador();
    await abrirConversacion(conversacionActivaId);
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
});

document.getElementById("form-agregar-solicitud").addEventListener("submit", async evento => {
  evento.preventDefault();
  mostrarAviso(avisoGlobal, "info", "");
  const trayectoId = Number(document.getElementById("sol-trayecto-id").value);
  const solicitudId = Number(document.getElementById("sol-solicitud-id").value);

  try {
    const detalle = await consultarSolicitud(trayectoId, solicitudId);
    registrarSolicitudEnSesion({
      trayectoId,
      solicitudId,
      conversacionId: null,
      estado: detalle.estado
    });
    await renderizarSolicitudes();
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
});

document.getElementById("btn-refrescar-avisos").addEventListener("click", cargarAvisos);

const params = new URLSearchParams(window.location.search);
const paramConv = Number(params.get("conversacionId"));
const paramTrayecto = Number(params.get("trayectoId"));
const paramSolicitud = Number(params.get("solicitudId"));

if (paramTrayecto > 0) {
  document.getElementById("sol-trayecto-id").value = String(paramTrayecto);
}
if (paramSolicitud > 0) {
  document.getElementById("sol-solicitud-id").value = String(paramSolicitud);
}
if (paramTrayecto > 0 && paramSolicitud > 0) {
  registrarSolicitudEnSesion({
    trayectoId: paramTrayecto,
    solicitudId: paramSolicitud,
    conversacionId: paramConv > 0 ? paramConv : null,
    estado: null
  });
}

actualizarContador();
renderizarSelectorConversaciones();

vincularBarraSesion({
  formulario: document.getElementById("form-sesion"),
  inputUsuarioId: document.getElementById("sesion-usuario-id"),
  botonCerrar: document.getElementById("btn-cerrar-sesion"),
  estadoElemento: document.getElementById("estado-sesion"),
  avisoElemento: avisoGlobal,
  alCambiarSesion: async sesion => {
    if (!sesion) {
      estadoConversacion = null;
      mensajesActuales = [];
      renderizarMensajes();
    }
    await Promise.all([
      renderizarSolicitudes(),
      cargarAvisos(),
      iniciarTiempoReal(),
      sesion && conversacionActivaId ? abrirConversacion(conversacionActivaId) : Promise.resolve()
    ]);
  }
});

if (obtenerSesion()) {
  await Promise.all([
    renderizarSolicitudes(),
    cargarAvisos(),
    iniciarTiempoReal(),
    paramConv > 0 ? abrirConversacion(paramConv) : Promise.resolve()
  ]);
} else {
  renderizarMensajes();
  await renderizarSolicitudes();
}
