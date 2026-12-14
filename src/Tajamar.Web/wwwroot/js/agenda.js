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

async function cargar() {
  $("acceso").hidden = true;
  try {
    const [eventos, avisos, hackatones] = await Promise.all([
      peticion("/api/eventos"),
      peticion("/api/eventos/avisos"),
      peticion("/api/agenda/hackatones")
    ]);
    pintar(eventos);
    pintarHackatones(hackatones);
    pintarAvisos(avisos);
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

await cargar();
