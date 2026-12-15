// Ficha, publicación, edición y asistencia de un evento.
import { ErrorApi, iniciarSesionDesarrollo } from "./api.js";
import { pedirSesion, peticion } from "./sesion.js";
import { crearIcs, enlaceGoogle, enlaceOutlook } from "./exportar.js";

const ZONA = "Europe/Madrid";
const $ = id => document.getElementById(id);
const formulario = $("form-evento");
const campos = formulario.elements;

const parametros = new URLSearchParams(location.search);
const parametro = Number(parametros.get("id"));
const eventoId = Number.isInteger(parametro) && parametro > 0 ? parametro : null;
const premarcarHackaton = parametros.get("hackaton") === "1";
let evento = null;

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

// Fecha y hora de un instante tal como se ven en Madrid.
function enMadrid(instante) {
  const partes = Object.fromEntries(new Intl.DateTimeFormat("en-CA", {
    timeZone: ZONA, hourCycle: "h23",
    year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit"
  }).formatToParts(instante).map(p => [p.type, p.value]));
  return { fecha: `${partes.year}-${partes.month}-${partes.day}`, hora: `${partes.hour}:${partes.minute}` };
}

// Convierte una fecha y hora de Madrid a ISO con su desfase (verano o invierno).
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

function pintarFicha() {
  const instante = new Date(evento.fechaHora);
  const estado = evento.cancelado ? " · Cancelado" : evento.finalizado ? " · Finalizado" : "";
  $("ficha-tipo").textContent = `${evento.esHackaton ? "Hackatón" : "Evento general"}${estado}`;
  $("ficha-nombre").textContent = evento.nombre;
  $("ficha-fecha").textContent = new Intl.DateTimeFormat("es-ES",
    { timeZone: ZONA, weekday: "long", day: "numeric", month: "long", year: "numeric" }).format(instante);
  $("ficha-hora").textContent = enMadrid(instante).hora;
  $("ficha-direccion").textContent = evento.direccion;
  $("ficha-asistentes").textContent =
    evento.asistentes === 1 ? "1 persona" : `${evento.asistentes} personas`;

  const web = /^https?:\/\//i.test(evento.web ?? "") ? evento.web : null;
  $("ficha-web").hidden = !web;
  if (web) $("ficha-web").href = web;

  const cerrado = evento.cancelado || evento.finalizado;
  $("link-coche").hidden = cerrado;
  $("link-coche").href = `/trayectos.html?eventoId=${evento.id}`;
  $("btn-asistir").hidden = cerrado;
  $("btn-asistir").textContent = evento.asisto ? "✓ Asistiré (quitar)" : "Asistiré";
  $("ficha-propietario").hidden =
    evento.cancelado || !evento.esMio;

  $("ficha-exportar").hidden = evento.cancelado;
  $("link-google").href = enlaceGoogle(evento);
  $("link-outlook").href = enlaceOutlook(evento);

  $("panel-ficha").hidden = false;
  $("panel-publicar").hidden = true;
}

// Un evento marcado como hackatón tiene su ficha de equipos en su propia pantalla.
async function enlazarHackaton() {
  const panel = $("ficha-hackaton");
  const configurar = $("panel-configurar-hackaton");
  panel.hidden = true;
  configurar.hidden = true;
  if (!evento.esHackaton) return;

  try {
    const hackatones = await peticion(`/api/hackatones?eventoId=${eventoId}`);
    const hackaton = hackatones[0];
    if (hackaton) {
      $("link-hackaton").href = `/hackaton.html?id=${hackaton.id}&eventoId=${eventoId}`;
      panel.hidden = false;
      return;
    }

    if (evento.esMio && !evento.cancelado && !evento.finalizado) {
      const local = enMadrid(new Date(evento.fechaHora));
      const formHackaton = $("form-hackaton").elements;
      formHackaton.fechaLimite.value = local.fecha;
      formHackaton.horaLimite.value = local.hora;
      configurar.hidden = false;
    }
  } catch {
    // Si no hay hackatón asociado o falla la consulta, no se ofrece el acceso.
  }
}

// En un hackatón la web es opcional.
function ajustarWeb() {
  const hackaton = campos.esHackaton.checked;
  campos.web.required = !hackaton;
  $("web-etiqueta").textContent = hackaton ? "Web del evento (opcional)" : "Web del evento";
}

function mostrarFormulario() {
  formulario.reset();
  const editando = evento !== null;
  $("form-titulo").textContent = editando ? "Editar evento" : "Publicar nuevo evento";
  $("form-enviar").textContent = editando ? "Guardar cambios" : "Publicar evento";
  if (editando) {
    const local = enMadrid(new Date(evento.fechaHora));
    campos.nombre.value = evento.nombre;
    campos.direccion.value = evento.direccion;
    campos.fecha.value = local.fecha;
    campos.hora.value = local.hora;
    campos.web.value = evento.web ?? "";
    campos.esHackaton.checked = evento.esHackaton;
  } else if (premarcarHackaton) {
    campos.esHackaton.checked = true;
    $("form-titulo").textContent = "Publicar nuevo hackatón";
  }
  ajustarWeb();
  $("panel-publicar").hidden = false;
  $("panel-ficha").hidden = true;
}

async function cargar() {
  avisar("");
  $("acceso").hidden = true;

  try {
    if (!eventoId) {
      // Consulta vacía: solo comprueba que hay sesión antes de mostrar el formulario.
      await peticion("/api/eventos?desde=2100-01-01T00:00:00Z");
      mostrarFormulario();
      return;
    }

    evento = await peticion(`/api/eventos/${eventoId}`);
    pintarFicha();
    await enlazarHackaton();
  } catch (error) {
    mostrarError(error);
  }
}

$("btn-asistir").addEventListener("click", async () => {
  $("btn-asistir").disabled = true;
  try {
    const estado = await peticion(`/api/eventos/${eventoId}/asistencia`,
      { method: evento.asisto ? "DELETE" : "PUT" });
    evento = { ...evento, asistentes: estado.asistentes, asisto: estado.asisto };
    avisar("");
    pintarFicha();
  } catch (error) {
    mostrarError(error);
  } finally {
    $("btn-asistir").disabled = false;
  }
});

$("btn-ics").addEventListener("click", () => {
  const archivo = new Blob([crearIcs(evento)], { type: "text/calendar;charset=utf-8" });
  const enlace = document.createElement("a");
  enlace.href = URL.createObjectURL(archivo);
  enlace.download = `evento-${eventoId}.ics`;
  enlace.click();
  setTimeout(() => URL.revokeObjectURL(enlace.href), 1000);
});

$("btn-editar").addEventListener("click", () => {
  avisar("");
  mostrarFormulario();
});

$("btn-cancelar-evento").addEventListener("click", async () => {
  if (!confirm("¿Cancelar este evento? No se puede deshacer.")) return;
  try {
    await peticion(`/api/eventos/${eventoId}/cancelar`, { method: "POST" });
    await cargar();
    avisar("Evento cancelado.");
  } catch (error) {
    mostrarError(error);
  }
});

campos.esHackaton.addEventListener("change", ajustarWeb);

formulario.addEventListener("submit", async envio => {
  envio.preventDefault();
  $("form-enviar").disabled = true;
  const body = {
    nombre: campos.nombre.value,
    direccion: campos.direccion.value,
    fechaHora: aIso(campos.fecha.value, campos.hora.value),
    web: campos.web.value || null,
    esHackaton: campos.esHackaton.checked,
    latitud: evento?.latitud ?? null,
    longitud: evento?.longitud ?? null
  };

  try {
    const guardado = await peticion(eventoId ? `/api/eventos/${eventoId}` : "/api/eventos",
      { method: eventoId ? "PUT" : "POST", body });
    const resultado = guardado.posibleDuplicado ? "duplicado" : "guardado";
    location.assign(`/evento.html?id=${guardado.evento.id}&aviso=${resultado}`);
  } catch (error) {
    mostrarError(error);
    $("form-enviar").disabled = false;
  }
});

$("form-hackaton").addEventListener("submit", async envio => {
  envio.preventDefault();
  const datos = envio.currentTarget.elements;
  const boton = $("form-hackaton-enviar");
  boton.disabled = true;
  try {
    const creado = await peticion(`/api/eventos/${eventoId}/hackaton`, {
      method: "POST",
      body: {
        descripcion: datos.descripcion.value || null,
        minMiembrosEquipo: Number(datos.minMiembros.value),
        maxMiembrosEquipo: Number(datos.maxMiembros.value),
        aforoTotalParticipantes: datos.aforoTotal.value ? Number(datos.aforoTotal.value) : null,
        fechaLimiteInscripcion: aIso(datos.fechaLimite.value, datos.horaLimite.value)
      }
    });
    location.assign(`/hackaton.html?id=${creado.id}&eventoId=${eventoId}`);
  } catch (error) {
    mostrarError(error);
    boton.disabled = false;
  }
});

$("acceso").addEventListener("submit", async envio => {
  envio.preventDefault();
  try {
    await iniciarSesionDesarrollo($("acceso-usuario").value);
    await cargar();
  } catch (error) {
    avisar(error.message);
  }
});

await cargar();

const aviso = new URLSearchParams(location.search).get("aviso");
if (evento && aviso === "guardado") avisar("Evento guardado.");
if (evento && aviso === "duplicado") {
  avisar("Evento guardado. Ojo: ya hay otro con la misma web ese día.");
}
