// Leaflet, OpenStreetMap, filtros, publicación, solicitud y paradas para trayectos.html.
import {
  aceptarParada,
  buscarTrayectos,
  cancelarTrayecto,
  consultarAvisosCierres,
  consultarTrayecto,
  consentirBloqueosEnTrayecto,
  crearSolicitud,
  obtenerSesion,
  proponerParada,
  publicarTrayecto,
  rechazarParada,
  registrarConversacionEnSesion,
  registrarSolicitudEnSesion,
  solicitarApi
} from "./api.js";
import "./sesion.js";
import {
  conectarHubReservas,
  crearElementoTexto,
  formatearFecha,
  mostrarAviso,
  textoAvisoCierre,
  vincularBarraSesion
} from "./ui.js";

const avisoGlobal = document.getElementById("aviso-global");
const estadoTiempoReal = document.getElementById("estado-tiempo-real");
const listaTrayectosEl = document.getElementById("lista-trayectos");
const detalleContenidoEl = document.getElementById("detalle-contenido");
const listaAvisosEl = document.getElementById("lista-avisos");
const modoClicSelect = document.getElementById("modo-clic-mapa");

let mapa = null;
let capaResultados = null;
let capaDetalle = null;
let marcadorParadaBorrador = null;
let trayectoSeleccionadoId = null;
let ultimaLista = [];
let conexionHub = null;
let sesionReal = null;
const eventos = new Map();
const selectEvento = document.getElementById("pub-evento");
const ayudaEvento = document.getElementById("pub-evento-ayuda");

function nombreEvento(eventoId) {
  return eventos.get(Number(eventoId))?.nombre ?? `evento #${eventoId}`;
}

// Eventos a los que todavía se puede ir en coche. Si se llega desde la ficha de uno, queda elegido.
async function cargarEventos() {
  let lista;
  try {
    lista = await solicitarApi("/api/eventos");
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
    return;
  }

  eventos.clear();
  selectEvento.length = 1;
  for (const evento of lista) {
    eventos.set(evento.id, evento);
    if (!evento.cancelado && !evento.finalizado) {
      selectEvento.add(new Option(`${evento.nombre} · ${formatearFecha(evento.fechaHora)}`, evento.id));
    }
  }

  const pedido = new URLSearchParams(location.search).get("eventoId");
  if (pedido && [...selectEvento.options].some(opcion => opcion.value === pedido)) {
    selectEvento.value = pedido;
    document.getElementById("filtro-evento-id").value = pedido;
    elegirEvento();
  }
}

// El punto del evento es el destino a la ida y el origen a la vuelta.
function elegirEvento() {
  const campos = ["pub-origen-lat", "pub-origen-lon", "pub-destino-lat", "pub-destino-lon"]
    .map(id => document.getElementById(id));
  campos.forEach(campo => { campo.value = campo.defaultValue; });
  ayudaEvento.textContent = "";

  const evento = eventos.get(Number(selectEvento.value));
  if (!evento) {
    inicializarFechaPorDefecto();
    // Sin evento, un extremo del trayecto es siempre Tajamar: no hace falta pedirlo.
    const vueltaSinEvento = document.getElementById("pub-sentido").value === "1";
    document.getElementById("pub-origen-zona").value = vueltaSinEvento ? "Tajamar" : "Centro";
    document.getElementById("pub-destino-zona").value = vueltaSinEvento ? "Centro" : "";
    zonasSucias.origen = false;
    zonasSucias.destino = false;
    if (vueltaSinEvento) {
      campos[0].value = campos[2].defaultValue;
      campos[1].value = campos[3].defaultValue;
      campos[2].value = campos[0].defaultValue;
      campos[3].value = campos[1].defaultValue;
    }
    mostrarCamposLugar(vueltaSinEvento ? "origen" : "destino");
    ayudaEvento.textContent = vueltaSinEvento ? "El origen es Tajamar." : "El destino es Tajamar.";
    return;
  }

  const vuelta = document.getElementById("pub-sentido").value === "1";
  // Se propone salir una hora antes del evento, o volver dos horas después de que empiece.
  ponerSalida(new Date(new Date(evento.fechaHora).getTime() + (vuelta ? 2 : -1) * 60 * 60 * 1000));
  const [latitud, longitud] = vuelta ? campos.slice(0, 2) : campos.slice(2);
  const punto = vuelta ? "origen" : "destino";
  latitud.value = evento.latitud ?? "";
  longitud.value = evento.longitud ?? "";
  modoClicSelect.value = punto;
  if (evento.latitud != null) {
    const zonaEvento = document.getElementById(`pub-${punto}-zona`);
    zonaEvento.value = (evento.direccion ?? "").slice(0, 120);
    zonasSucias[punto] = false;
  }
  mostrarCamposLugar(evento.latitud == null ? null : punto);
  ayudaEvento.textContent = evento.latitud == null
    ? `${evento.direccion}. Marca el ${punto} haciendo clic en el mapa.`
    : `${evento.direccion}. El ${punto} es la ubicación del evento.`;
}

// Oculta el lugar que ya está fijado (Tajamar o el evento) y deja solo el que hay que escribir.
function mostrarCamposLugar(fijo) {
  for (const punto of ["origen", "destino"]) {
    document.getElementById(`grupo-${punto}-zona`).style.display = punto === fijo ? "none" : "";
  }
}

selectEvento.addEventListener("change", elegirEvento);
document.getElementById("pub-sentido").addEventListener("change", elegirEvento);

// La cuenta de Tajamar (cookie) tiene prioridad sobre el usuario de prueba.
function sesionActual() {
  return sesionReal ?? obtenerSesion();
}

function ponerSalida(fecha) {
  const local = new Date(fecha.getTime() - fecha.getTimezoneOffset() * 60000);
  document.getElementById("pub-salida").value = local.toISOString().slice(0, 16);
}

function inicializarFechaPorDefecto() {
  const manana = new Date(Date.now() + 24 * 60 * 60 * 1000);
  manana.setMinutes(0, 0, 0);
  ponerSalida(manana);
}

function limpiarMarcadorParadaBorrador() {
  if (marcadorParadaBorrador && mapa) {
    mapa.removeLayer(marcadorParadaBorrador);
  }
  marcadorParadaBorrador = null;
}

function mostrarMarcadorParadaBorrador(lat, lon) {
  if (!mapa || typeof window.L === "undefined") {
    return;
  }

  limpiarMarcadorParadaBorrador();
  marcadorParadaBorrador = window.L.circleMarker([lat, lon], {
    radius: 8,
    color: "#8a4b00",
    fillColor: "#f59e0b",
    fillOpacity: 0.9
  })
    .bindTooltip("Parada seleccionada")
    .addTo(mapa);
}

function inicializarMapa() {
  if (typeof window.L === "undefined") {
    const contenedor = document.getElementById("mapa");
    contenedor.textContent = "No se pudo cargar Leaflet. Comprueba tu conexión para ver el mapa.";
    return;
  }

  mapa = window.L.map("mapa").setView([40.4168, -3.7038], 11);
  window.L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
    maxZoom: 19,
    attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
  }).addTo(mapa);

  capaResultados = window.L.layerGroup().addTo(mapa);
  capaDetalle = window.L.layerGroup().addTo(mapa);

  mapa.on("click", evento => {
    const lat = evento.latlng.lat.toFixed(6);
    const lon = evento.latlng.lng.toFixed(6);
    const modo = modoClicSelect.value;

    if (modo === "origen") {
      document.getElementById("pub-origen-lat").value = lat;
      document.getElementById("pub-origen-lon").value = lon;
      mostrarAviso(avisoGlobal, "info", "Origen seleccionado en el mapa.");
      void rellenarZonaDesdeMapa("origen", lat, lon);
    } else if (modo === "destino") {
      document.getElementById("pub-destino-lat").value = lat;
      document.getElementById("pub-destino-lon").value = lon;
      mostrarAviso(avisoGlobal, "info", "Destino seleccionado en el mapa.");
      void rellenarZonaDesdeMapa("destino", lat, lon);
    } else if (modo === "parada") {
      const latInput = document.getElementById("parada-lat");
      const lonInput = document.getElementById("parada-lon");
      if (latInput && lonInput) {
        latInput.value = lat;
        lonInput.value = lon;
        mostrarMarcadorParadaBorrador(Number(lat), Number(lon));
        mostrarAviso(avisoGlobal, "info", `Parada seleccionada en mapa (${lat}, ${lon}).`);
      } else {
        mostrarAviso(avisoGlobal, "info", "Abre un trayecto en el que hayas solicitado plaza para marcar una parada.");
      }
    }
  });
}

function dibujarResultadosEnMapa(trayectos) {
  if (!mapa || !capaResultados) {
    return;
  }

  capaResultados.clearLayers();
  for (const trayecto of trayectos) {
    if (trayecto.origenLatitud != null && trayecto.origenLongitud != null) {
      const marcador = window.L.circleMarker(
        [trayecto.origenLatitud, trayecto.origenLongitud],
        { radius: 8, color: "#314b78", fillColor: "#527c58", fillOpacity: 0.85 }
      );
      marcador.bindTooltip(
        `${trayecto.origenZona ?? "Zona aproximada"} · ${trayecto.plazasLibres} plazas`
      );
      marcador.on("click", () => cargarDetalleTrayecto(trayecto.id));
      marcador.addTo(capaResultados);
    }
  }
}

function dibujarDetalleEnMapa(detalle) {
  if (!mapa || !capaDetalle) {
    return;
  }

  capaDetalle.clearLayers();
  const puntos = [];

  if (detalle.origenLatitud != null && detalle.origenLongitud != null) {
    const pOrigen = [detalle.origenLatitud, detalle.origenLongitud];
    puntos.push(pOrigen);
    window.L.marker(pOrigen).bindTooltip(`Origen aproximado: ${detalle.origenZona ?? "Madrid"}`).addTo(capaDetalle);
  }

  if (detalle.destinoLatitud != null && detalle.destinoLongitud != null) {
    const pDestino = [detalle.destinoLatitud, detalle.destinoLongitud];
    puntos.push(pDestino);
    window.L.marker(pDestino).bindTooltip("Destino aproximado").addTo(capaDetalle);
  }

  if (detalle.rutaGeoJson) {
    try {
      const geo = JSON.parse(detalle.rutaGeoJson);
      window.L.geoJSON(geo, {
        style: { color: "#314b78", weight: 4, opacity: 0.85 }
      }).addTo(capaDetalle);
    } catch {
      // Ignora geometrías no válidas sin romper la vista.
    }
  }

  if (Array.isArray(detalle.paradas)) {
    for (const parada of detalle.paradas) {
      const p = [parada.latitud, parada.longitud];
      puntos.push(p);
      window.L.circleMarker(p, {
        radius: 7,
        color: parada.estado === "Aceptada" ? "#184429" : "#4651c5",
        fillColor: parada.estado === "Aceptada" ? "#527c58" : "#a9ceae",
        fillOpacity: 0.9
      })
        .bindTooltip(`Parada (${parada.estado}): ${parada.zonaAproximada}`)
        .addTo(capaDetalle);
    }
  }

  if (puntos.length > 0) {
    mapa.fitBounds(window.L.latLngBounds(puntos), { padding: [30, 30], maxZoom: 13 });
  }
}

function renderizarListaTrayectos(trayectos) {
  ultimaLista = trayectos;
  listaTrayectosEl.replaceChildren();

  if (!sesionActual()) {
    listaTrayectosEl.appendChild(
      crearElementoTexto("li", "Inicia sesión arriba para buscar trayectos disponibles.", "texto-suave")
    );
    dibujarResultadosEnMapa([]);
    return;
  }

  if (trayectos.length === 0) {
    listaTrayectosEl.appendChild(
      crearElementoTexto("li", "No hay trayectos publicados que cumplan los filtros.", "texto-suave")
    );
    dibujarResultadosEnMapa([]);
    return;
  }

  for (const trayecto of trayectos) {
    const li = document.createElement("li");
    li.className =
      trayecto.id === trayectoSeleccionadoId ? "item-lista seleccionado" : "item-lista";

    const titulo = crearElementoTexto(
      "strong",
      `Trayecto #${trayecto.id} · ${trayecto.origenZona ?? "Sin zona"} (${trayecto.sentido})` +
        (trayecto.eventoId ? ` · ${nombreEvento(trayecto.eventoId)}` : "")
    );
    const meta = crearElementoTexto(
      "p",
      `Salida: ${formatearFecha(trayecto.salida)} · Plazas libres: ${trayecto.plazasLibres} · ` +
        `Paradas: ${trayecto.admiteParadas ? "Sí" : "No"}` +
        (trayecto.duracionEstimadaMinutos != null
          ? ` · Duración aprox.: ${trayecto.duracionEstimadaMinutos} min`
          : ""),
      "texto-suave"
    );

    const acciones = document.createElement("div");
    acciones.className = "acciones";
    acciones.style.marginTop = ".5rem";

    const btnVer = crearElementoTexto("button", "Ver detalle y mapa", "boton");
    btnVer.type = "button";
    btnVer.addEventListener("click", () => cargarDetalleTrayecto(trayecto.id));
    acciones.appendChild(btnVer);

    li.append(titulo, meta, acciones);
    listaTrayectosEl.appendChild(li);
  }

  dibujarResultadosEnMapa(trayectos);
}

function renderizarDetalleTrayecto(detalle) {
  limpiarMarcadorParadaBorrador();
  detalleContenidoEl.replaceChildren();

  if (!detalle) {
    detalleContenidoEl.appendChild(
      crearElementoTexto(
        "p",
        "Selecciona un trayecto de la lista o introduce su ID para consultar ruta, paradas y solicitar plaza.",
        "texto-suave"
      )
    );
    return;
  }

  const sesion = sesionActual();
  const esConductor = sesion ? detalle.conductorId === sesion.usuarioId : false;
  const miSolicitud = detalle.miSolicitud ?? null;

  const cabecera = crearElementoTexto(
    "h3",
    `Trayecto #${detalle.id} · ${detalle.origenZona ?? "Madrid"} (${detalle.sentido})` +
      (detalle.eventoId ? ` · ${nombreEvento(detalle.eventoId)}` : "")
  );
  cabecera.style.margin = "0";

  const bloqueoEvento = Boolean(detalle.eventoCancelado);
  const estadoTexto = detalle.cancelado
    ? "Cancelado por el conductor"
    : bloqueoEvento
      ? "Evento cancelado"
      : detalle.plazasLibres <= 0
        ? "Completo"
        : "Publicado";
  const resumen = crearElementoTexto(
    "p",
    `Estado: ${estadoTexto} · Salida: ${formatearFecha(detalle.salida)} · ` +
      `Plazas libres: ${detalle.plazasLibres} · Paradas: ${detalle.admiteParadas ? "Admite" : "No admite"}` +
      (detalle.duracionEstimadaMinutos != null
        ? ` · Duración aprox.: ${detalle.duracionEstimadaMinutos} min`
        : ""),
    "texto-suave"
  );

  const coords = crearElementoTexto(
    "p",
    `Origen aprox.: (${detalle.origenLatitud ?? "-"}, ${detalle.origenLongitud ?? "-"}) · ` +
      `Destino aprox.: (${detalle.destinoLatitud ?? "-"}, ${detalle.destinoLongitud ?? "-"})`,
    "texto-suave"
  );

  const acciones = document.createElement("div");
  acciones.className = "acciones";

  const avisoBloqueos = detalle.avisoBloqueos;
  const avisoViaje = avisoBloqueos?.cantidad > 0 ? document.createElement("div") : null;
  let aceptarAviso = null;
  if (avisoViaje) {
    avisoViaje.className = "aviso aviso-info pila";
    const cantidad = avisoBloqueos.cantidad;
    const aviso = crearElementoTexto("p", cantidad === 1
      ? "Hay una persona vinculada a este trayecto a la que has bloqueado."
      : `Hay ${cantidad} personas vinculadas a este trayecto a las que has bloqueado.`, "texto-suave");
    aviso.id = "aviso-bloqueos-trayecto";
    const etiqueta = document.createElement("label");
    aceptarAviso = document.createElement("input");
    aceptarAviso.type = "checkbox";
    aceptarAviso.setAttribute("aria-describedby", aviso.id);
    etiqueta.append(aceptarAviso, " Acepto compartir este trayecto");
    avisoViaje.append(aviso, etiqueta);
  }

  if (avisoViaje && avisoBloqueos.confirmarEnDetalle) {
    const btnConsentir = crearElementoTexto("button", "Confirmar consentimiento", "boton");
    btnConsentir.type = "button";
    btnConsentir.disabled = true;
    aceptarAviso.addEventListener("change", () => { btnConsentir.disabled = !aceptarAviso.checked; });
    btnConsentir.addEventListener("click", async () => {
      if (!aceptarAviso.checked) return;
      btnConsentir.disabled = true;
      try {
        await consentirBloqueosEnTrayecto(detalle.id, avisoBloqueos.aviso);
        await cargarDetalleTrayecto(detalle.id);
        mostrarAviso(avisoGlobal, "ok", "Has consentido compartir este trayecto.");
      } catch (error) {
        if (error.status === 409) await cargarDetalleTrayecto(detalle.id);
        mostrarAviso(avisoGlobal, "error", error.message);
      } finally {
        btnConsentir.disabled = !aceptarAviso.checked;
      }
    });
    avisoViaje.appendChild(btnConsentir);
  }

  if (!esConductor && !detalle.cancelado && miSolicitud) {
    acciones.appendChild(
      crearElementoTexto("span", `Tu solicitud está ${miSolicitud.estado}.`, "insignia")
    );
  } else if (!esConductor && !detalle.cancelado && !bloqueoEvento && !avisoBloqueos?.confirmarEnDetalle) {
    const btnSolicitar = crearElementoTexto("button", "Solicitar plaza", "boton boton-verde");
    btnSolicitar.type = "button";
    btnSolicitar.disabled = Boolean(aceptarAviso);
    aceptarAviso?.addEventListener("change", () => { btnSolicitar.disabled = !aceptarAviso.checked; });
    btnSolicitar.addEventListener("click", async () => {
      if (aceptarAviso && !aceptarAviso.checked) return;
      btnSolicitar.disabled = true;
      try {
        const res = await crearSolicitud(detalle.id, avisoBloqueos?.aviso);
        registrarSolicitudEnSesion({
          trayectoId: detalle.id,
          solicitudId: res.solicitudId,
          conversacionId: res.conversacionId,
          estado: res.estado
        });
        mostrarAviso(
          avisoGlobal,
          "ok",
          `Solicitud #${res.solicitudId} creada (${res.estado}). Se abrió el chat privado #${res.conversacionId}.`
        );
        await cargarDetalleTrayecto(detalle.id);
      } catch (error) {
        if (error.status === 409 && aceptarAviso) await cargarDetalleTrayecto(detalle.id);
        mostrarAviso(avisoGlobal, "error", error.message);
      } finally {
        btnSolicitar.disabled = Boolean(aceptarAviso && !aceptarAviso.checked);
      }
    });
    acciones.appendChild(btnSolicitar);
  }

  if (esConductor && !detalle.cancelado) {
    const btnCancelar = crearElementoTexto("button", "Cancelar trayecto", "boton boton-peligro");
    btnCancelar.type = "button";
    btnCancelar.addEventListener("click", async () => {
      try {
        const res = await cancelarTrayecto(detalle.id);
        mostrarAviso(
          avisoGlobal,
          "ok",
          `Trayecto #${res.trayectoId} cancelado. Solicitudes afectadas: ${res.solicitudesCerradas}.`
        );
        await Promise.all([cargarTrayectos(), cargarDetalleTrayecto(detalle.id), cargarAvisos()]);
      } catch (error) {
        mostrarAviso(avisoGlobal, "error", error.message);
      }
    });
    acciones.appendChild(btnCancelar);
  }

  if (detalle.grupoId) {
    registrarConversacionEnSesion({
      conversacionId: detalle.grupoId,
      etiqueta: `Chat grupal · Trayecto #${detalle.id}${detalle.origenZona ? ` (${detalle.origenZona})` : ""}`,
      trayectoId: detalle.id,
      solicitudId: null
    });
    const enlaceGrupo = crearElementoTexto("a", `Abrir chat de grupo (#${detalle.grupoId})`, "boton");
    enlaceGrupo.href = `/chat.html?conversacionId=${detalle.grupoId}&trayectoId=${detalle.id}`;
    acciones.appendChild(enlaceGrupo);
  }

  const enlaceChat = crearElementoTexto("a", "Ir a Chat y solicitudes", "boton boton-secundario");
  enlaceChat.href = `/chat.html?trayectoId=${detalle.id}`;
  acciones.appendChild(enlaceChat);

  detalleContenidoEl.append(cabecera, resumen, coords);
  if (bloqueoEvento && !detalle.cancelado) {
    detalleContenidoEl.appendChild(crearElementoTexto(
      "p",
      esConductor
        ? "El evento vinculado ha sido cancelado. Se conservan las reservas y el historial sin admitir plazas ni paradas nuevas; puedes cancelar el trayecto si ya no lo realizas."
        : "El evento vinculado ha sido cancelado. Se conservan las reservas y el historial sin admitir nuevas plazas hasta que el conductor decida.",
      "aviso aviso-info"
    ));
  }
  if (avisoViaje) detalleContenidoEl.appendChild(avisoViaje);
  detalleContenidoEl.appendChild(acciones);

  // Paradas registradas visibles según permiso del usuario.
  const tituloParadas = crearElementoTexto("h4", "Paradas del trayecto");
  tituloParadas.style.margin = ".5rem 0 0 0";
  detalleContenidoEl.appendChild(tituloParadas);

  const listaParadas = document.createElement("ul");
  listaParadas.className = "lista-items";
  if (!Array.isArray(detalle.paradas) || detalle.paradas.length === 0) {
    listaParadas.appendChild(
      crearElementoTexto("li", "No hay paradas visibles en este trayecto.", "texto-suave")
    );
  } else {
    for (const parada of detalle.paradas) {
      const item = document.createElement("li");
      item.className = "item-lista";
      item.appendChild(
        crearElementoTexto(
          "strong",
          `Parada #${parada.id} · ${parada.zonaAproximada} (${parada.estado})`
        )
      );
      item.appendChild(
        crearElementoTexto(
          "p",
          `Solicitud #${parada.solicitudId} · (${parada.latitud}, ${parada.longitud})` +
            (parada.orden != null ? ` · Orden ${parada.orden}` : ""),
          "texto-suave"
        )
      );

      if (esConductor && parada.estado === "Propuesta" && !detalle.cancelado) {
        const contBotones = document.createElement("div");
        contBotones.className = "acciones";
        contBotones.style.marginTop = ".5rem";

        if (!bloqueoEvento) {
          const btnAceptar = crearElementoTexto("button", "Aceptar parada", "boton boton-verde");
          btnAceptar.type = "button";
          btnAceptar.addEventListener("click", async () => {
            try {
              const res = await aceptarParada(detalle.id, parada.id);
              mostrarAviso(
                avisoGlobal,
                "ok",
                `Parada #${res.id} aceptada (${res.estadoRuta}).`
              );
              await cargarDetalleTrayecto(detalle.id);
            } catch (error) {
              mostrarAviso(avisoGlobal, "error", error.message);
            }
          });
          contBotones.appendChild(btnAceptar);
        }

        const btnRechazar = crearElementoTexto("button", "Rechazar parada", "boton boton-peligro");
        btnRechazar.type = "button";
        btnRechazar.addEventListener("click", async () => {
          try {
            const res = await rechazarParada(detalle.id, parada.id);
            mostrarAviso(avisoGlobal, "info", `Parada #${res.id} rechazada.`);
            await cargarDetalleTrayecto(detalle.id);
          } catch (error) {
            mostrarAviso(avisoGlobal, "error", error.message);
          }
        });

        contBotones.append(btnRechazar);
        item.appendChild(contBotones);
      }

      listaParadas.appendChild(item);
    }
  }
  detalleContenidoEl.appendChild(listaParadas);

  if (!esConductor && detalle.admiteParadas && !detalle.cancelado && !bloqueoEvento) {
    const tituloProp = crearElementoTexto("h4", "Proponer parada sobre tu solicitud");
    tituloProp.style.margin = ".5rem 0 0 0";
    detalleContenidoEl.appendChild(tituloProp);

    if (!miSolicitud) {
      detalleContenidoEl.appendChild(
        crearElementoTexto(
          "p",
          "Para proponer una parada en ruta, primero solicita una plaza en este trayecto.",
          "texto-suave"
        )
      );
    } else {
      modoClicSelect.value = "parada";

      const formParada = document.createElement("form");
      formParada.className = "pila";
      formParada.addEventListener("focusin", () => {
        modoClicSelect.value = "parada";
      });

      const fila = document.createElement("div");
      fila.className = "fila-campos";

      const gZona = document.createElement("div");
      gZona.className = "grupo-campo";
      const lZona = crearElementoTexto("label", "Zona aproximada *");
      lZona.htmlFor = "parada-zona";
      const iZona = document.createElement("input");
      iZona.id = "parada-zona";
      iZona.className = "campo";
      iZona.type = "text";
      iZona.maxLength = 120;
      iZona.required = true;
      iZona.placeholder = "Ej. Méndez Álvaro";
      gZona.append(lZona, iZona);

      const gLat = document.createElement("div");
      gLat.className = "grupo-campo";
      const lLat = crearElementoTexto("label", "Latitud *");
      lLat.htmlFor = "parada-lat";
      const iLat = document.createElement("input");
      iLat.id = "parada-lat";
      iLat.className = "campo";
      iLat.type = "number";
      iLat.step = "0.000001";
      iLat.value = "40.395500";
      iLat.required = true;
      gLat.append(lLat, iLat);

      const gLon = document.createElement("div");
      gLon.className = "grupo-campo";
      const lLon = crearElementoTexto("label", "Longitud *");
      lLon.htmlFor = "parada-lon";
      const iLon = document.createElement("input");
      iLon.id = "parada-lon";
      iLon.className = "campo";
      iLon.type = "number";
      iLon.step = "0.000001";
      iLon.value = "-3.677500";
      iLon.required = true;
      gLon.append(lLon, iLon);

      fila.append(gZona, gLat, gLon);

      const accionesParada = document.createElement("div");
      accionesParada.className = "acciones";

      const btnMarcarMapa = crearElementoTexto("button", "Elegir punto en el mapa", "boton boton-secundario");
      btnMarcarMapa.type = "button";
      btnMarcarMapa.addEventListener("click", () => {
        modoClicSelect.value = "parada";
        document.getElementById("mapa")?.scrollIntoView({ behavior: "smooth", block: "center" });
        mostrarAviso(avisoGlobal, "info", "Haz clic en el mapa para fijar las coordenadas de tu parada.");
      });

      const btnProponer = crearElementoTexto("button", "Proponer parada", "boton boton-verde");
      btnProponer.type = "submit";
      accionesParada.append(btnMarcarMapa, btnProponer);
      formParada.append(fila, accionesParada);

      formParada.addEventListener("submit", async evento => {
        evento.preventDefault();
        try {
          const res = await proponerParada(detalle.id, miSolicitud.id, {
            latitud: Number(iLat.value),
            longitud: Number(iLon.value),
            zonaAproximada: iZona.value
          });
          mostrarAviso(avisoGlobal, "ok", `Parada #${res.id} propuesta (${res.estado}).`);
          await cargarDetalleTrayecto(detalle.id);
        } catch (error) {
          mostrarAviso(avisoGlobal, "error", error.message);
        }
      });

      detalleContenidoEl.appendChild(formParada);
    }
  }

  dibujarDetalleEnMapa(detalle);
}

async function cargarTrayectos() {
  if (!sesionActual()) {
    renderizarListaTrayectos([]);
    return;
  }

  const filtros = {
    sentido: document.getElementById("filtro-sentido").value,
    fecha: document.getElementById("filtro-fecha").value,
    zona: document.getElementById("filtro-zona").value.trim(),
    eventoId: document.getElementById("filtro-evento-id").value,
    soloTajamar: document.getElementById("filtro-solo-tajamar").checked ? "true" : ""
  };

  if (document.getElementById("filtro-area-mapa").checked && mapa) {
    const limites = mapa.getBounds();
    filtros.minLat = limites.getSouth().toFixed(6);
    filtros.maxLat = limites.getNorth().toFixed(6);
    filtros.minLon = limites.getWest().toFixed(6);
    filtros.maxLon = limites.getEast().toFixed(6);
  }

  try {
    const trayectos = await buscarTrayectos(filtros);
    renderizarListaTrayectos(trayectos);
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

async function cargarDetalleTrayecto(trayectoId) {
  if (!sesionActual() || !trayectoId) {
    return;
  }

  trayectoSeleccionadoId = Number(trayectoId);
  renderizarListaTrayectos(ultimaLista);
  try {
    const detalle = await consultarTrayecto(trayectoSeleccionadoId);
    renderizarDetalleTrayecto(detalle);
  } catch (error) {
    renderizarDetalleTrayecto(null);
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

async function cargarAvisos() {
  listaAvisosEl.replaceChildren();
  if (!sesionActual()) {
    listaAvisosEl.appendChild(
      crearElementoTexto("li", "Conecta una sesión para consultar tus avisos.", "texto-suave")
    );
    return;
  }

  try {
    const avisos = await consultarAvisosCierres();
    if (!Array.isArray(avisos) || avisos.length === 0) {
      listaAvisosEl.appendChild(
        crearElementoTexto("li", "No tienes avisos de cierres o cancelaciones.", "texto-suave")
      );
      return;
    }

    for (const aviso of avisos) {
      const li = document.createElement("li");
      li.className = "item-lista";
      li.appendChild(
        crearElementoTexto(
          "strong",
          textoAvisoCierre(aviso)
        )
      );
      li.appendChild(
        crearElementoTexto("p", `Registrado: ${formatearFecha(aviso.creadoEn)}`, "texto-suave")
      );
      listaAvisosEl.appendChild(li);
    }
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
}

async function iniciarTiempoReal() {
  if (conexionHub) {
    try {
      await conexionHub.stop();
    } catch {
      // Sin efecto si ya estaba cerrada.
    }
    conexionHub = null;
  }

  conexionHub = await conectarHubReservas({
    usarCookie: Boolean(sesionReal),
    alCambiarEstado: texto => {
      estadoTiempoReal.textContent = texto;
    },
    alReconectar: async () => {
      await Promise.all([
        cargarTrayectos(),
        trayectoSeleccionadoId ? cargarDetalleTrayecto(trayectoSeleccionadoId) : Promise.resolve(),
        cargarAvisos()
      ]);
    },
    manejadores: {
      RutaActualizada: async evento => {
        mostrarAviso(
          avisoGlobal,
          "info",
          `Ruta actualizada en el trayecto #${evento.trayectoId} (${evento.estadoRuta}).`
        );
        await cargarTrayectos();
        if (trayectoSeleccionadoId === evento.trayectoId) {
          await cargarDetalleTrayecto(evento.trayectoId);
        }
      },
      TrayectoCancelado: async evento => {
        mostrarAviso(
          avisoGlobal,
          "info",
          `El conductor ha cancelado el trayecto #${evento.trayectoId}.`
        );
        await Promise.all([cargarTrayectos(), cargarAvisos()]);
        if (trayectoSeleccionadoId === evento.trayectoId) {
          await cargarDetalleTrayecto(evento.trayectoId);
        }
      },
      SolicitudAceptada: async evento => {
        mostrarAviso(
          avisoGlobal,
          "ok",
          `Tu solicitud #${evento.solicitudId} ha sido aceptada (grupo #${evento.grupoId}).`
        );
        if (trayectoSeleccionadoId === evento.trayectoId) {
          await cargarDetalleTrayecto(evento.trayectoId);
        }
      },
      SolicitudCerrada: async evento => {
        mostrarAviso(
          avisoGlobal,
          "info",
          `La solicitud #${evento.solicitudId} del trayecto #${evento.trayectoId} se ha cerrado.`
        );
        await cargarAvisos();
      }
    }
  });
}

document.getElementById("form-filtros").addEventListener("submit", async evento => {
  evento.preventDefault();
  mostrarAviso(avisoGlobal, "info", "");
  await cargarTrayectos();
});

document.getElementById("btn-limpiar-filtros").addEventListener("click", async () => {
  document.getElementById("form-filtros").reset();
  mostrarAviso(avisoGlobal, "info", "");
  await cargarTrayectos();
});

document.getElementById("form-abrir-trayecto").addEventListener("submit", async evento => {
  evento.preventDefault();
  const id = Number(document.getElementById("detalle-id-manual").value);
  if (id > 0) {
    await cargarDetalleTrayecto(id);
  }
});

// Las coordenadas son internas: la persona escribe un lugar y aquí se convierte en coordenadas.
const zonasSucias = { origen: false, destino: false };
const estadoGeo = document.getElementById("pub-geo-estado");
const VISTA_MADRID = "-4.6,41.2,-3.0,39.8";

for (const punto of ["origen", "destino"]) {
  const campoZona = document.getElementById(`pub-${punto}-zona`);
  campoZona.addEventListener("input", () => { zonasSucias[punto] = true; });
  campoZona.addEventListener("change", () => {
    void situarZona(punto).catch(error => mostrarAviso(avisoGlobal, "error", error.message));
  });
}

async function situarZona(punto) {
  const campoZona = document.getElementById(`pub-${punto}-zona`);
  const texto = campoZona.value.trim();
  if (!zonasSucias[punto] || texto === "") {
    return;
  }

  estadoGeo.textContent = `Buscando «${texto}»…`;
  const parametros = new URLSearchParams({
    format: "jsonv2",
    limit: "1",
    countrycodes: "es",
    viewbox: VISTA_MADRID,
    bounded: "1",
    "accept-language": "es",
    q: texto
  });
  let resultados;
  try {
    const respuesta = await fetch(`https://nominatim.openstreetmap.org/search?${parametros}`);
    if (!respuesta.ok) {
      throw new Error("falló");
    }
    resultados = await respuesta.json();
  } catch {
    estadoGeo.textContent = "";
    throw new Error("No se ha podido buscar el lugar ahora. Inténtalo de nuevo o haz clic en el mapa.");
  }

  if (!Array.isArray(resultados) || resultados.length === 0) {
    estadoGeo.textContent = "";
    throw new Error(`No encuentro «${texto}» en la Comunidad de Madrid. Prueba con otro nombre o haz clic en el mapa.`);
  }

  const lat = Number(resultados[0].lat).toFixed(6);
  const lon = Number(resultados[0].lon).toFixed(6);
  document.getElementById(`pub-${punto}-lat`).value = lat;
  document.getElementById(`pub-${punto}-lon`).value = lon;
  zonasSucias[punto] = false;
  estadoGeo.textContent = `${punto === "origen" ? "Origen" : "Destino"} situado en el mapa.`;
  mapa?.setView([Number(lat), Number(lon)], 13);
}

async function rellenarZonaDesdeMapa(punto, lat, lon) {
  const campoZona = document.getElementById(`pub-${punto}-zona`);
  zonasSucias[punto] = false;
  try {
    const parametros = new URLSearchParams({
      format: "jsonv2", zoom: "14", lat, lon, "accept-language": "es"
    });
    const respuesta = await fetch(`https://nominatim.openstreetmap.org/reverse?${parametros}`);
    const datos = respuesta.ok ? await respuesta.json() : null;
    const a = datos?.address ?? {};
    // Solo zona (barrio, distrito o municipio), nunca calle ni número.
    const zona = a.suburb ?? a.city_district ?? a.neighbourhood ?? a.village ?? a.town ?? a.city ?? "";
    if (zona) {
      campoZona.value = zona.slice(0, 120);
    }
  } catch {
    // Si no hay nombre, se mantiene lo escrito: las coordenadas ya están puestas.
  }
}

document.getElementById("form-publicar").addEventListener("submit", async evento => {
  evento.preventDefault();
  mostrarAviso(avisoGlobal, "info", "");
  const salidaBruta = document.getElementById("pub-salida").value;
  const salidaIso = salidaBruta ? new Date(salidaBruta).toISOString() : "";

  try {
    await situarZona("origen");
    await situarZona("destino");
    const creado = await publicarTrayecto({
      capacidad: Number(document.getElementById("pub-capacidad").value),
      salida: salidaIso,
      sentido: Number(document.getElementById("pub-sentido").value),
      eventoId: Number(selectEvento.value) || null,
      admiteParadas: document.getElementById("pub-admite-paradas").checked,
      origenZona: document.getElementById("pub-origen-zona").value,
      origenLatitud: Number(document.getElementById("pub-origen-lat").value),
      origenLongitud: Number(document.getElementById("pub-origen-lon").value),
      destinoLatitud: Number(document.getElementById("pub-destino-lat").value),
      destinoLongitud: Number(document.getElementById("pub-destino-lon").value)
    });

    mostrarAviso(
      avisoGlobal,
      "ok",
      `Trayecto #${creado.id} publicado (${creado.sentido}, ${creado.origenZona}).`
    );
    await Promise.all([cargarTrayectos(), cargarDetalleTrayecto(creado.id)]);
  } catch (error) {
    mostrarAviso(avisoGlobal, "error", error.message);
  }
});

for (const id of ["pub-origen-zona", "pub-origen-lat", "pub-origen-lon"]) {
  document.getElementById(id)?.addEventListener("focusin", () => {
    modoClicSelect.value = "origen";
  });
}

for (const id of ["pub-destino-zona"]) {
  document.getElementById(id)?.addEventListener("focusin", () => {
    modoClicSelect.value = "destino";
  });
}

document.getElementById("btn-refrescar-avisos").addEventListener("click", cargarAvisos);

inicializarFechaPorDefecto();
mostrarCamposLugar("destino");
inicializarMapa();

async function iniciarPagina() {
  let contexto;
  try {
    contexto = await solicitarApi("/api/conversaciones", { requiereAuth: false });
  } catch (error) {
    if (error.status === 401) {
      location.replace("/login.html");
      return;
    }
    mostrarAviso(avisoGlobal, "error", error.message);
    return;
  }

  if (contexto?.modo === "real") {
    sesionReal = { usuarioId: contexto.usuarioId };
    document.getElementById("form-sesion").classList.add("oculto");
    document.getElementById("btn-cerrar-sesion").classList.add("oculto");
    document.getElementById("estado-sesion").textContent = "Sesión iniciada";
  } else {
    vincularBarraSesion({
      formulario: document.getElementById("form-sesion"),
      inputUsuarioId: document.getElementById("sesion-usuario-id"),
      botonCerrar: document.getElementById("btn-cerrar-sesion"),
      estadoElemento: document.getElementById("estado-sesion"),
      avisoElemento: avisoGlobal,
      alCambiarSesion: async sesion => {
        trayectoSeleccionadoId = null;
        renderizarDetalleTrayecto(null);
        if (sesion) await cargarEventos();
        await Promise.all([cargarTrayectos(), cargarAvisos(), iniciarTiempoReal()]);
        if (!sesion && capaDetalle) {
          capaDetalle.clearLayers();
        }
      }
    });
  }

  if (sesionActual()) {
    // Primero los eventos, para poder mostrar su nombre y filtrar por el elegido.
    await cargarEventos();
    await Promise.all([cargarTrayectos(), cargarAvisos(), iniciarTiempoReal()]);
  } else {
    renderizarListaTrayectos([]);
  }
}

await iniciarPagina();
