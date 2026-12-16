// Mi agenda: eventos a los que el usuario ha dicho que asistirá.
import { ErrorApi, iniciarSesionDesarrollo } from "./api.js";
import { pedirSesion, peticion } from "./sesion.js";
import { pintarPush } from "./push.js";
import { pintarTelegram } from "./telegram.js";

const $ = id => document.getElementById(id);

function avisar(mensaje) {
  $("aviso").textContent = mensaje;
  $("aviso").hidden = !mensaje;
}

function crear(etiqueta, clase, contenido) {
  const el = document.createElement(etiqueta);
  el.className = clase;
  el.textContent = contenido;
  return el;
}

function tarjeta(evento) {
  const a = crear("a",
    "rounded border border-warm-border bg-light-surface p-4 hover:border-light-primary flex flex-col gap-2", "");
  a.href = `/evento.html?id=${Number(evento.id)}`;

  const cuando = new Intl.DateTimeFormat("es-ES", {
    timeZone: "Europe/Madrid", weekday: "short", day: "numeric", month: "short",
    hour: "2-digit", minute: "2-digit"
  }).format(new Date(evento.fechaHora));
  const etiqueta = evento.cancelado
    ? "bg-warning-container text-on-warning-container"
    : "bg-success-container text-on-success-container";

  const cabecera = crear("div", "flex items-center justify-between gap-2", "");
  cabecera.append(
    crear("span", "font-label text-label-sm text-navy-ink", cuando),
    crear("span", `px-2 py-0.5 rounded-full font-label text-label-sm ${etiqueta}`,
      evento.cancelado ? "Cancelado" : "Asistiré")
  );
  a.append(
    cabecera,
    crear("h3", "font-headline text-title-md text-light-on-surface", evento.nombre),
    crear("span", "text-body-sm text-light-on-surface-variant", evento.direccion)
  );
  return a;
}

function pintar(eventos) {
  const ahora = new Date();
  const mios = eventos.filter(e => e.asisto && !e.esHackaton);
  const proximos = mios.filter(e => new Date(e.fechaHora) >= ahora);
  const pasados = mios.filter(e => new Date(e.fechaHora) < ahora).reverse();

  $("eventos-titulo").textContent =
    `Eventos confirmados (${proximos.filter(e => !e.cancelado).length})`;
  $("eventos-proximos").replaceChildren(...(proximos.length
    ? proximos.map(tarjeta)
    : [crear("p", "text-body-md text-light-on-surface-variant",
      "Todavía no te has apuntado a ningún evento próximo.")]));
  $("eventos-pasados").replaceChildren(...pasados.map(tarjeta));
  $("eventos-pasados-bloque").hidden = !pasados.length;
}

function estadoHackatonTarjeta(item) {
  if (item.cancelado) {
    return { clase: "bg-warning-container text-on-warning-container", texto: "Cancelado" };
  }
  if (item.equipo) {
    const rol = item.equipo.esCapitan ? "Capitán" : "Miembro";
    return {
      clase: "bg-success-container text-on-success-container",
      texto: `Equipo «${item.equipo.nombre}» (${rol})`
    };
  }
  if ((item.solicitudes ?? []).length > 0) {
    return {
      clase: "bg-light-secondary-container text-light-on-secondary-container",
      texto: item.solicitudes.length === 1
        ? "Solicitud pendiente"
        : `${item.solicitudes.length} solicitudes pendientes`
    };
  }
  return { clase: "bg-success-container text-on-success-container", texto: "Asistiré" };
}

function tarjetaHackaton(item) {
  const a = crear("a",
    "rounded border border-coral-accent bg-light-surface p-4 hover:border-light-primary flex flex-col gap-2", "");
  a.href = item.hackatonId
    ? `/hackaton.html?id=${Number(item.hackatonId)}&eventoId=${Number(item.eventoId)}`
    : `/evento.html?id=${Number(item.eventoId)}`;

  const cuando = new Intl.DateTimeFormat("es-ES", {
    timeZone: "Europe/Madrid", weekday: "short", day: "numeric", month: "short",
    hour: "2-digit", minute: "2-digit"
  }).format(new Date(item.fechaHora));
  const estado = estadoHackatonTarjeta(item);

  const cabecera = crear("div", "flex flex-wrap items-center justify-between gap-2", "");
  cabecera.append(
    crear("span", "font-label text-label-sm text-navy-ink", cuando),
    crear("span", `px-2 py-0.5 rounded-full font-label text-label-sm ${estado.clase}`, estado.texto)
  );
  a.append(
    cabecera,
    crear("h3", "font-headline text-title-md text-light-on-surface", item.nombre),
    crear("span", "text-body-sm text-light-on-surface-variant", item.direccion)
  );

  if (!item.equipo && (item.solicitudes ?? []).length > 0) {
    const nombres = item.solicitudes.map(s => s.equipoNombre).join(", ");
    a.append(crear("span", "text-body-sm text-light-on-surface-variant", `Pendiente en: ${nombres}`));
  } else if (item.equipo && item.asisto) {
    a.append(crear("span", "text-body-sm text-light-on-surface-variant", "Asistencia confirmada"));
  }
  return a;
}

function pintarHackatones(items) {
  const ahora = new Date();
  const proximos = items.filter(h => new Date(h.fechaHora) >= ahora);
  const pasados = items.filter(h => new Date(h.fechaHora) < ahora).reverse();

  $("hackatones-titulo").textContent =
    `Hackatones y equipo (${proximos.filter(h => !h.cancelado).length})`;
  $("hackatones-proximos").replaceChildren(...(proximos.length
    ? proximos.map(tarjetaHackaton)
    : [crear("p", "text-body-md text-light-on-surface-variant",
      "Todavía no participas en ningún hackatón próximo.")]));
  $("hackatones-pasados").replaceChildren(...pasados.map(tarjetaHackaton));
  $("hackatones-pasados-bloque").hidden = !pasados.length;
}

const fechaCorta = instante => new Intl.DateTimeFormat("es-ES", {
  timeZone: "Europe/Madrid", day: "numeric", month: "long", hour: "2-digit", minute: "2-digit"
}).format(new Date(instante));

function textoAviso({ tipo, nombre, fechaHora }) {
  if (tipo === "Cancelacion") return `Se ha cancelado «${nombre}».`;
  if (tipo === "Recordatorio") return `Recordatorio: «${nombre}» es el ${fechaCorta(fechaHora)}.`;
  return `«${nombre}» ha cambiado de hora: ahora es el ${fechaCorta(fechaHora)}.`;
}

function pintarAvisos(avisos) {
  $("avisos-lista").replaceChildren(...avisos.map(aviso => {
    const enlace = crear("a",
      "rounded border border-warm-border bg-warning-container text-on-warning-container p-3 flex flex-col gap-1", "");
    enlace.href = `/evento.html?id=${Number(aviso.eventoId)}`;
    enlace.append(
      crear("span", "font-label text-label-lg", textoAviso(aviso)),
      crear("span", "text-body-sm", `Aviso del ${fechaCorta(aviso.creadoEn)}`)
    );
    const elemento = document.createElement("li");
    elemento.append(enlace);
    return elemento;
  }));
  $("avisos").hidden = !avisos.length;
}

const rutaAvisosTrayecto = "/api/avisos/trayectos";
let cursorAvisosTrayecto = null;
let consultaAvisosTrayecto = 0;

function tarjetaAvisoTrayecto(aviso) {
  const elemento = crear("li",
    "rounded border border-warm-border bg-light-surface p-3 flex flex-col gap-2", "");
  elemento.append(
    crear("h3", "font-label text-label-lg", "Trayecto #" + aviso.trayectoId),
    crear("p", "text-body-md", aviso.texto)
  );

  const estado = crear("p", "text-body-sm", fechaCorta(aviso.creadoEn) + (aviso.leido ? " · Leído" : " · Sin leer"));
  elemento.append(estado);
  if (!aviso.leido) {
    const boton = crear("button",
      "self-start px-4 py-2 rounded-full border border-light-primary text-light-on-primary font-label text-label-lg",
      "Marcar como leído");
    boton.type = "button";
    boton.setAttribute("aria-label", "Marcar como leído el aviso del trayecto #" + aviso.trayectoId);
    estado.tabIndex = -1;
    boton.addEventListener("click", async () => {
      boton.disabled = true;
      $("avisos-trayecto-estado").textContent = "";
      try {
        await peticion(rutaAvisosTrayecto + "/" + aviso.id + "/leido", { method: "PUT" });
        estado.textContent = fechaCorta(aviso.creadoEn) + " · Leído";
        boton.remove();
        if (estado.isConnected) estado.focus();
      } catch {
        if (boton.isConnected) {
          $("avisos-trayecto-estado").textContent = "No se pudo marcar el aviso como leído.";
          boton.disabled = false;
        }
      }
    });
    elemento.append(boton);
  }
  return elemento;
}

async function cargarAvisosTrayecto(anteriores = false) {
  const numeroConsulta = ++consultaAvisosTrayecto;
  const seccion = $("avisos-trayecto");
  const lista = $("avisos-trayecto-lista");
  const estado = $("avisos-trayecto-estado");
  const boton = $("avisos-trayecto-anteriores");
  boton.disabled = true;
  try {
    const pagina = await peticion(anteriores
      ? rutaAvisosTrayecto + "?antesDeId=" + cursorAvisosTrayecto
      : rutaAvisosTrayecto);
    if (numeroConsulta !== consultaAvisosTrayecto) return;
    if (!anteriores) lista.replaceChildren();
    lista.append(...pagina.avisos.map(tarjetaAvisoTrayecto));
    cursorAvisosTrayecto = pagina.siguienteCursorId ?? null;
    boton.hidden = cursorAvisosTrayecto === null;
    estado.textContent = lista.childElementCount ? "" : "Todavía no tienes avisos de trayectos.";
    seccion.hidden = false;
    if (!anteriores && window.location.hash === "#avisos-trayecto") {
      $("avisos-trayecto-titulo").focus();
    }
  } catch (error) {
    if (numeroConsulta !== consultaAvisosTrayecto) return;
    if (error instanceof ErrorApi && [401, 403, 404].includes(error.status)) {
      seccion.hidden = true;
      cursorAvisosTrayecto = null;
      lista.replaceChildren();
      return;
    }
    seccion.hidden = false;
    estado.textContent = "No se pudieron cargar los avisos de trayectos.";
  } finally {
    if (numeroConsulta === consultaAvisosTrayecto) boton.disabled = false;
  }
}

function tarjetaViaje(viaje) {
  const a = crear("a",
    "rounded border border-warm-border bg-light-surface p-4 hover:border-light-primary flex flex-col gap-2", "");
  a.href = viaje.eventoId ? `/trayectos.html?eventoId=${Number(viaje.eventoId)}` : "/trayectos.html";

  const cuando = new Intl.DateTimeFormat("es-ES", {
    timeZone: "Europe/Madrid", weekday: "short", day: "numeric", month: "short",
    hour: "2-digit", minute: "2-digit"
  }).format(new Date(viaje.salida));
  const estado = viaje.cancelado ? "Cancelado"
    : viaje.rol === "Conductor" ? "Conductor"
    : viaje.estado === "Confirmado" ? "Plaza confirmada" : "Solicitud pendiente";
  const clase = viaje.cancelado || viaje.estado === "Pendiente"
    ? "bg-warning-container text-on-warning-container"
    : "bg-success-container text-on-success-container";

  const cabecera = crear("div", "flex items-center justify-between gap-2", "");
  cabecera.append(
    crear("span", "font-label text-label-sm text-navy-ink", cuando),
    crear("span", `px-2 py-0.5 rounded-full font-label text-label-sm ${clase}`, estado)
  );
  const destino = viaje.eventoNombre ? `Hacia ${viaje.eventoNombre}` : "Trayecto a Tajamar";
  a.append(
    cabecera,
    crear("h3", "font-headline text-title-md text-light-on-surface", destino),
    crear("span", "text-body-sm text-light-on-surface-variant",
      [viaje.origenZona ? `Sale de ${viaje.origenZona}` : "", viaje.rol === "Conductor"
        ? `Plazas libres: ${Number(viaje.plazasLibres)}` : ""].filter(Boolean).join(" · ")
      || "Consulta los detalles en Trayectos")
  );
  return a;
}

function pintarViajes(viajes) {
  const ahora = new Date();
  const proximos = viajes.filter(v => new Date(v.salida) >= ahora);
  const pasados = viajes.filter(v => new Date(v.salida) < ahora).reverse();

  $("viajes-titulo").textContent = `Mis viajes (${proximos.filter(v => !v.cancelado).length})`;
  $("viajes-proximos").replaceChildren(...(proximos.length
    ? proximos.map(tarjetaViaje)
    : [crear("p", "text-body-md text-light-on-surface-variant",
      "No tienes viajes próximos. Busca o publica uno en Trayectos.")]));
  $("viajes-pasados").replaceChildren(...pasados.map(tarjetaViaje));
  $("viajes-pasados-bloque").hidden = pasados.length === 0;
}

async function cargar() {
  $("acceso").hidden = true;
  try {
    const [eventos, avisos, hackatones, viajes] = await Promise.all([
      peticion("/api/eventos"),
      peticion("/api/eventos/avisos"),
      peticion("/api/agenda/hackatones"),
      peticion("/api/agenda/viajes")
    ]);
    pintar(eventos);
    pintarHackatones(hackatones);
    pintarViajes(viajes);
    pintarAvisos(avisos);
    cargarAvisosTrayecto();
    await pintarTelegram();
    avisar("");
    // Sin esperar: el service worker puede tardar o no estar.
    pintarPush().catch(() => {});
  } catch (error) {
    if (error instanceof ErrorApi && error.status === 401) {
      await pedirSesion($("aviso"), $("acceso"));
    } else {
      avisar(error.message);
    }
  }
}

$("acceso").addEventListener("submit", async envio => {
  envio.preventDefault();
  try {
    await iniciarSesionDesarrollo($("acceso-usuario").value);
    await cargar();
  } catch (error) {
    avisar(error.message);
  }
});

$("avisos-trayecto-anteriores").addEventListener("click", () => cargarAvisosTrayecto(true));

navigator.serviceWorker?.addEventListener("message", evento => {
  if (evento.data?.tipo === "avisos-trayecto") cargarAvisosTrayecto();
});
window.addEventListener("hashchange", () => {
  if (window.location.hash === "#avisos-trayecto") cargarAvisosTrayecto();
});
await cargar();
