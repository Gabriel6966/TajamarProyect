// Vistas mes, semana, día y agenda.

const pestanas = document.querySelectorAll(".cal-tab");
const paneles = document.querySelectorAll(".cal-panel");
const activa = ["bg-light-primary", "text-light-on-primary"];
const inactiva = ["text-light-on-surface-variant"];

function mostrarVista(vista) {
  for (const panel of paneles) {
    panel.classList.toggle("hidden", vista !== "todo" && panel.id !== `view-${vista}`);
  }

  for (const pestana of pestanas) {
    const elegida = pestana.dataset.vista === vista;
    pestana.setAttribute("aria-selected", String(elegida));
    for (const clase of activa) pestana.classList.toggle(clase, elegida);
    for (const clase of inactiva) pestana.classList.toggle(clase, !elegida);
  }
}

for (const pestana of pestanas) {
  pestana.addEventListener("click", () => mostrarVista(pestana.dataset.vista));
}
