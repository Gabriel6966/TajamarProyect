// Conectar o desconectar los avisos por Telegram desde «Mi agenda».
import { peticion } from "./sesion.js";

const $ = id => document.getElementById(id);

export async function pintarTelegram() {
  const { disponible, conectado } = await peticion("/api/telegram");
  $("telegram").hidden = !disponible;
  $("telegram-estado").textContent = conectado
    ? "Conectado. Te avisaremos si un evento al que vas cambia de hora o se cancela, y te lo recordaremos 24 horas antes."
    : "Si quieres, te avisamos también por Telegram.";
  $("telegram-conectar").hidden = conectado;
  $("telegram-quitar").hidden = !conectado;
  $("telegram-enlace").hidden = true;
}

const fallo = error => {
  $("telegram-estado").textContent = error.message;
};

$("telegram-conectar").addEventListener("click", async () => {
  try {
    const { enlace } = await peticion("/api/telegram/codigo", { method: "POST" });
    $("telegram-enlace").href = enlace;
    $("telegram-enlace").hidden = false;
    $("telegram-conectar").hidden = true;
    $("telegram-estado").textContent =
      "Pulsa «Abrir Telegram» y después «Iniciar». El enlace caduca en 10 minutos. Luego recarga esta página.";
  } catch (error) {
    fallo(error);
  }
});

$("telegram-quitar").addEventListener("click", async () => {
  try {
    await peticion("/api/telegram", { method: "DELETE" });
    await pintarTelegram();
  } catch (error) {
    fallo(error);
  }
});
