// Añadir un evento a un calendario externo: archivo .ics, Google y Outlook.

// El evento no guarda hora de fin: se supone una hora de duración.
const DURACION_MS = 60 * 60 * 1000;

function periodo(evento) {
  const inicio = new Date(evento.fechaHora);
  return { inicio, fin: new Date(inicio.getTime() + DURACION_MS) };
}

// 2026-12-15T15:30:00.000Z -> 20261215T153000Z
const compacta = fecha => fecha.toISOString().replace(/[-:]|\.\d{3}/g, "");

const escapar = texto => String(texto)
  .replace(/\\/g, "\\\\")
  .replace(/\r\n|\r|\n/g, "\\n")
  .replace(/[;,]/g, c => `\\${c}`);

// El formato .ics limita cada línea a 75 bytes; las siguientes empiezan con un espacio.
function plegar(linea) {
  const codificador = new TextEncoder();
  let salida = "";
  let usados = 0;
  for (const letra of linea) {
    const bytes = codificador.encode(letra).length;
    if (usados + bytes > 75) {
      salida += "\r\n ";
      usados = 1;
    }
    salida += letra;
    usados += bytes;
  }
  return salida;
}

export function crearIcs(evento) {
  const { inicio, fin } = periodo(evento);
  const lineas = [
    "BEGIN:VCALENDAR",
    "VERSION:2.0",
    "PRODID:-//TajaCar//Eventos//ES",
    "BEGIN:VEVENT",
    `UID:evento-${Number(evento.id)}@tajacar`,
    `DTSTAMP:${compacta(new Date())}`,
    `DTSTART:${compacta(inicio)}`,
    `DTEND:${compacta(fin)}`,
    `SUMMARY:${escapar(evento.nombre)}`,
    `LOCATION:${escapar(evento.direccion)}`
  ];
  if (evento.web) lineas.push(`DESCRIPTION:${escapar(evento.web)}`);
  lineas.push("END:VEVENT", "END:VCALENDAR");
  return `${lineas.map(plegar).join("\r\n")}\r\n`;
}

export function enlaceGoogle(evento) {
  const { inicio, fin } = periodo(evento);
  const datos = new URLSearchParams({
    action: "TEMPLATE",
    text: evento.nombre,
    dates: `${compacta(inicio)}/${compacta(fin)}`,
    location: evento.direccion,
    details: evento.web ?? ""
  });
  return `https://calendar.google.com/calendar/render?${datos}`;
}

export function enlaceOutlook(evento) {
  const { inicio, fin } = periodo(evento);
  const datos = new URLSearchParams({
    path: "/calendar/action/compose",
    rru: "addevent",
    subject: evento.nombre,
    startdt: inicio.toISOString(),
    enddt: fin.toISOString(),
    location: evento.direccion,
    body: evento.web ?? ""
  });
  // Outlook no interpreta "+" como espacio.
  return `https://outlook.live.com/calendar/0/deeplink/compose?${datos.toString().replace(/\+/g, "%20")}`;
}
