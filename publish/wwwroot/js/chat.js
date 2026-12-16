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
  retirarSolicitud,
  solicitarApi
} from "./api.js";
import "./sesion.js";
import {
  conectarHubReservas,
  crearElementoTexto,
  formatearFecha,
  mostrarAviso,
  textoAvisoCierre,
  vincularBarraSesion
} from "./ui.js";

const LONGITUD_MAXIMA_MENSAJE = 1000;

const avisoGlobal = document.getElementById("aviso-global");
const estadoSesion = document.getElementById("estado-sesion");
const irAlLogin = document.getElementById("chat-ir-login");
const estadoTiempoReal = document.getElementById("estado-tiempo-real");
const tituloConversacionEl = document.getElementById("titulo-conversacion");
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
const dialogoDenuncia = document.getElementById("dialogo-denuncia");
const formDenuncia = document.getElementById("form-denuncia");
const categoriaDenuncia = document.getElementById("categoria-denuncia");
const campoComentarioDenuncia = document.getElementById("campo-comentario-denuncia");
const comentarioDenuncia = document.getElementById("comentario-denuncia");
const enviarDenuncia = document.getElementById("enviar-denuncia");
const errorDenuncia = document.getElementById("error-denuncia");
const btnBloquear = document.getElementById("btn-bloquear-privado");
const btnOcultar = document.getElementById("btn-ocultar-privado");
const misBloqueos = document.getElementById("mis-bloqueos");
const listaBloqueados = document.getElementById("lista-bloqueados");

let conversacionActivaId = null;
let estadoConversacion = null;
let mensajesActuales = [];
let conexionHub = null;
let modoChat;
let sesionReal;
let cuentaDesactivada = false;
let denunciaActiva = null;
let ocultasDelPiloto = new Set();

function sesionDelChat() {
  return modoChat === "piloto" ? obtenerSesion() : sesionReal;
}

function solicitarChatReal(ruta, opciones) {
  return solicitarApi(ruta, { ...opciones, requiereAuth: false });
}

function leerConversacion(conversacionId, opciones) {
  if (modoChat === "piloto") {
    return consultarConversacion(conversacionId, opciones);
  }

  const parametros = new URLSearchParams({ limite: opciones.limite });
  if (opciones.antesDeId) {
    parametros.set("antesDeId", opciones.antesDeId);
  }
  return solicitarChatReal(`/api/conversaciones/${conversacionId}?${parametros}`);
}

function perderAcceso() {
  if (dialogoDenuncia.open) dialogoDenuncia.close();
  sesionReal = null;
  limpiarControlesModeracion();
  conversacionActivaId = null;
  estadoConversacion = null;
  mensajesActuales = [];
  inputMensaje.value = "";
  document.getElementById("acciones-solicitud").classList.add("oculto");
  estadoSesion.textContent = "Acceso al chat no disponible";
  irAlLogin.classList.remove("oculto");
  actualizarContador();
  renderizarSelectorConversaciones();
  renderizarMensajes();
}

function mostrarErrorChat(error) {
  if (modoChat === "real" && (error.status === 401 || error.status === 403)) {
    perderAcceso();
  }
  if (!cuentaDesactivada) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

function actualizarContador() {
  const longitud = inputMensaje.value.length;
  contadorMensaje.textContent = `${longitud} / ${LONGITUD_MAXIMA_MENSAJE} caracteres`;
}

function etiquetaConversacion(item) {
  if (!item) return "Conversación";
  if (item.etiqueta) return item.etiqueta;
  if (item.solicitudId) {
    const tid = item.solicitudTrayectoId ?? item.trayectoId;
    return tid ? `Privado · Trayecto #${tid}` : `Privado · Solicitud #${item.solicitudId}`;
  }
  if (item.trayectoId) {
    return `Chat grupal · Trayecto #${item.trayectoId}`;
  }
  if (item.equipoId) {
    return `Chat equipo #${item.equipoId}`;
  }
  return `Chat #${item.conversacionId ?? item.id}`;
}

function renderizarSelectorConversaciones() {
  selectorConversacionesEl.replaceChildren();
  let conversaciones = sesionReal?.conversaciones ?? [];
  if (modoChat === "piloto") {
    if (!obtenerSesion()) return;
    conversaciones = cargarEstadoMovilidad().conversaciones
      .filter(item => !ocultasDelPiloto.has(item.conversacionId)).slice(0, 8);
  }

  for (const item of conversaciones) {
    const activa = item.conversacionId === conversacionActivaId;
    const boton = crearElementoTexto(
      "button",
      etiquetaConversacion(item),
      activa ? "boton" : "boton boton-secundario"
    );
    boton.type = "button";
    boton.setAttribute("aria-pressed", String(activa));
    boton.addEventListener("click", () => abrirConversacion(item.conversacionId));
    selectorConversacionesEl.appendChild(boton);
  }
}

function renderizarMensajes() {
  const privado = Boolean(estadoConversacion?.solicitudId);
  btnBloquear.classList.toggle("oculto", !privado);
  btnOcultar.classList.toggle("oculto", !privado);
  misBloqueos.classList.toggle("oculto", !sesionDelChat());
  tituloConversacionEl.textContent = estadoConversacion
    ? etiquetaConversacion(estadoConversacion)
    : "Conversación activa";
  listaMensajesEl.replaceChildren();

  if (!estadoConversacion) {
    let mensaje = "Selecciona una conversación para consultar su historial.";
    if (modoChat === "piloto") {
      mensaje = "Selecciona o introduce un ID de conversación para consultar su historial.";
    } else if (sesionReal?.conversaciones.length === 0) {
      mensaje = "Todavía no tienes conversaciones disponibles.";
    }
    listaMensajesEl.appendChild(crearElementoTexto("p", mensaje, "texto-suave"));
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

  const sesion = sesionDelChat();
  const autores = estadoConversacion.autores ?? {};
  for (const msg of mensajesActuales) {
    const propio = sesion && msg.autorId === sesion.usuarioId;
    const burbuja = document.createElement("div");
    burbuja.className = propio ? "mensaje-burbuja propio" : "mensaje-burbuja";

    const nombreAutor = autores[msg.autorId] || `Usuario #${msg.autorId}`;
    const meta = crearElementoTexto(
      "div",
      `${nombreAutor} · ${formatearFecha(msg.enviadoEn)}`,
      "mensaje-meta"
    );
    const cuerpo = crearElementoTexto("div", msg.texto);
    if (sesion && !propio) {
      cuerpo.id = `mensaje-chat-${msg.id}`;
      const denunciar = crearElementoTexto("button", "Denunciar", "denunciar-mensaje");
      denunciar.type = "button";
      denunciar.setAttribute("aria-describedby", cuerpo.id);
      denunciar.addEventListener("click", () => abrirDenuncia(msg.id, denunciar));
      meta.appendChild(denunciar);
    }
    burbuja.append(meta, cuerpo);
    listaMensajesEl.appendChild(burbuja);
  }
}

async function abrirConversacion(conversacionId) {
  if (!sesionDelChat() || !conversacionId) {
    return;
  }

  const id = Number(conversacionId);
  conversacionActivaId = id;
  inputConversacionId.value = String(id);

  try {
    const datos = await leerConversacion(id, { limite: 50 });
    if (!sesionDelChat() || conversacionActivaId !== id) {
      return;
    }
    estadoConversacion = datos;
    mensajesActuales = Array.isArray(datos.mensajes) ? datos.mensajes : [];

    if (modoChat === "piloto") {
      registrarConversacionEnSesion({
        conversacionId: datos.id,
        etiqueta: etiquetaConversacion(datos),
        trayectoId: datos.trayectoId ?? datos.solicitudTrayectoId ?? null,
        solicitudId: datos.solicitudId ?? null
      });
    }
    renderizarSelectorConversaciones();
    renderizarMensajes();
    await renderizarAccionesSolicitud(id);
  } catch (error) {
    if (conversacionActivaId === id) {
      estadoConversacion = null;
      mensajesActuales = [];
      renderizarMensajes();
      document.getElementById("acciones-solicitud").classList.add("oculto");
    }
    mostrarErrorChat(error);
  }
}

// Con la cuenta de Tajamar, la solicitud se resuelve desde su chat privado.
async function renderizarAccionesSolicitud(id) {
  const contenedor = document.getElementById("acciones-solicitud");
  contenedor.replaceChildren();
  contenedor.classList.add("oculto");
  const chat = estadoConversacion;
  if (modoChat !== "real" || !chat?.solicitudId || !chat.solicitudTrayectoId) return;

  let detalle;
  try {
    detalle = await solicitarChatReal(
      `/api/trayectos/${chat.solicitudTrayectoId}/solicitudes/${chat.solicitudId}`);
  } catch (error) {
    mostrarErrorChat(error);
    return;
  }
  if (conversacionActivaId !== id) return;

  const acciones = [];
  if (detalle.estado === "Pendiente" && chat.esConductor) {
    acciones.push(["Aceptar solicitud", "boton boton-verde", aceptarSolicitud],
      ["Rechazar", "boton boton-peligro", rechazarSolicitud]);
  } else if (detalle.estado === "Pendiente") {
    acciones.push(["Retirar mi solicitud", "boton boton-secundario", retirarSolicitud]);
  } else if (detalle.estado === "Aceptada" && !chat.esConductor) {
    acciones.push(["Cancelar mi reserva", "boton boton-peligro", cancelarReserva]);
  }

  contenedor.replaceChildren(crearElementoTexto("span", `Solicitud: ${detalle.estado}`, "insignia"));
  contenedor.classList.remove("oculto");
  for (const [texto, clase, accion] of acciones) {
    const boton = crearElementoTexto("button", texto, clase);
    boton.type = "button";
    boton.addEventListener("click", async () => {
      boton.disabled = true;
      try {
        const res = await accion(chat.solicitudTrayectoId, chat.solicitudId);
        mostrarAviso(avisoGlobal, "ok", `Solicitud actualizada: ${res.estado}.`);
        await recargarChatReal();
      } catch (error) {
        boton.disabled = false;
        mostrarAviso(avisoGlobal, "error", error.message);
      }
    });
    contenedor.appendChild(boton);
  }
}

// Vuelve a pedir la lista (puede haber un chat de grupo nuevo) y el chat abierto.
async function recargarChatReal() {
  if (!sesionReal) return;
  try {
    sesionReal = await solicitarChatReal("/api/conversaciones");
  } catch (error) {
    mostrarErrorChat(error);
    return;
  }
  renderizarSelectorConversaciones();
  if (conversacionActivaId) {
    await abrirConversacion(conversacionActivaId);
  }
}

async function cargarMensajesAnteriores() {
  if (!sesionDelChat() || !conversacionActivaId || !estadoConversacion?.siguienteCursorId) {
    return;
  }

  const id = conversacionActivaId;
  try {
    const datos = await leerConversacion(id, {
      antesDeId: estadoConversacion.siguienteCursorId,
      limite: 50
    });
    if (!sesionDelChat() || conversacionActivaId !== id) {
      return;
    }
    const idsExistentes = new Set(mensajesActuales.map(m => m.id));
    const nuevosAnteriores = (datos.mensajes ?? []).filter(m => !idsExistentes.has(m.id));
    mensajesActuales = [...nuevosAnteriores, ...mensajesActuales];
    estadoConversacion = {
      ...datos,
      autores: { ...(estadoConversacion.autores ?? {}), ...(datos.autores ?? {}) },
      mensajes: mensajesActuales
    };
    renderizarMensajes();
  } catch (error) {
    mostrarErrorChat(error);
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
          textoAvisoCierre(aviso)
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

  const accesoReal = modoChat === "real";
  conexionHub = await conectarHubReservas({
    usarCookie: accesoReal,
    alCambiarEstado: texto => {
      estadoTiempoReal.textContent = texto;
    },
    alDesactivar: accesoReal ? () => {
      cuentaDesactivada = true;
      perderAcceso();
    } : undefined,
    alCerrar: accesoReal ? async () => {
      if (!sesionReal) return;
      try {
        await solicitarChatReal("/api/conversaciones");
      } catch (error) {
        if (error.status === 401 || error.status === 403) mostrarErrorChat(error);
      }
    } : undefined,
    alReconectar: async () => {
      const peticiones = [];
      if (conversacionActivaId) peticiones.push(abrirConversacion(conversacionActivaId));
      if (!accesoReal) peticiones.push(renderizarSolicitudes(), cargarAvisos());
      await Promise.all(peticiones);
    },
    manejadores: {
      MensajePublicado: async evento => {
        if (!sesionDelChat()) return;
        if (conversacionActivaId === evento.conversacionId) {
          await abrirConversacion(evento.conversacionId);
        } else {
          const lista = modoChat === "piloto"
            ? cargarEstadoMovilidad().conversaciones
            : (sesionReal?.conversaciones ?? []);
          const encontrada = lista.find(c => c.conversacionId === evento.conversacionId);
          const destino = encontrada ? etiquetaConversacion(encontrada) : `la conversación #${evento.conversacionId}`;
          mostrarAviso(
            avisoGlobal,
            "info",
            `Nuevo mensaje en ${destino}.`
          );
        }
      },
      SolicitudAceptada: async evento => {
        if (accesoReal) {
          await recargarChatReal();
          return;
        }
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
        if (accesoReal) {
          await recargarChatReal();
          return;
        }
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
        if (accesoReal) {
          await recargarChatReal();
          return;
        }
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
  if (modoChat !== "piloto") return;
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

function actualizarComentarioDenuncia() {
  const esOtro = categoriaDenuncia.value === "otro";
  campoComentarioDenuncia.hidden = !esOtro;
  comentarioDenuncia.disabled = !esOtro;
  comentarioDenuncia.required = esOtro;
  comentarioDenuncia.removeAttribute("aria-invalid");
  if (!esOtro) comentarioDenuncia.value = "";
  mostrarAviso(errorDenuncia, "info", "");
}

function abrirDenuncia(mensajeId, activador) {
  denunciaActiva = { mensajeId, activador };
  enviarDenuncia.disabled = false;
  enviarDenuncia.textContent = "Enviar denuncia";
  formDenuncia.reset();
  actualizarComentarioDenuncia();
  dialogoDenuncia.showModal();
  categoriaDenuncia.focus();
}

document.getElementById("cancelar-denuncia").addEventListener("click", () => dialogoDenuncia.close());
categoriaDenuncia.addEventListener("change", actualizarComentarioDenuncia);
comentarioDenuncia.addEventListener("input", () => {
  comentarioDenuncia.removeAttribute("aria-invalid");
  mostrarAviso(errorDenuncia, "info", "");
});
dialogoDenuncia.addEventListener("close", () => {
  if (dialogoDenuncia.open) return;
  const activador = denunciaActiva?.activador;
  denunciaActiva = null;
  formDenuncia.reset();
  actualizarComentarioDenuncia();
  const destino = activador?.isConnected ? activador : document.getElementById("titulo-conversacion");
  destino.focus();
});

formDenuncia.addEventListener("submit", async evento => {
  evento.preventDefault();
  const actual = denunciaActiva;
  if (!actual || !sesionDelChat() || enviarDenuncia.disabled) return;

  const categoria = categoriaDenuncia.value;
  const body = { mensajeId: actual.mensajeId, categoria };
  if (categoria === "otro") {
    const comentario = comentarioDenuncia.value.trim();
    if (comentario.length < 10 || comentario.length > comentarioDenuncia.maxLength) {
      comentarioDenuncia.setAttribute("aria-invalid", "true");
      mostrarAviso(errorDenuncia, "error", "El comentario debe tener entre 10 y 500 caracteres.");
      comentarioDenuncia.focus();
      return;
    }
    body.comentario = comentario;
  }

  mostrarAviso(errorDenuncia, "info", "");
  enviarDenuncia.disabled = true;
  enviarDenuncia.textContent = "Enviando…";

  try {
    let resultado;
    if (modoChat === "real") {
      const { token } = await solicitarChatReal("/api/acceso/csrf");
      if (!dialogoDenuncia.open || denunciaActiva !== actual || !sesionDelChat()) return;
      resultado = await solicitarChatReal("/api/denuncias", {
        method: "POST", headers: { "X-CSRF-TOKEN": token }, body
      });
    } else {
      resultado = await solicitarApi("/api/denuncias", { method: "POST", body });
    }

    if (!dialogoDenuncia.open || denunciaActiva !== actual) return;
    if (resultado?.estado !== "Pendiente") throw new Error("No se pudo confirmar la denuncia.");
    dialogoDenuncia.close();
    mostrarAviso(avisoGlobal, "ok", "Denuncia registrada como Pendiente.");
  } catch (error) {
    if (!dialogoDenuncia.open || denunciaActiva !== actual) return;
    if (error.status === 409) {
      dialogoDenuncia.close();
      mostrarAviso(avisoGlobal, "info", "Ya has denunciado este mensaje");
    } else if (error.status === 401 && modoChat === "real") {
      mostrarErrorChat(error);
    } else {
      mostrarAviso(errorDenuncia, "error", error.message);
    }
  } finally {
    if (dialogoDenuncia.open && denunciaActiva === actual) {
      enviarDenuncia.disabled = false;
      enviarDenuncia.textContent = "Enviar denuncia";
    }
  }
});

async function cambiarModeracion(ruta, method) {
  const actor = sesionDelChat()?.usuarioId;
  if (!actor) return false;
  if (modoChat === "piloto") {
    await solicitarApi(ruta, { method });
  } else {
    const { token } = await solicitarChatReal("/api/acceso/csrf");
    if (sesionDelChat()?.usuarioId !== actor) return false;
    await solicitarChatReal(ruta, { method, headers: { "X-CSRF-TOKEN": token } });
  }
  return sesionDelChat()?.usuarioId === actor;
}

function limpiarControlesModeracion() {
  misBloqueos.open = false;
  listaBloqueados.replaceChildren();
  ocultasDelPiloto = new Set();
}

async function cargarOcultasDelPiloto() {
  const actor = obtenerSesion()?.usuarioId;
  if (actor) {
    try {
      const ids = await solicitarApi("/api/conversaciones/ocultas");
      if (obtenerSesion()?.usuarioId === actor) ocultasDelPiloto = new Set(ids);
    } catch (error) {
      if (obtenerSesion()?.usuarioId === actor) mostrarAviso(avisoGlobal, "error", error.message);
    }
  }
  renderizarSelectorConversaciones();
}

async function cargarBloqueosPropios() {
  const actor = sesionDelChat()?.usuarioId;
  if (!actor || !misBloqueos.open) return;
  listaBloqueados.replaceChildren(crearElementoTexto("li", "Cargando tus bloqueos…", "texto-suave"));
  try {
    const datos = modoChat === "real"
      ? await solicitarChatReal("/api/bloqueos")
      : await solicitarApi("/api/bloqueos");
    if (sesionDelChat()?.usuarioId !== actor) return;
    listaBloqueados.replaceChildren();
    for (const persona of datos) {
      const item = document.createElement("li");
      item.className = "acciones";
      const desbloquear = crearElementoTexto("button", "Desbloquear", "boton boton-secundario");
      desbloquear.type = "button";
      desbloquear.setAttribute("aria-label", `Desbloquear a ${persona.nombre}`);
      desbloquear.addEventListener("click", async () => {
        desbloquear.disabled = true;
        try {
          if (!await cambiarModeracion(`/api/bloqueos/${persona.usuarioId}`, "DELETE")) return;
          await cargarBloqueosPropios();
          if (conversacionActivaId) await abrirConversacion(conversacionActivaId);
          misBloqueos.querySelector("summary").focus();
          mostrarAviso(avisoGlobal, "ok", "Has retirado tu bloqueo.");
        } catch (error) {
          mostrarAviso(avisoGlobal, "error", error.message);
        } finally {
          desbloquear.disabled = false;
        }
      });
      item.append(crearElementoTexto("span", persona.nombre), desbloquear);
      listaBloqueados.appendChild(item);
    }
    if (!datos.length) listaBloqueados.append(crearElementoTexto("li", "No tienes bloqueos activos.", "texto-suave"));
  } catch (error) {
    if (sesionDelChat()?.usuarioId === actor) {
      listaBloqueados.replaceChildren(crearElementoTexto("li", error.message, "aviso aviso-error"));
    }
  }
}

misBloqueos.addEventListener("toggle", cargarBloqueosPropios);

btnBloquear.addEventListener("click", async () => {
  const id = conversacionActivaId;
  if (!id || !estadoConversacion?.solicitudId) return;
  btnBloquear.disabled = true;
  try {
    if (!await cambiarModeracion(`/api/conversaciones/${id}/bloqueo`, "PUT")) return;
    if (conversacionActivaId === id) await abrirConversacion(id);
    await cargarBloqueosPropios();
    mostrarAviso(avisoGlobal, "ok", "Tu bloqueo está activo.");
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  } finally {
    btnBloquear.disabled = false;
  }
});

btnOcultar.addEventListener("click", async () => {
  const id = conversacionActivaId;
  if (!id || !estadoConversacion?.solicitudId) return;
  btnOcultar.disabled = true;
  try {
    if (!await cambiarModeracion(`/api/conversaciones/${id}/oculta`, "PUT")) return;
    if (modoChat === "piloto") {
      ocultasDelPiloto.add(id);
    } else {
      sesionReal.conversaciones = sesionReal.conversaciones.filter(chat => chat.conversacionId !== id);
    }
    if (conversacionActivaId === id) {
      conversacionActivaId = null;
      estadoConversacion = null;
      mensajesActuales = [];
      inputConversacionId.value = "";
      inputMensaje.value = "";
      actualizarContador();
      renderizarMensajes();
      document.getElementById("titulo-conversacion").focus();
    }
    renderizarSelectorConversaciones();
    mostrarAviso(avisoGlobal, "ok", "Chat ocultado de tu lista. El historial sigue disponible.");
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  } finally {
    btnOcultar.disabled = false;
  }
});

document.getElementById("form-enviar-mensaje").addEventListener("submit", async evento => {
  evento.preventDefault();
  const id = conversacionActivaId;
  if (!sesionDelChat() || !id) {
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
    if (modoChat === "piloto") {
      await enviarMensaje(id, texto);
    } else {
      const { token } = await solicitarChatReal("/api/acceso/csrf");
      if (!sesionReal || conversacionActivaId !== id) return;
      await solicitarChatReal(`/api/conversaciones/${id}/mensajes`, {
        method: "POST",
        headers: { "X-CSRF-TOKEN": token },
        body: { texto }
      });
    }
    if (conversacionActivaId === id) {
      inputMensaje.value = "";
      actualizarContador();
      await abrirConversacion(id);
    }
  } catch (error) {
    if (error.status === 409 && conversacionActivaId === id) await abrirConversacion(id);
    mostrarErrorChat(error);
  }
});

document.getElementById("form-agregar-solicitud").addEventListener("submit", async evento => {
  evento.preventDefault();
  if (modoChat !== "piloto") return;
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

document.getElementById("btn-refrescar-avisos").addEventListener("click", () => {
  if (modoChat === "piloto") cargarAvisos();
});

async function iniciarPiloto(params, paramConv) {
  document.querySelectorAll("[data-solo-piloto]").forEach(elemento => elemento.classList.remove("oculto"));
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

  vincularBarraSesion({
    formulario: document.getElementById("form-sesion"),
    inputUsuarioId: document.getElementById("sesion-usuario-id"),
    botonCerrar: document.getElementById("btn-cerrar-sesion"),
    estadoElemento: estadoSesion,
    avisoElemento: avisoGlobal,
    alCambiarSesion: async sesion => {
      limpiarControlesModeracion();
      if (dialogoDenuncia.open) dialogoDenuncia.close();
      estadoConversacion = null;
      mensajesActuales = [];
      inputMensaje.value = "";
      actualizarContador();
      renderizarMensajes();
      await cargarOcultasDelPiloto();
      await Promise.all([
        renderizarSolicitudes(),
        cargarAvisos(),
        iniciarTiempoReal(),
        sesion && conversacionActivaId ? abrirConversacion(conversacionActivaId) : Promise.resolve()
      ]);
    }
  });

  if (obtenerSesion()) {
    await cargarOcultasDelPiloto();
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
}

async function iniciarChat() {
  const params = new URLSearchParams(window.location.search);
  const paramConv = Number(params.get("conversacionId"));

  let contexto;
  try {
    contexto = await solicitarChatReal("/api/conversaciones");
  } catch (error) {
    modoChat = "real";
    mostrarErrorChat(error);
    return;
  }

  if (contexto?.modo === "piloto") {
    modoChat = "piloto";
    await iniciarPiloto(params, paramConv);
    return;
  }
  if (contexto?.modo !== "real") {
    mostrarAviso(avisoGlobal, "error", "El chat no está disponible.");
    return;
  }

  modoChat = "real";
  sesionReal = contexto;
  estadoSesion.textContent = "Sesión iniciada";
  renderizarSelectorConversaciones();
  renderizarMensajes();

  const primera = contexto.conversaciones.length === 1 ? contexto.conversaciones[0].conversacionId : null;
  await Promise.all([iniciarTiempoReal(), abrirConversacion(paramConv > 0 ? paramConv : primera)]);
}

actualizarContador();
renderizarMensajes();
await iniciarChat();
