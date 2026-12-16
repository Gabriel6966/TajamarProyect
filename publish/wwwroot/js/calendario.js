// Vistas mes, semana, día y agenda.
import { ErrorApi, iniciarSesionDesarrollo, solicitarApi } from "./api.js";
import { pedirSesion } from "./sesion.js";

const ZONA = "Europe/Madrid";
const $ = id => document.getElementById(id);
const pestanas = document.querySelectorAll(".cal-tab");
const paneles = document.querySelectorAll(".cal-panel");

let eventos = [];
let vistaActual = "mensual";

// Los días del calendario se guardan como fechas a medianoche UTC para que no cambien al sumar.
const claveDeInstante = instante =>
  new Intl.DateTimeFormat("en-CA", { timeZone: ZONA }).format(instante);
const desdeClave = clave => new Date(`${clave}T00:00:00Z`);
const claveDe = dia => dia.toISOString().slice(0, 10);
const sumarDias = (dia, n) => new Date(dia.getTime() + n * 86400000);
const lunesDe = dia => sumarDias(dia, -((dia.getUTCDay() + 6) % 7));
const hoy = () => desdeClave(claveDeInstante(new Date()));

let fecha = hoy();

const texto = (dia, opciones) =>
  new Intl.DateTimeFormat("es-ES", { timeZone: "UTC", ...opciones }).format(dia);
const hora = evento =>
  new Intl.DateTimeFormat("es-ES", { timeZone: ZONA, hour: "2-digit", minute: "2-digit" })
    .format(new Date(evento.fechaHora));
const mayuscula = t => t.charAt(0).toUpperCase() + t.slice(1);
const delDia = clave => eventos.filter(e => claveDeInstante(new Date(e.fechaHora)) === clave);
const nombre = e => (e.cancelado ? `${e.nombre} (cancelado)` : e.nombre);

function crear(etiqueta, clase, contenido) {
  const el = document.createElement(etiqueta);
  if (clase) el.className = clase;
  if (contenido !== undefined) el.textContent = contenido;
  return el;
}

function enlace(evento, clase) {
  const a = crear("a", evento.cancelado ? `${clase} line-through` : clase);
  a.href = `/evento.html?id=${Number(evento.id)}`;
  return a;
}

function tarjeta(evento, detalle) {
  const borde = evento.esHackaton
    ? "border-coral-accent bg-warm-cream"
    : "border-light-outline-variant";
  const a = enlace(evento, `rounded border ${borde} p-3 flex flex-col gap-1`);
  a.append(
    crear("span", "font-label text-label-sm text-light-on-surface-variant", detalle),
    crear("span", "font-headline text-title-md text-navy-ink", nombre(evento)),
    crear("span", "text-body-sm text-light-on-surface-variant",
      `${evento.esHackaton ? "Hackatón" : "Evento general"} · ${evento.direccion}`)
  );
  return a;
}

const vacio = mensaje => crear("p", "text-body-md text-light-on-surface-variant p-3", mensaje);
const llenar = (contenedor, elementos, mensaje) =>
  contenedor.replaceChildren(...(elementos.length ? elementos : [vacio(mensaje)]));

function pintarMes() {
  const primero = new Date(Date.UTC(fecha.getUTCFullYear(), fecha.getUTCMonth(), 1));
  const ultimo = new Date(Date.UTC(fecha.getUTCFullYear(), fecha.getUTCMonth() + 1, 0));
  const celdas = [];
  const fin = sumarDias(lunesDe(ultimo), 6);

  for (let dia = lunesDe(primero); dia <= fin; dia = sumarDias(dia, 1)) {
    const fuera = dia.getUTCMonth() !== fecha.getUTCMonth();
    const esHoy = claveDe(dia) === claveDe(hoy());
    const celda = crear("div", "min-h-24 p-2 text-body-sm flex flex-col gap-1");
    if (fuera) celda.classList.add("text-light-on-surface-variant");
    if (esHoy) celda.classList.add("bg-warm-sand", "font-bold");
    celda.append(crear("span", "", esHoy ? `${dia.getUTCDate()} (Hoy)` : String(dia.getUTCDate())));

    for (const evento of delDia(claveDe(dia))) {
      const color = evento.esHackaton
        ? "bg-coral-accent text-on-coral-accent"
        : "bg-navy-ink text-on-navy-ink";
      const a = enlace(evento, `evento-mes px-1.5 py-1 rounded ${color} text-label-sm truncate`);
      a.textContent = evento.esHackaton ? `◆ ${nombre(evento)}` : nombre(evento);
      a.setAttribute("aria-label",
        `${evento.esHackaton ? "Hackatón" : "Evento"}: ${nombre(evento)}, ${lineaFecha(evento)}`);
      a.title = `${hora(evento)} · ${evento.nombre}`;
      celda.append(a);
    }
    celdas.push(celda);
  }
  $("rejilla-mes").replaceChildren(...celdas);
}

const lineaFecha = evento => {
  const dia = desdeClave(claveDeInstante(new Date(evento.fechaHora)));
  return `${mayuscula(texto(dia, { weekday: "long", day: "numeric", month: "short" }))} · ${hora(evento)}`;
};

function pintarSemana() {
  const lunes = lunesDe(fecha);
  const domingo = sumarDias(lunes, 6);
  const formato = { day: "numeric", month: "long" };
  $("semana-titulo").textContent =
    `Semana del ${texto(lunes, formato)} al ${texto(domingo, formato)}`;
  const dias = Array.from({ length: 7 }, (_, i) => claveDe(sumarDias(lunes, i)));
  llenar($("semana-lista"),
    dias.flatMap(delDia).map(e => tarjeta(e, lineaFecha(e))),
    "No hay eventos esta semana.");
}

function pintarDia() {
  $("dia-titulo").textContent = mayuscula(
    texto(fecha, { weekday: "long", day: "numeric", month: "long", year: "numeric" }));
  llenar($("dia-lista"),
    delDia(claveDe(fecha)).map(e => tarjeta(e, hora(e))),
    "No hay eventos este día.");
}

function pintarAgenda() {
  const mes = claveDe(fecha).slice(0, 7);
  llenar($("view-agenda"),
    eventos.filter(e => claveDeInstante(new Date(e.fechaHora)).startsWith(mes))
      .map(e => tarjeta(e, lineaFecha(e))),
    "No hay eventos este mes.");
}

function pintarProximas() {
  const ahora = new Date();
  llenar($("proximas"),
    eventos.filter(e => !e.cancelado && new Date(e.fechaHora) >= ahora)
      .slice(0, 3)
      .map(e => tarjeta(e, lineaFecha(e))),
    "No hay próximos eventos.");
}

function pintar() {
  $("titulo-mes").textContent = mayuscula(texto(fecha, { month: "long", year: "numeric" }));
  pintarMes();
  pintarSemana();
  pintarDia();
  pintarAgenda();
  pintarProximas();
}

function mostrarVista(vista) {
  vistaActual = vista;
  for (const panel of paneles) {
    panel.classList.toggle("hidden", vista !== "todo" && panel.id !== `view-${vista}`);
  }

  for (const pestana of pestanas) {
    const elegida = pestana.dataset.vista === vista;
    pestana.setAttribute("aria-pressed", String(elegida));
    pestana.classList.toggle("bg-light-primary", elegida);
    pestana.classList.toggle("text-light-on-primary", elegida);
    pestana.classList.toggle("text-light-on-surface-variant", !elegida);
  }
}

// Las flechas avanzan lo que se está viendo: un día, una semana o un mes.
function mover(paso) {
  if (vistaActual === "diaria") {
    fecha = sumarDias(fecha, paso);
  } else if (vistaActual === "semanal") {
    fecha = sumarDias(fecha, paso * 7);
  } else {
    fecha = new Date(Date.UTC(fecha.getUTCFullYear(), fecha.getUTCMonth() + paso, 1));
  }
  pintar();
}

function avisar(mensaje) {
  $("aviso").textContent = mensaje;
  $("aviso").classList.toggle("hidden", !mensaje);
}

async function cargar() {
  avisar("Cargando eventos...");
  try {
    eventos = await solicitarApi("/api/eventos");
    avisar("");
    $("acceso").classList.add("hidden");
  } catch (error) {
    eventos = [];
    const sinSesion = error instanceof ErrorApi && error.status === 401;
    if (sinSesion) {
      await pedirSesion($("aviso"), $("acceso"));
      $("acceso").classList.toggle("hidden", $("acceso").hidden);
    } else {
      avisar(error.message);
    }
  }
  pintar();
}

for (const pestana of pestanas) {
  pestana.addEventListener("click", () => mostrarVista(pestana.dataset.vista));
}

$("btn-anterior").addEventListener("click", () => mover(-1));
$("btn-siguiente").addEventListener("click", () => mover(1));
$("btn-hoy").addEventListener("click", () => {
  fecha = hoy();
  pintar();
});

// Acceso de prueba: solo funciona con la aplicación en modo desarrollo.
$("acceso").addEventListener("submit", async envio => {
  envio.preventDefault();
  try {
    await iniciarSesionDesarrollo($("acceso-usuario").value);
    await cargar();
  } catch (error) {
    avisar(error.message);
  }
});

pintar();
await cargar();
