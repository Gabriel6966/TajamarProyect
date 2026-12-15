// Muestra los enlaces marcados con data-solo-admin solo si la persona que ha entrado es administradora.
// Sin sesión, en el modo piloto o ante cualquier error, quedan ocultos.
const enlaces = document.querySelectorAll("[data-solo-admin]");

try {
  const respuesta = await fetch("/api/acceso/rol", { cache: "no-store", headers: { Accept: "application/json" } });
  if (respuesta.ok && (await respuesta.json()).esAdministrador === true) {
    enlaces.forEach(enlace => { enlace.hidden = false; });
  }
} catch {
  // Sin respuesta, el enlace sigue oculto.
}
