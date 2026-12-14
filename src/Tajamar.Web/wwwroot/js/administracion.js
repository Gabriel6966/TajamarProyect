import { solicitarApi } from "./api.js";
import { dejarDeRecibirPush } from "./push-dispositivo.js";

const rutaDenuncias = "/api/admin/denuncias";
const categorias = {
  "acoso-o-insultos": "Acoso o insultos",
  spam: "Spam",
  otro: "Otro"
};
const fechas = new Intl.DateTimeFormat("es-ES", {
  day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", timeZone: "Europe/Madrid"
});

const porId = new Map();
const pendientes = document.querySelector("#denuncias-pendientes");
const resueltas = document.querySelector("#denuncias-resueltas");
const plantilla = document.querySelector("#tarjeta-denuncia");
const tituloPendientes = document.querySelector("#titulo-pendientes");
const anuncio = document.querySelector("#estado-operacion");
const aviso = document.querySelector("#error-operacion");
const recuperacion = document.querySelector("#recuperacion");
const enlaceLogin = document.querySelector("#enlace-login");
const botonSalir = document.querySelector("#salir");
const pendientesVacias = document.querySelector("#pendientes-vacias");
const resueltasVacias = document.querySelector("#resueltas-vacias");
const cargaPendientes = document.querySelector("#carga-pendientes");
const botonCarga = document.querySelector("#cargar-pendientes");
const paneles = document.querySelector("#paneles");

let cursor = null;
let colaConfirmada = false;
let colaEnCurso = false;
let bloqueado = false;
let seleccion = null;

function consultar(ruta, opciones = {}) {
  return solicitarApi(ruta, { ...opciones, requiereAuth: false });
}

async function cambiar(ruta, method) {
  const { token } = await consultar("/api/acceso/csrf");
  if (typeof token !== "string" || !token) throw new Error("Protección de la petición no disponible.");
  return consultar(ruta, { method, headers: { "X-CSRF-TOKEN": token } });
}

function escribirSeleccion(id) {
  const url = new URL(location.href);
  if (id === null) url.searchParams.delete("denuncia");
  else url.searchParams.set("denuncia", String(id));
  history.replaceState(null, "", url);
}

function vaciarPanel() {
  bloqueado = true;
  seleccion = null;
  porId.clear();
  pendientes.replaceChildren();
  resueltas.replaceChildren();
  anuncio.textContent = "";
  paneles.hidden = true;
}

function mostrarDenegacion(error) {
  if (error.status !== 401 && error.status !== 403) return false;

  vaciarPanel();
  escribirSeleccion(null);
  const sinSesion = error.status === 401;
  aviso.textContent = sinSesion
    ? "Tu sesión ya no está activa. Vuelve a iniciar sesión."
    : "Tu cuenta no tiene acceso a la administración de denuncias.";
  enlaceLogin.hidden = !sinSesion;
  botonSalir.hidden = sinSesion;
  recuperacion.hidden = false;
  (sinSesion ? enlaceLogin : recuperacion.querySelector('a[href="/"]')).focus();
  return true;
}

function actualizarVacios() {
  pendientesVacias.hidden = !(colaConfirmada && cursor === null && pendientes.childElementCount === 0);
  resueltasVacias.hidden = resueltas.childElementCount > 0;
}

function crearTarjeta(denuncia) {
  const nodo = plantilla.content.firstElementChild.cloneNode(true);
  const buscar = selector => nodo.querySelector(selector);
  const ver = buscar("[data-ver]");
  const panelDetalle = buscar("[data-detalle]");
  const resolver = buscar("[data-resolver]");
  const tarjeta = {
    id: denuncia.id,
    estado: null,
    nodo, ver, panelDetalle, resolver,
    informacion: buscar("[data-informacion]"),
    estadoDetalle: buscar("[data-estado-detalle]"),
    mensaje: buscar("[data-mensaje]"),
    comentario: buscar("[data-comentario]"),
    zonaComentario: buscar("[data-comentario-contenedor]"),
    error: buscar("[data-error]")
  };

  nodo.dataset.id = String(denuncia.id);
  panelDetalle.id = `detalle-denuncia-${denuncia.id}`;
  ver.setAttribute("aria-controls", panelDetalle.id);
  ver.setAttribute("aria-label", `Ver mensaje denunciado de la denuncia ${denuncia.id}`);
  resolver.setAttribute("aria-label", `Marcar resuelta la denuncia ${denuncia.id}`);
  buscar("[data-categoria]").textContent = categorias[denuncia.categoria];
  buscar("[data-referencia]").textContent = `Denuncia #${denuncia.id}`;
  const fecha = buscar("time");
  fecha.dateTime = denuncia.creadaEn;
  fecha.textContent = fechas.format(new Date(denuncia.creadaEn));

  ver.addEventListener("click", () => {
    if (seleccion?.id === denuncia.id) cerrarDetalle();
    else abrirDetalle(denuncia.id);
  });
  resolver.addEventListener("click", () => resolverDenuncia(tarjeta));
  porId.set(denuncia.id, tarjeta);
  return tarjeta;
}

function moverAEstado(tarjeta, estado) {
  if (tarjeta.estado === estado) return;
  tarjeta.estado = estado;
  tarjeta.nodo.querySelector("[data-estado]").textContent = estado;
  tarjeta.resolver.hidden = estado === "Resuelta";

  if (estado === "Resuelta") {
    resueltas.prepend(tarjeta.nodo);
  } else {
    const siguiente = Array.from(pendientes.children).find(nodo => Number(nodo.dataset.id) > tarjeta.id);
    pendientes.insertBefore(tarjeta.nodo, siguiente ?? null);
  }
  actualizarVacios();
}

function insertarDenuncia(denuncia) {
  const tarjeta = porId.get(denuncia.id) ?? crearTarjeta(denuncia);
  // Una página que se pidió antes de resolver puede contener todavía la fila pendiente.
  if (tarjeta.estado !== "Resuelta") moverAEstado(tarjeta, denuncia.estado);
  return tarjeta;
}

async function cargarPendientes() {
  if (bloqueado || colaEnCurso) return;
  colaEnCurso = true;
  const focoEnCarga = document.activeElement === botonCarga;
  const ruta = cursor === null ? rutaDenuncias : `${rutaDenuncias}?despuesDeId=${cursor}`;
  aviso.textContent = "";
  cargaPendientes.hidden = false;
  pendientes.setAttribute("aria-busy", "true");
  botonCarga.disabled = true;

  try {
    const pagina = await consultar(ruta);
    if (bloqueado) return;
    let primeraNueva = null;
    for (const denuncia of pagina.denuncias) {
      const nueva = !porId.has(denuncia.id);
      const tarjeta = insertarDenuncia(denuncia);
      if (nueva && !primeraNueva) primeraNueva = tarjeta;
    }
    cursor = pagina.siguienteCursorId;
    colaConfirmada = true;
    botonCarga.hidden = cursor === null;
    botonCarga.textContent = "Cargar más denuncias";
    actualizarVacios();
    if (focoEnCarga) (primeraNueva?.ver ?? tituloPendientes).focus();
  } catch (error) {
    if (!bloqueado && !mostrarDenegacion(error)) {
      aviso.textContent = "No se pudieron cargar las denuncias pendientes.";
      botonCarga.textContent = "Volver a intentar";
      botonCarga.hidden = false;
    }
  } finally {
    colaEnCurso = false;
    cargaPendientes.hidden = true;
    pendientes.setAttribute("aria-busy", "false");
    botonCarga.disabled = false;
  }
}

function cerrarDetalle() {
  if (!seleccion) return;
  const tarjeta = porId.get(seleccion.id);
  if (tarjeta) {
    tarjeta.ver.setAttribute("aria-expanded", "false");
    tarjeta.panelDetalle.hidden = true;
    tarjeta.informacion.hidden = true;
    tarjeta.mensaje.textContent = "";
    tarjeta.comentario.textContent = "";
  }
  seleccion = null;
  escribirSeleccion(null);
}

function mostrarDetalle(tarjeta, mensaje) {
  tarjeta.ver.setAttribute("aria-expanded", "true");
  tarjeta.panelDetalle.hidden = false;
  tarjeta.estadoDetalle.textContent = mensaje;
}

function quitarDenuncia(id) {
  if (seleccion?.id === id) cerrarDetalle();
  const tarjeta = porId.get(id);
  if (tarjeta?.nodo.contains(document.activeElement)) tituloPendientes.focus();
  tarjeta?.nodo.remove();
  porId.delete(id);
  actualizarVacios();
  aviso.textContent = "La denuncia ya no está disponible.";
}

async function abrirDetalle(id) {
  cerrarDetalle();
  const consulta = { id };
  seleccion = consulta;
  escribirSeleccion(id);
  const tarjeta = porId.get(id);
  aviso.textContent = "";
  if (tarjeta) mostrarDetalle(tarjeta, "Cargando el mensaje denunciado…");

  try {
    const detalle = await consultar(`${rutaDenuncias}/${id}`);
    if (bloqueado || seleccion !== consulta) return;
    const visible = insertarDenuncia(detalle);
    visible.mensaje.textContent = detalle.mensaje.texto;
    visible.comentario.textContent = detalle.comentario ?? "";
    visible.zonaComentario.hidden = !detalle.comentario;
    visible.informacion.hidden = false;
    mostrarDetalle(visible, "");
  } catch (error) {
    if (bloqueado || mostrarDenegacion(error) || seleccion !== consulta) return;
    if (error.status === 404) {
      quitarDenuncia(id);
    } else {
      cerrarDetalle();
      aviso.textContent = "No se pudo cargar el mensaje. Vuelve a abrir la denuncia.";
    }
  }
}

async function resolverDenuncia(tarjeta) {
  const boton = tarjeta.resolver;
  if (bloqueado || boton.disabled || tarjeta.estado !== "Pendiente") return;
  const focoEnBoton = document.activeElement === boton;
  const seleccionInicial = seleccion;
  tarjeta.error.textContent = "";
  anuncio.textContent = "Guardando la resolución.";
  boton.disabled = true;

  try {
    const resultado = await cambiar(`${rutaDenuncias}/${tarjeta.id}/resolucion`, "PUT");
    if (bloqueado) return;
    if (resultado.id !== tarjeta.id || resultado.estado !== "Resuelta") {
      throw new Error("Respuesta de resolución no confirmada.");
    }
    const contigua = tarjeta.nodo.nextElementSibling ?? tarjeta.nodo.previousElementSibling;
    moverAEstado(tarjeta, resultado.estado);
    if (seleccion === seleccionInicial) {
      if (seleccion?.id !== tarjeta.id) cerrarDetalle();
      escribirSeleccion(tarjeta.id);
    }
    anuncio.textContent = `Denuncia #${tarjeta.id} marcada como resuelta.`;
    if (focoEnBoton && (document.activeElement === boton || document.activeElement === document.body)) {
      (contigua?.querySelector("[data-ver]") ?? tituloPendientes).focus();
    }
  } catch (error) {
    if (bloqueado || mostrarDenegacion(error)) return;
    anuncio.textContent = "";
    if (error.status === 404) {
      quitarDenuncia(tarjeta.id);
    } else {
      tarjeta.error.textContent = "No se pudo confirmar la resolución. Vuelve a intentarlo.";
    }
  } finally {
    boton.disabled = false;
    if (focoEnBoton && !bloqueado && !boton.hidden && document.activeElement === document.body) boton.focus();
  }
}

botonCarga.addEventListener("click", cargarPendientes);
botonSalir.addEventListener("click", async () => {
  botonSalir.disabled = true;
  aviso.textContent = "";
  try {
    await cambiar("/api/acceso/sesion", "DELETE");
    vaciarPanel();
    await dejarDeRecibirPush();
    location.replace("/login.html");
  } catch (error) {
    if (!mostrarDenegacion(error)) {
      aviso.textContent = "No se pudo confirmar el cierre de sesión. Vuelve a intentarlo.";
      botonSalir.focus();
    }
  } finally {
    botonSalir.disabled = false;
  }
});

window.addEventListener("pagehide", vaciarPanel);
window.addEventListener("pageshow", evento => {
  if (evento.persisted) location.reload();
});

const parametro = new URL(location.href).searchParams.get("denuncia");
const idInicial = /^[1-9]\d{0,9}$/.test(parametro ?? "") ? Number(parametro) : null;
await cargarPendientes();
if (!bloqueado && idInicial !== null && idInicial <= 2147483647 && !seleccion) {
  await abrirDetalle(idInicial);
}
