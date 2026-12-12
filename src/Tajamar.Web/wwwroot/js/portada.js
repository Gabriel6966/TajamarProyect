// Portada: los próximos eventos.
import { ErrorApi, iniciarSesionDesarrollo, solicitarApi } from "./api.js";
import { pedirSesion } from "./sesion.js";

const ZONA = "Europe/Madrid";
const MAXIMO = 6;
const $ = id => document.getElementById(id);

const formatear = (instante, opciones) =>
  new Intl.DateTimeFormat("es-ES", { timeZone: ZONA, ...opciones }).format(instante);

function crear(etiqueta, clase, contenido) {
  const el = document.createElement(etiqueta);
  if (clase) el.className = clase;
  if (contenido !== undefined) el.textContent = contenido;
  return el;
}

function tarjeta(evento) {
  const fecha = new Date(evento.fechaHora);
  const a = crear("a", evento.esHackaton ? "ficha-evento ficha-hackaton" : "ficha-evento");
  a.href = `/evento.html?id=${Number(evento.id)}`;

  const cuerpo = crear("span", "ficha-cuerpo");
  cuerpo.append(
    crear("span", "font-headline text-headline-sm", evento.nombre),
    crear("span", "text-body-md",
      `${formatear(fecha, { weekday: "long", hour: "2-digit", minute: "2-digit" })} · ${evento.direccion}`),
    crear("span", "text-label-md text-light-on-surface-variant",
      evento.esHackaton ? "◆ Hackatón" : "Evento general")
  );
  a.append(crear("span", "ficha-pestana", formatear(fecha, { day: "numeric", month: "long" })), cuerpo);
  return a;
}

function avisar(mensaje) {
  $("aviso").textContent = mensaje;
  $("aviso").classList.toggle("hidden", !mensaje);
}

async function cargar() {
  avisar("Cargando eventos...");
  try {
    const desde = encodeURIComponent(new Date().toISOString());
    const eventos = await solicitarApi(`/api/eventos?desde=${desde}`);
    const proximos = eventos.filter(e => !e.cancelado).slice(0, MAXIMO);
    avisar("");
    $("acceso").classList.add("hidden");
    $("proximos").replaceChildren(...(proximos.length
      ? proximos.map(tarjeta)
      : [crear("p", "text-body-md text-light-on-surface-variant", "No hay próximos eventos.")]));
  } catch (error) {
    $("proximos").replaceChildren();
    if (error instanceof ErrorApi && error.status === 401) {
      await pedirSesion($("aviso"), $("acceso"));
      $("acceso").classList.toggle("hidden", $("acceso").hidden);
    } else {
      avisar(error.message);
    }
  }
}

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

await cargar();
