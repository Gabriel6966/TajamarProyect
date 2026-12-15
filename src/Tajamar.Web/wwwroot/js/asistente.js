// TajaBot: envía la pregunta y la conversación se pinta como un chat (siempre como texto).
import { peticion } from "./sesion.js";

const formulario = document.getElementById("asistente");
const pregunta = document.getElementById("asistente-pregunta");
const mensajes = document.getElementById("asistente-mensajes");
const botones = document.querySelectorAll(".tajabot-sugerencias button, #asistente-enviar");
const sugerencias = document.querySelectorAll(".tajabot-sugerencias button");
let ocupado = false;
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

async function preguntar(texto) {
  if (ocupado || !texto) return;

  ocupado = true;
  botones.forEach(boton => { boton.disabled = true; });
  // Los ejemplos solo hacen falta al empezar; así queda más sitio para la conversación.
  document.querySelector(".tajabot-sugerencias").hidden = true;
  burbuja(texto, "usuario");
  const respuesta = burbuja("TajaBot está escribiendo…", "bot");
  pregunta.value = "";

  try {
    const datos = await peticion("/api/asistente", { method: "POST", body: { texto } });
    respuesta.textContent = datos.respuesta;
  } catch (error) {
    respuesta.classList.add("tajabot-error");
    respuesta.textContent = error.message;
  } finally {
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
