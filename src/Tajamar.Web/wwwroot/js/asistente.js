// TajaBot: envía la pregunta y la conversación se pinta como un chat (siempre como texto).
import { peticion } from "./sesion.js";

const formulario = document.getElementById("asistente");
const pregunta = document.getElementById("asistente-pregunta");
const mensajes = document.getElementById("asistente-mensajes");
const botones = document.querySelectorAll(".tajabot-sugerencias button, #asistente-enviar");
const sugerencias = document.querySelectorAll(".tajabot-sugerencias button");
const ESPERA_MAXIMA_MS = 30000;
let ocupado = false;
let borradores = 0;
const panel = document.getElementById("tajabot-panel");
const abrir = document.getElementById("tajabot-abrir");

function mostrar(abierto) {
  panel.hidden = !abierto;
  abrir.hidden = abierto;
  abrir.setAttribute("aria-expanded", String(abierto));
  (abierto ? pregunta : abrir).focus();
}

abrir.addEventListener("click", () => mostrar(true));
document.getElementById("tajabot-minimizar").addEventListener("click", () => mostrar(false));
panel.addEventListener("keydown", tecla => {
  if (tecla.key === "Escape") mostrar(false);
});

function burbuja(texto, quien) {
  const elemento = document.createElement("p");
  elemento.className = `tajabot-burbuja tajabot-${quien}`;
  elemento.textContent = texto;
  mensajes.append(elemento);
  mensajes.scrollTop = mensajes.scrollHeight;
  return elemento;
}

// Fecha y hora de Madrid a ISO con su desfase, igual que el formulario de eventos.
function aIsoMadrid(fecha, hora) {
  const desfase = instante => {
    const partes = Object.fromEntries(new Intl.DateTimeFormat("en-CA", {
      timeZone: "Europe/Madrid", hourCycle: "h23", year: "numeric", month: "2-digit", day: "2-digit",
      hour: "2-digit", minute: "2-digit", second: "2-digit"
    }).formatToParts(new Date(instante)).map(parte => [parte.type, parte.value]));
    return Date.UTC(+partes.year, +partes.month - 1, +partes.day, +partes.hour, +partes.minute, +partes.second) - instante;
  };
  const comoUtc = Date.parse(`${fecha}T${hora}:00Z`);
  const minutos = desfase(comoUtc - desfase(comoUtc)) / 60000;
  const dos = n => String(Math.floor(Math.abs(n))).padStart(2, "0");
  return `${fecha}T${hora}:00${minutos < 0 ? "-" : "+"}${dos(minutos / 60)}:${dos(minutos % 60)}`;
}

function crear(etiqueta, atributos = {}, texto = "") {
  const elemento = document.createElement(etiqueta);
  Object.entries(atributos).forEach(([clave, valor]) => elemento.setAttribute(clave, valor));
  elemento.textContent = texto;
  return elemento;
}

// Borrador de evento que propone TajaBot: se revisa y se publica aquí, con la sesión de la persona.
// Hasta pulsar "Publicar evento" no se guarda nada.
function tarjetaBorrador(borrador) {
  const numero = ++borradores;
  const tarjeta = crear("form", { class: "tajabot-borrador", "aria-labelledby": `borrador-${numero}-titulo` });
  const titulo = crear("h3", { id: `borrador-${numero}-titulo`, tabindex: "-1" }, "Borrador de evento");
  const ayuda = crear("p", {}, "Revisa los datos. No se publica hasta que pulses «Publicar evento».");

  const entradas = {};
  const campos = [
    ["nombre", "Nombre", "text", borrador.nombre, { maxlength: "200" }],
    ["direccion", "Dirección", "text", borrador.direccion, { maxlength: "300" }],
    ["fecha", "Fecha", "date", borrador.fecha, {}],
    ["hora", "Hora (Madrid)", "time", borrador.hora, {}],
    ["web", "Web (http o https)", "url", borrador.web, { maxlength: "500", inputmode: "url" }]
  ];
  tarjeta.append(titulo, ayuda);
  for (const [clave, etiqueta, tipo, valor, extra] of campos) {
    const id = `borrador-${numero}-${clave}`;
    const entrada = crear("input", { id, type: tipo, required: "", autocomplete: "off", ...extra });
    entrada.value = valor;
    entradas[clave] = entrada;
    tarjeta.append(crear("label", { for: id }, etiqueta), entrada);
  }

  const error = crear("p", { class: "tajabot-borrador-error", role: "alert" });
  const estado = crear("p", { class: "tajabot-borrador-estado", role: "status" });
  const publicar = crear("button", { type: "submit", class: "tajabot-borrador-publicar" }, "Publicar evento");
  const descartar = crear("button", { type: "button", class: "tajabot-borrador-descartar" }, "Descartar");
  const acciones = crear("div", { class: "tajabot-borrador-acciones" });
  acciones.append(publicar, descartar);
  tarjeta.append(error, estado, acciones);

  descartar.addEventListener("click", () => {
    tarjeta.remove();
    burbuja("Borrador descartado. No se ha publicado nada.", "bot");
    pregunta.focus();
  });

  tarjeta.addEventListener("submit", async envio => {
    envio.preventDefault();
    publicar.disabled = true;
    descartar.disabled = true;
    tarjeta.setAttribute("aria-busy", "true");
    error.textContent = "";
    estado.textContent = "Publicando…";
    try {
      const guardado = await peticion("/api/eventos", {
        method: "POST",
        body: {
          nombre: entradas.nombre.value.trim(),
          direccion: entradas.direccion.value.trim(),
          fechaHora: aIsoMadrid(entradas.fecha.value, entradas.hora.value),
          web: entradas.web.value.trim(),
          esHackaton: false,
          latitud: null,
          longitud: null
        }
      });
      const final = crear("h3", { tabindex: "-1" }, "Evento publicado");
      const enlace = crear("a", { href: `/evento.html?id=${encodeURIComponent(guardado.evento.id)}` },
        `Ver el evento «${guardado.evento.nombre}»`);
      tarjeta.replaceChildren(final, enlace);
      if (guardado.posibleDuplicado) {
        tarjeta.append(crear("p", {}, "Ya había un evento con la misma web ese día. Comprueba que no esté repetido."));
      }
      tarjeta.removeAttribute("aria-busy");
      final.focus();
    } catch (fallo) {
      tarjeta.removeAttribute("aria-busy");
      estado.textContent = "";
      error.textContent = fallo.message;
      publicar.disabled = false;
      descartar.disabled = false;
      publicar.focus();
    }
  });

  mensajes.append(tarjeta);
  mensajes.scrollTop = mensajes.scrollHeight;
  titulo.focus();
}

async function preguntar(texto) {
  if (ocupado || !texto) return;

  ocupado = true;
  botones.forEach(boton => { boton.disabled = true; });
  // Los ejemplos solo hacen falta al empezar; así queda más sitio para la conversación.
  document.querySelector(".tajabot-sugerencias").hidden = true;
  burbuja(texto, "usuario");
  const respuesta = burbuja("TajaBot está escribiendo…", "bot");
  pregunta.value = "";

  // Botón para dejar de esperar y límite de 30 s: la aplicación sigue funcionando sin el bot.
  const cancelar = document.createElement("button");
  cancelar.type = "button";
  cancelar.className = "tajabot-cancelar";
  cancelar.textContent = "Cancelar pregunta";
  mensajes.append(cancelar);
  mensajes.scrollTop = mensajes.scrollHeight;
  let terminarEspera;
  const espera = new Promise(resolver => { terminarEspera = resolver; });
  cancelar.addEventListener("click", () => terminarEspera("cancelada"));
  const limite = setTimeout(() => terminarEspera("tiempo"), ESPERA_MAXIMA_MS);

  try {
    const resultado = await Promise.race([
      peticion("/api/asistente", { method: "POST", body: { texto } }).then(datos => ({ datos }), error => ({ error })),
      espera.then(motivo => ({ motivo }))
    ]);
    if (resultado.motivo) {
      respuesta.classList.add("tajabot-error");
      respuesta.textContent = resultado.motivo === "cancelada"
        ? "He cancelado la pregunta. Puedes seguir usando la aplicación sin el bot."
        : "TajaBot está tardando demasiado. Puedes seguir usando la aplicación sin el bot e intentarlo más tarde.";
    } else if (resultado.error) {
      respuesta.classList.add("tajabot-error");
      respuesta.textContent = resultado.error.message;
    } else {
      const datos = resultado.datos;
      respuesta.textContent = datos.respuesta;
      if (datos.datosOcultados) {
        burbuja("Antes de enviar tu mensaje he ocultado datos personales (correo, teléfono, documento o IBAN).", "nota-aviso");
      }
      if (datos.borrador) {
        tarjetaBorrador(datos.borrador);
      }
    }
  } finally {
    clearTimeout(limite);
    const teniaFoco = document.activeElement === cancelar;
    cancelar.remove();
    if (teniaFoco) pregunta.focus();
    ocupado = false;
    botones.forEach(boton => { boton.disabled = false; });
    mensajes.scrollTop = mensajes.scrollHeight;
  }
}

formulario.addEventListener("submit", envio => {
  envio.preventDefault();
  preguntar(pregunta.value.trim());
});

sugerencias.forEach(boton => boton.addEventListener("click", () => preguntar(boton.textContent)));
