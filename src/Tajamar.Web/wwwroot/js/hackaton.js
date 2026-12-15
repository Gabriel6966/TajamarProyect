// Listado de hackatones, ficha, equipos, solicitudes y clasificación.
import { ErrorApi, iniciarSesionDesarrollo, obtenerToken } from "./api.js";
import { pedirSesion, peticion } from "./sesion.js";

const ZONA = "Europe/Madrid";
const $ = id => document.getElementById(id);

const parametros = new URLSearchParams(location.search);
const hackatonId = positivo(parametros.get("id"));
const eventoId = positivo(parametros.get("eventoId"));

function positivo(valor) {
  const numero = Number(valor);
  return Number.isInteger(numero) && numero > 0 ? numero : null;
}

const formatearFecha = instante =>
  new Intl.DateTimeFormat("es-ES",
    { timeZone: ZONA, weekday: "long", day: "numeric", month: "long", year: "numeric" })
    .format(new Date(instante));

const formatearHora = instante =>
  new Intl.DateTimeFormat("es-ES", { timeZone: ZONA, hour: "2-digit", minute: "2-digit", hourCycle: "h23" })
    .format(new Date(instante));

function enMadrid(instante) {
  const partes = Object.fromEntries(new Intl.DateTimeFormat("en-CA", {
    timeZone: ZONA, hourCycle: "h23",
    year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit"
  }).formatToParts(instante).map(p => [p.type, p.value]));
  return { fecha: `${partes.year}-${partes.month}-${partes.day}`, hora: `${partes.hour}:${partes.minute}` };
}

function aIso(fecha, hora) {
  const comoUtc = Date.parse(`${fecha}T${hora}:00Z`);
  const desfase = instante => {
    const local = enMadrid(new Date(instante));
    return Date.parse(`${local.fecha}T${local.hora}:00Z`) - instante;
  };
  const minutos = desfase(comoUtc - desfase(comoUtc)) / 60000;
  const signo = minutos < 0 ? "-" : "+";
  const dos = n => String(Math.floor(Math.abs(n))).padStart(2, "0");
  return `${fecha}T${hora}:00${signo}${dos(minutos / 60)}:${dos(Math.abs(minutos) % 60)}`;
}

function crear(etiqueta, clase, texto) {
  const elemento = document.createElement(etiqueta);
  if (clase) elemento.className = clase;
  if (texto !== undefined) elemento.textContent = texto;
  return elemento;
}

function boton(texto, clase, alPulsar) {
  const elemento = crear("button", clase, texto);
  elemento.type = "button";
  elemento.addEventListener("click", alPulsar);
  return elemento;
}

const ETIQUETAS = {
  Borrador: "Borrador",
  Abierto: "Inscripciones abiertas",
  EnCurso: "En curso",
  Finalizado: "Finalizado",
  Cancelado: "Cancelado"
};
const etiquetaEstado = estado => ETIQUETAS[estado] ?? estado;

let hackaton = null;
let participacion = { equipo: null, solicitudes: [], usuarioId: 0 };
let filtro = "";
let conexion = null;
let urlsTemporales = [];

function avisar(mensaje) {
  $("aviso").textContent = mensaje;
  $("aviso").hidden = !mensaje;
}

function mostrarError(error) {
  if (error instanceof ErrorApi && error.status === 401) {
    pedirSesion($("aviso"), $("acceso"));
    return;
  }
  avisar(error.message);
}

// El hackatón admite inscripciones: está abierto, su evento no ha terminado y no ha pasado el plazo.
function inscripcionesAbiertas() {
  return hackaton !== null && hackaton.estado === "Abierto" &&
    !hackaton.ficha?.finalizado && !hackaton.ficha?.cancelado &&
    new Date(hackaton.fechaLimiteInscripcion).getTime() > Date.now();
}

function plazasTexto(plazas) {
  return plazas === 1 ? "1 plaza libre" : `${plazas} plazas libres`;
}

// --- Listado de hackatones ---

const formatearFechaHoraCorta = instante =>
  new Intl.DateTimeFormat("es-ES", {
    timeZone: ZONA, weekday: "short", day: "numeric", month: "short",
    hour: "2-digit", minute: "2-digit"
  }).format(new Date(instante));

function claseEstadoTarjeta(estado) {
  if (estado === "Abierto") return "bg-success-container text-on-success-container";
  if (estado === "Finalizado" || estado === "Cancelado") return "bg-warning-container text-on-warning-container";
  return "bg-light-secondary-container text-light-on-secondary-container";
}

function tarjetaHackaton(resumen) {
  const enlace = crear("a",
    "rounded border border-coral-accent bg-light-surface p-4 hover:border-light-primary flex flex-col gap-2");
  enlace.href = `/hackaton.html?id=${resumen.id}`;

  const datos = [`${resumen.equipos === 1 ? "1 equipo" : `${resumen.equipos} equipos`}`];
  if (resumen.plazasLibres !== null && resumen.plazasLibres !== undefined) {
    datos.push(plazasTexto(resumen.plazasLibres));
  }

  const cabecera = crear("div", "flex flex-wrap items-center justify-between gap-2");
  cabecera.append(
    crear("span", "font-label text-label-sm text-navy-ink", formatearFechaHoraCorta(resumen.fechaHora)),
    crear("span", `px-2 py-0.5 rounded-full font-label text-label-sm ${claseEstadoTarjeta(resumen.estado)}`,
      etiquetaEstado(resumen.estado))
  );
  enlace.append(
    cabecera,
    crear("h3", "font-headline text-title-md text-light-on-surface", resumen.nombre),
    crear("span", "text-body-sm text-light-on-surface-variant", resumen.direccion),
    crear("span", "text-body-sm text-light-on-surface-variant", datos.join(" · "))
  );
  return enlace;
}

async function cargarListado() {
  const ruta = eventoId ? `/api/hackatones?eventoId=${eventoId}` : "/api/hackatones";
  const resumenes = await peticion(ruta);
  const esPasadoOCerrado = r => r.estado === "Finalizado" || r.estado === "Cancelado" || r.cancelado;
  const proximos = resumenes.filter(r => !esPasadoOCerrado(r));
  const pasados = resumenes.filter(esPasadoOCerrado).reverse();

  $("hackatones-titulo").textContent = `Hackatones publicados (${proximos.length})`;
  $("lista-hackatones").replaceChildren(...(proximos.length
    ? proximos.map(tarjetaHackaton)
    : [crear("p", "text-body-md text-light-on-surface-variant", "Todavía no hay hackatones abiertos próximamente.")]));
  $("lista-hackatones-pasados").replaceChildren(...pasados.map(tarjetaHackaton));
  $("hackatones-pasados-bloque").hidden = pasados.length === 0;
  $("panel-lista").hidden = false;
}

// --- Ficha del hackatón ---

function pintarFicha() {
  $("ficha-estado").textContent = `Hackatón · ${etiquetaEstado(hackaton.estado)}`;
  $("ficha-nombre").textContent = hackaton.ficha.nombre;
  $("ficha-descripcion").textContent = hackaton.descripcion ?? "";
  $("ficha-descripcion").hidden = !hackaton.descripcion;
  $("ficha-fecha").textContent = formatearFecha(hackaton.ficha.fechaHora);
  $("ficha-hora").textContent = formatearHora(hackaton.ficha.fechaHora);
  $("ficha-direccion").textContent = hackaton.ficha.direccion;
  $("ficha-plazas").textContent = hackaton.plazasLibres === null
    ? "Sin aforo definido"
    : (hackaton.plazasLibres === 1 ? "1 libre" : `${hackaton.plazasLibres} libres`);
  $("ficha-limite").textContent = formatearFecha(hackaton.fechaLimiteInscripcion);
  $("ficha-tamano").textContent = `${hackaton.minMiembrosEquipo}–${hackaton.maxMiembrosEquipo}`;
  $("ficha-aforo").textContent = hackaton.aforoTotalParticipantes ?? "Sin límite";
  $("ficha-equipos").textContent = String(hackaton.equipos.length);

  $("ficha-evento").href = `/evento.html?id=${hackaton.eventoId}`;
  const web = /^https?:\/\//i.test(hackaton.ficha.web ?? "") ? hackaton.ficha.web : null;
  $("ficha-web").hidden = !web;
  if (web) $("ficha-web").href = web;

  const puedeEditar = Boolean(participacion.esOrganizador) && !hackaton.ficha.cancelado;
  $("btn-editar-hackaton").hidden = !puedeEditar;
  if (!puedeEditar) $("panel-editar-hackaton").hidden = true;

  $("panel-ficha").hidden = false;
}

function abrirEdicionFicha() {
  if (!hackaton || !participacion.esOrganizador || hackaton.ficha.cancelado) return;
  const campos = $("form-editar-hackaton").elements;
  const limite = enMadrid(new Date(hackaton.fechaLimiteInscripcion));
  const bloqueadoReglas = hackaton.estado === "Finalizado" || hackaton.ficha.finalizado;

  campos.descripcion.value = hackaton.descripcion ?? "";
  campos.minMiembros.value = String(hackaton.minMiembrosEquipo);
  campos.maxMiembros.value = String(hackaton.maxMiembrosEquipo);
  campos.aforoTotal.value = hackaton.aforoTotalParticipantes ?? "";
  campos.fechaLimite.value = limite.fecha;
  campos.horaLimite.value = limite.hora;
  campos.resultados.value = hackaton.resumenResultados ?? "";

  for (const campo of [campos.minMiembros, campos.maxMiembros, campos.aforoTotal, campos.fechaLimite, campos.horaLimite]) {
    campo.disabled = bloqueadoReglas;
  }

  $("panel-editar-hackaton").hidden = false;
}

// --- Mi participación ---

function filaSolicitudPropia(solicitud) {
  const fila = crear("li",
    "flex flex-wrap items-center justify-between gap-3 rounded border border-warm-border bg-light-surface px-3 py-2");
  fila.append(crear("span", "text-body-md text-light-on-surface",
    `Solicitud pendiente para «${solicitud.equipoNombre}».`));
  fila.append(boton("Retirar", "px-3 py-1.5 rounded border border-light-error text-light-tertiary font-label text-label-md",
    () => retirar(solicitud)));
  return fila;
}

function pintarParticipacion() {
  const equipo = participacion.equipo;
  const solicitudes = participacion.solicitudes ?? [];

  $("panel-participacion").hidden = !equipo && solicitudes.length === 0;

  const resumen = $("participacion-equipo");
  if (equipo) {
    resumen.textContent =
      `Perteneces al equipo «${equipo.nombre}» como ${equipo.esCapitan ? "capitán" : "miembro"}.`;
    resumen.hidden = false;
  } else if (solicitudes.length > 0) {
    resumen.textContent = "Has solicitado unirte a estos equipos:";
    resumen.hidden = false;
  } else {
    resumen.textContent = "";
    resumen.hidden = true;
  }

  $("btn-salir-equipo").hidden = !equipo || !inscripcionesAbiertas();
  $("participacion-solicitudes").replaceChildren(...solicitudes.map(filaSolicitudPropia));
}

// --- Chat del equipo ---

function filaMensajeEquipo(mensaje, autores) {
  const item = crear("li", "rounded border border-warm-border bg-light-surface px-3 py-2 flex flex-col gap-1");
  const cabecera = crear("div", "flex flex-wrap items-center justify-between gap-2");
  const autor = autores?.[String(mensaje.autorId)] ?? autores?.[mensaje.autorId] ?? `Usuario #${mensaje.autorId}`;
  cabecera.append(
    crear("span", "font-label text-label-sm text-navy-ink", autor),
    crear("span", "text-body-sm text-light-on-surface-variant",
      `${formatearFechaHoraCorta(mensaje.enviadoEn)}`)
  );
  item.append(cabecera, crear("p", "text-body-md text-light-on-surface", mensaje.texto));
  return item;
}

async function cargarChatEquipo() {
  const conversacionId = participacion.equipo?.conversacionId;
  if (!conversacionId) {
    $("panel-chat-equipo").hidden = true;
    return;
  }

  const chat = await peticion(`/api/conversaciones/${conversacionId}?limite=50`);
  const mensajes = chat.mensajes ?? [];
  $("chat-equipo-vacio").hidden = mensajes.length > 0;
  $("lista-chat-equipo").replaceChildren(...mensajes.map(m => filaMensajeEquipo(m, chat.autores)));

  const cerrado = Boolean(chat.escrituraCerrada);
  $("chat-equipo-estado").textContent = cerrado ? "Solo lectura: este chat está cerrado." : "";
  $("chat-equipo-estado").hidden = !cerrado;
  $("form-chat-equipo").hidden = cerrado;
  $("panel-chat-equipo").hidden = false;
}

// --- Equipos con plazas ---

function accionesEquipo(equipo) {
  const contenedor = crear("div", "flex flex-wrap items-center gap-3");
  const pendiente = (participacion.solicitudes ?? []).find(solicitud => solicitud.equipoId === equipo.id);

  if (participacion.equipo && participacion.equipo.equipoId === equipo.id) {
    contenedor.append(crear("span", "text-label-md text-light-on-surface-variant", "Es tu equipo."));
  } else if (pendiente) {
    contenedor.append(boton("Retirar solicitud",
      "px-4 py-2 rounded border border-light-error text-light-tertiary font-label text-label-lg",
      () => retirar(pendiente)));
  } else if (!inscripcionesAbiertas()) {
    contenedor.append(crear("span", "text-label-md text-light-on-surface-variant", "Inscripciones cerradas."));
  } else if (participacion.equipo) {
    contenedor.append(crear("span", "text-label-md text-light-on-surface-variant", "Ya perteneces a un equipo."));
  } else {
    contenedor.append(boton("Solicitar unirme",
      "px-4 py-2 rounded bg-light-primary text-light-on-primary font-label text-label-lg hover:opacity-90",
      () => solicitar(equipo)));
  }

  return contenedor;
}

function tarjetaEquipo(equipo) {
  const tarjeta = crear("article",
    "rounded border border-warm-border bg-light-surface p-4 flex flex-col gap-3");

  const cabecera = crear("div", "flex items-start justify-between gap-3");
  cabecera.append(
    crear("h3", "font-headline text-headline-sm text-light-on-surface", equipo.nombre),
    crear("span", "px-2.5 py-1 rounded-full bg-navy-ink text-on-navy-ink font-label text-label-sm shrink-0",
      equipo.plazasLibres === 1 ? "1 plaza" : `${equipo.plazasLibres} plazas`)
  );
  tarjeta.append(cabecera);

  if (equipo.descripcion) {
    tarjeta.append(crear("p", "text-body-md text-light-on-surface-variant", equipo.descripcion));
  }

  if (equipo.habilidades.length > 0) {
    const habilidades = crear("div", "flex flex-wrap gap-2");
    habilidades.append(...equipo.habilidades.map(habilidad =>
      crear("span", "px-2.5 py-1 rounded-full bg-light-surface-container-highest text-light-on-surface font-label text-label-sm", habilidad)));
    tarjeta.append(habilidades);
  }

  tarjeta.append(accionesEquipo(equipo));
  return tarjeta;
}

async function cargarEquipos() {
  const habilidades = filtro.split(",").map(item => item.trim()).filter(item => item.length > 0);
  const consulta = new URLSearchParams();
  for (const habilidad of habilidades) {
    consulta.append("habilidad", habilidad);
  }
  const sufijo = consulta.toString();
  const ruta = sufijo
    ? `/api/hackatones/${hackatonId}/equipos?${sufijo}`
    : `/api/hackatones/${hackatonId}/equipos`;
  const equipos = await peticion(ruta);
  $("lista-equipos").replaceChildren(...equipos.map(tarjetaEquipo));
  $("equipos-vacio").hidden = equipos.length > 0;
}

// --- Panel del capitán ---

function filaCandidato(solicitud) {
  const fila = crear("li",
    "flex flex-wrap items-center justify-between gap-3 rounded border border-warm-border bg-light-surface px-3 py-2");
  fila.append(crear("span", "text-body-md text-light-on-surface",
    solicitud.nombre || `Usuario #${solicitud.usuarioId}`));

  const acciones = crear("div", "flex flex-wrap gap-2");
  acciones.append(
    boton("Aceptar", "px-3 py-1.5 rounded bg-light-primary text-light-on-primary font-label text-label-md",
      () => resolver(solicitud, "aceptar")),
    boton("Rechazar", "px-3 py-1.5 rounded border border-light-error text-light-tertiary font-label text-label-md",
      () => resolver(solicitud, "rechazar"))
  );
  fila.append(acciones);
  return fila;
}

async function cargarCapitan() {
  const equipo = participacion.equipo;
  if (!equipo || !equipo.esCapitan) {
    $("panel-capitan").hidden = true;
    return;
  }

  const solicitudes = await peticion(
    `/api/hackatones/${hackatonId}/equipos/${equipo.equipoId}/solicitudes`);
  $("capitan-vacio").hidden = solicitudes.length > 0;
  $("lista-solicitudes").replaceChildren(...solicitudes.map(filaCandidato));
  $("panel-capitan").hidden = false;
}

// --- Clasificación ---

function filaResultado(resultado) {
  const fila = crear("tr", "border-b border-light-outline-variant");
  fila.append(
    crear("td", "py-2 pr-3 font-label text-label-lg tabular-nums", String(resultado.posicion)),
    crear("td", "py-2 pr-3", resultado.equipoNombre),
    crear("td", "py-2 pr-3 tabular-nums", resultado.puntuacion === null ? "—" : String(resultado.puntuacion)),
    crear("td", "py-2 pr-3", resultado.mencion ?? "—"),
    crear("td", "py-2", resultado.integrantes.map(integrante => integrante.nombre).join(", "))
  );
  return fila;
}

function pintarResultados() {
  const resultados = hackaton.resultados ?? [];
  const resumen = hackaton.resumenResultados ?? "";
  $("resultados-resumen").textContent = resumen;
  $("resultados-resumen").hidden = !resumen;
  $("tabla-resultados").replaceChildren(...resultados.map(filaResultado));
  $("tabla-resultados-contenedor").hidden = resultados.length === 0;
  $("panel-resultados").hidden = resultados.length === 0 && !resumen;
}

// --- Galería de fotos ---

function limpiarUrlsTemporales() {
  for (const url of urlsTemporales) {
    URL.revokeObjectURL(url);
  }
  urlsTemporales = [];
}

async function cargarImagenPrivada(img, ruta) {
  try {
    const token = obtenerToken();
    const headers = token ? { Authorization: `Bearer ${token}` } : {};
    const respuesta = await fetch(ruta, { headers, credentials: "same-origin" });
    if (!respuesta.ok) return;
    const blobUrl = URL.createObjectURL(await respuesta.blob());
    if (!img.isConnected) {
      URL.revokeObjectURL(blobUrl);
      return;
    }
    urlsTemporales.push(blobUrl);
    img.src = blobUrl;
  } catch {
    // Si falla la descarga, la tarjeta sigue mostrando el pie y el autor.
  }
}

function tarjetaFoto(foto) {
  const tarjeta = crear("figure",
    "rounded border border-warm-border bg-light-surface overflow-hidden flex flex-col");

  const img = crear("img", "w-full h-48 object-cover bg-warm-cream");
  img.alt = foto.pie || `Foto de ${foto.autorNombre || "participante"}`;
  img.loading = "lazy";
  if (foto.url.startsWith("/api/")) {
    cargarImagenPrivada(img, foto.url);
  } else {
    img.referrerPolicy = "no-referrer";
    img.src = foto.url;
  }
  tarjeta.append(img);

  const cuerpo = crear("figcaption", "p-3 flex flex-col gap-2 flex-1 justify-between");
  const textos = crear("div", "flex flex-col gap-1");
  if (foto.pie) {
    textos.append(crear("p", "text-body-md text-light-on-surface", foto.pie));
  }
  const autor = foto.autorNombre || `Usuario #${foto.autorId}`;
  textos.append(crear("span", "text-body-sm text-light-on-surface-variant",
    `${autor} · ${formatearFechaHoraCorta(foto.subidaEn)}`));
  cuerpo.append(textos);

  const pieAcciones = crear("div", "flex flex-wrap items-center justify-between gap-2 pt-1");
  if (!foto.url.startsWith("/api/")) {
    const enlace = crear("a", "font-label text-label-md text-light-primary hover:underline", "Ver original ↗");
    enlace.href = foto.url;
    enlace.target = "_blank";
    enlace.rel = "noopener noreferrer";
    pieAcciones.append(enlace);
  } else {
    pieAcciones.append(crear("span", ""));
  }

  const puedeBorrar = participacion.esOrganizador ||
    (participacion.usuarioId && foto.autorId === participacion.usuarioId);
  if (puedeBorrar) {
    pieAcciones.append(boton("Eliminar",
      "px-3 py-1 rounded border border-light-error text-light-tertiary font-label text-label-sm",
      () => eliminarFoto(foto)));
  }

  cuerpo.append(pieAcciones);
  tarjeta.append(cuerpo);
  return tarjeta;
}

function pintarGaleria() {
  limpiarUrlsTemporales();
  const fotos = hackaton.galeria ?? [];
  $("galeria-titulo").textContent = fotos.length > 0 ? `Galería de fotos (${fotos.length})` : "Galería de fotos";
  $("galeria-vacio").hidden = fotos.length > 0;
  $("lista-galeria").replaceChildren(...fotos.map(tarjetaFoto));

  const puedeSubir = !hackaton.ficha.cancelado &&
    (Boolean(participacion.esOrganizador) || Boolean(participacion.equipo));
  $("form-galeria").hidden = !puedeSubir;
}

function filaPublicarResultado(equipo, indice) {
  const fila = crear("div",
    "grid grid-cols-1 md:grid-cols-12 gap-3 items-end rounded border border-warm-border bg-light-surface p-3");
  fila.dataset.equipoId = String(equipo.id);

  const checkLabel = crear("label", "md:col-span-4 flex items-center gap-2");
  const incluir = crear("input");
  incluir.type = "checkbox";
  incluir.checked = true;
  incluir.name = "incluir";
  const miembros = equipo.capacidadMaxima - equipo.plazasLibres;
  const incompleto = miembros < hackaton.minMiembrosEquipo;
  if (incompleto) {
    incluir.checked = false;
    incluir.disabled = true;
  }
  const nombre = incompleto
    ? `${equipo.nombre} (${miembros} de ${hackaton.minMiembrosEquipo} miembros mínimos)`
    : equipo.nombre;
  checkLabel.append(incluir, crear("span", "font-label text-label-lg", nombre));

  const posLabel = crear("label", "md:col-span-2 flex flex-col gap-1");
  const posInput = crear("input", "rounded border border-light-outline-variant px-2.5 py-1.5 text-body-md");
  posInput.type = "number";
  posInput.min = "1";
  posInput.name = "posicion";
  posInput.value = String(indice + 1);
  posLabel.append(crear("span", "font-label text-label-sm", "Posición"), posInput);

  const ptsLabel = crear("label", "md:col-span-2 flex flex-col gap-1");
  const ptsInput = crear("input", "rounded border border-light-outline-variant px-2.5 py-1.5 text-body-md");
  ptsInput.type = "number";
  ptsInput.step = "0.01";
  ptsInput.name = "puntuacion";
  ptsLabel.append(crear("span", "font-label text-label-sm", "Puntuación"), ptsInput);

  const menLabel = crear("label", "md:col-span-4 flex flex-col gap-1");
  const menInput = crear("input", "rounded border border-light-outline-variant px-2.5 py-1.5 text-body-md");
  menInput.type = "text";
  menInput.maxLength = 300;
  menInput.name = "mencion";
  menInput.placeholder = "Opcional";
  menLabel.append(crear("span", "font-label text-label-sm", "Mención"), menInput);

  fila.append(checkLabel, posLabel, ptsLabel, menLabel);
  return fila;
}

function pintarPublicarResultados() {
  const equipos = (hackaton.equipos ?? []).filter(equipo => equipo.estado !== "Disuelto");
  const visible = Boolean(participacion.esOrganizador) &&
    !hackaton.ficha?.cancelado &&
    hackaton.estado !== "Cancelado" &&
    (hackaton.resultados ?? []).length === 0 &&
    equipos.length > 0;
  $("panel-publicar-resultados").hidden = !visible;
  if (!visible) return;
  $("lista-equipos-resultados").replaceChildren(...equipos.map(filaPublicarResultado));
}

// --- Acciones ---

async function solicitar(equipo) {
  try {
    await peticion(`/api/hackatones/${hackatonId}/equipos/${equipo.id}/solicitudes`, { method: "POST" });
    avisar(`Solicitud enviada al equipo «${equipo.nombre}».`);
    await recargar();
  } catch (error) {
    mostrarError(error);
  }
}

async function retirar(solicitud) {
  try {
    await peticion(
      `/api/hackatones/${hackatonId}/equipos/${solicitud.equipoId}/solicitudes/${solicitud.id}/retirar`,
      { method: "POST" });
    avisar("Solicitud retirada.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  }
}

async function resolver(solicitud, decision) {
  try {
    await peticion(
      `/api/hackatones/${hackatonId}/equipos/${solicitud.equipoId}/solicitudes/${solicitud.id}/${decision}`,
      { method: "POST" });
    avisar(decision === "aceptar" ? "Solicitud aceptada." : "Solicitud rechazada.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  }
}

async function abandonar() {
  if (!participacion.equipo) return;
  if (!confirm("¿Abandonar el equipo? Se liberará tu plaza.")) return;
  try {
    await peticion(`/api/hackatones/${hackatonId}/equipos/${participacion.equipo.equipoId}/baja`,
      { method: "POST" });
    avisar("Has abandonado el equipo.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  }
}

async function eliminarFoto(foto) {
  if (!confirm("¿Eliminar esta foto de la galería?")) return;
  try {
    await peticion(`/api/hackatones/${hackatonId}/galeria/${foto.id}`, { method: "DELETE" });
    avisar("Foto eliminada de la galería.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  }
}

// --- Carga ---

function ajustarCrear() {
  const puede = inscripcionesAbiertas() && !participacion.equipo;
  $("panel-crear").hidden = !puede;
  if (!puede) return;

  const capacidad = $("form-equipo").elements.capacidad;
  capacidad.min = String(hackaton.minMiembrosEquipo);
  capacidad.max = String(hackaton.maxMiembrosEquipo);
  capacidad.value = String(hackaton.maxMiembrosEquipo);
}

async function recargar() {
  hackaton = await peticion(`/api/hackatones/${hackatonId}`);
  participacion = await peticion(`/api/hackatones/${hackatonId}/mi-participacion`);
  pintarFicha();
  pintarParticipacion();
  pintarResultados();
  pintarGaleria();
  pintarPublicarResultados();
  ajustarCrear();
  await cargarEquipos();
  await cargarCapitan();
  await cargarChatEquipo();
}

// Avisa por SignalR cuando aceptan una solicitud o se cierra el equipo al llenarse.
async function conectarHub() {
  if (typeof window.signalR === "undefined") return;
  if (conexion) {
    try {
      await conexion.stop();
    } catch {
      // Ignora el cierre previo al reconectar con otra sesión.
    }
    conexion = null;
  }

  const token = obtenerToken();
  const opciones = token ? { accessTokenFactory: () => token } : { withCredentials: true };
  conexion = new window.signalR.HubConnectionBuilder()
    .withUrl("/hubs/hackatones", opciones)
    .withAutomaticReconnect()
    .build();

  conexion.on("SolicitudEquipoAceptada", async () => {
    avisar("¡Te han aceptado en un equipo!");
    await recargar();
  });
  conexion.on("SolicitudEquipoCerrada", async () => {
    avisar("Una de tus solicitudes se ha cerrado: el equipo está completo o ya te han aceptado en otro.");
    await recargar();
  });
  conexion.on("MensajeEquipoRecibido", async evento => {
    if (evento?.conversacionId && evento.conversacionId === participacion.equipo?.conversacionId) {
      await cargarChatEquipo();
    }
  });

  try {
    await conexion.start();
  } catch {
    // Sin tiempo real la ficha sigue siendo consultable y recargable a mano.
  }
}

async function iniciar() {
  avisar("");
  $("acceso").hidden = true;

  if (eventoId) {
    $("volver").href = `/evento.html?id=${eventoId}`;
    $("volver").textContent = "← Volver al evento";
  }

  try {
    if (!hackatonId) {
      await cargarListado();
      return;
    }

    if (!eventoId) {
      $("volver").href = "/hackaton.html";
      $("volver").textContent = "← Todos los hackatones";
    }
    await recargar();
    await conectarHub();
  } catch (error) {
    mostrarError(error);
  }
}

$("btn-salir-equipo").addEventListener("click", abandonar);
$("btn-editar-hackaton").addEventListener("click", abrirEdicionFicha);
$("btn-cancelar-edicion").addEventListener("click", () => {
  $("panel-editar-hackaton").hidden = true;
});

$("form-editar-hackaton").addEventListener("submit", async envio => {
  envio.preventDefault();
  if (!hackaton) return;
  const campos = envio.currentTarget.elements;
  const fechaLimite = campos.fechaLimite.disabled
    ? hackaton.fechaLimiteInscripcion
    : aIso(campos.fechaLimite.value, campos.horaLimite.value);

  $("form-editar-enviar").disabled = true;
  try {
    await peticion(`/api/hackatones/${hackatonId}`, {
      method: "PUT",
      body: {
        descripcion: campos.descripcion.value || null,
        minMiembrosEquipo: Number(campos.minMiembros.value),
        maxMiembrosEquipo: Number(campos.maxMiembros.value),
        aforoTotalParticipantes: campos.aforoTotal.value ? Number(campos.aforoTotal.value) : null,
        fechaLimiteInscripcion: fechaLimite,
        resultados: campos.resultados.value || null
      }
    });
    $("panel-editar-hackaton").hidden = true;
    avisar("Ficha del hackatón actualizada.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  } finally {
    $("form-editar-enviar").disabled = false;
  }
});

$("form-galeria").addEventListener("submit", async envio => {
  envio.preventDefault();
  const formulario = envio.currentTarget;
  const campos = formulario.elements;
  const archivo = campos.archivo.files?.[0] ?? null;
  const url = campos.url.value.trim();
  const pie = campos.pie.value.trim() || null;

  if (!archivo && !url) {
    avisar("Selecciona una imagen o pega una URL válida.");
    return;
  }

  $("form-galeria-enviar").disabled = true;
  try {
    if (archivo) {
      const cuerpo = new FormData();
      cuerpo.append("archivo", archivo);
      if (pie) cuerpo.append("pie", pie);
      await peticion(`/api/hackatones/${hackatonId}/galeria/archivo`, {
        method: "POST",
        body: cuerpo
      });
    } else {
      await peticion(`/api/hackatones/${hackatonId}/galeria`, {
        method: "POST",
        body: { url, pie }
      });
    }
    formulario.reset();
    avisar("Foto añadida a la galería.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  } finally {
    $("form-galeria-enviar").disabled = false;
  }
});

$("form-filtro").addEventListener("submit", async envio => {
  envio.preventDefault();
  filtro = envio.currentTarget.elements.habilidad.value.trim();
  try {
    await cargarEquipos();
  } catch (error) {
    mostrarError(error);
  }
});

$("form-equipo").addEventListener("submit", async envio => {
  envio.preventDefault();
  const formulario = envio.currentTarget;
  const campos = formulario.elements;
  const habilidades = campos.habilidades.value
    .split(",").map(habilidad => habilidad.trim()).filter(habilidad => habilidad.length > 0);

  $("form-equipo-enviar").disabled = true;
  try {
    await peticion(`/api/hackatones/${hackatonId}/equipos`, {
      method: "POST",
      body: {
        nombre: campos.nombre.value,
        descripcion: campos.descripcion.value || null,
        capacidadMaxima: Number(campos.capacidad.value),
        habilidades
      }
    });
    avisar("Equipo creado.");
    formulario.reset();
    await recargar();
  } catch (error) {
    mostrarError(error);
  } finally {
    $("form-equipo-enviar").disabled = false;
  }
});

$("form-resultados").addEventListener("submit", async envio => {
  envio.preventDefault();
  const filas = Array.from($("lista-equipos-resultados").children);
  const resultados = [];
  for (const fila of filas) {
    const incluir = fila.querySelector('input[name="incluir"]');
    if (!incluir?.checked) continue;
    const posicion = Number(fila.querySelector('input[name="posicion"]').value);
    const puntuacionBruta = fila.querySelector('input[name="puntuacion"]').value.trim();
    const mencionBruta = fila.querySelector('input[name="mencion"]').value.trim();
    resultados.push({
      equipoId: Number(fila.dataset.equipoId),
      posicion,
      puntuacion: puntuacionBruta === "" ? null : Number(puntuacionBruta),
      mencion: mencionBruta === "" ? null : mencionBruta
    });
  }

  if (resultados.length === 0) {
    avisar("Selecciona al menos un equipo para publicar la clasificación.");
    return;
  }

  if (!confirm("¿Publicar resultados y cerrar definitivamente las inscripciones?")) return;

  $("form-resultados-enviar").disabled = true;
  try {
    await peticion(`/api/hackatones/${hackatonId}/resultados`, {
      method: "POST",
      body: { resultados }
    });
    avisar("Clasificación final publicada.");
    await recargar();
  } catch (error) {
    mostrarError(error);
  } finally {
    $("form-resultados-enviar").disabled = false;
  }
});

$("form-chat-equipo").addEventListener("submit", async envio => {
  envio.preventDefault();
  const conversacionId = participacion.equipo?.conversacionId;
  if (!conversacionId) return;
  const formulario = envio.currentTarget;
  const texto = formulario.elements.texto.value;
  $("form-chat-enviar").disabled = true;
  try {
    await peticion(`/api/conversaciones/${conversacionId}/mensajes`, {
      method: "POST",
      body: { texto }
    });
    formulario.reset();
    await cargarChatEquipo();
  } catch (error) {
    mostrarError(error);
  } finally {
    $("form-chat-enviar").disabled = false;
  }
});

$("acceso").addEventListener("submit", async envio => {
  envio.preventDefault();
  try {
    await iniciarSesionDesarrollo($("acceso-usuario").value);
    await iniciar();
  } catch (error) {
    avisar(error.message);
  }
});

await iniciar();
