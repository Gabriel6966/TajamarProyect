# Especificación: Interfaz y flujos de la plataforma Tajamar

> Regida por: `../../.specify/memory/constitution.md`

**Rama de funcionalidad**: `feat/ui-stitch-plataforma`
**Fecha**: 2026-12-10
**Estado**: Borrador para revisión humana
**Entrada**: Integrar las 11 pantallas de Google Stitch y su comportamiento de backend. Revisar primero las especificaciones y tareas; no programar APIs nuevas antes de su aprobación.

## Alcance

- **Método de descubrimiento**: las 11 exportaciones de Stitch proporcionadas por el usuario, el producto descrito en `README.md` y los documentos existentes de `specs/001` a `specs/005`.
- **Elementos descubiertos**: 11 pantallas.
- **Elementos incluidos**: las 11 pantallas y sus recorridos. El comportamiento de reservas ya definido en `001` y `005` sigue gobernado por esas especificaciones.

| Pantalla Stitch | Página propuesta en la aplicación | Recorrido principal |
|---|---|---|
| 01. Inicio de sesión | `login.html` | Iniciar sesión y recibir un resultado claro |
| 02. Inicio / dashboard | `index.html` | Consultar la actividad próxima y navegar a las funciones |
| 03. Calendario | `calendario.html` | Consultar eventos por mes, semana, día o agenda |
| 04. Mi agenda | `agenda.html` | Consultar eventos, hackatones, equipos y trayectos propios |
| 05. Ficha y publicación de evento | `evento.html` | Consultar un evento, confirmar asistencia o publicarlo |
| 06. Hackatones | `hackaton.html` | Consultar hackatones y descubrir o gestionar equipos |
| 07. Búsqueda de coche compartido | `trayectos.html` | Buscar trayectos y ver los resultados en lista o mapa |
| 08. Publicar trayecto | `publicar-trayecto.html` | Publicar un trayecto de ida o vuelta |
| 09. Detalle del viaje y solicitudes | `detalle-trayecto.html` | Solicitar una plaza o decidir sobre una solicitud concreta |
| 10. Chat del viaje | `chat.html` | Leer y enviar mensajes en conversaciones autorizadas |
| 11. Administración y moderación | `admin.html` | Revisar denuncias y acceder a las acciones administrativas aprobadas |

## Escenarios de usuario y pruebas

### Historia 1 — Iniciar sesión y navegar por la plataforma (Prioridad: P1)

Un alumno o profesor activo inicia sesión y llega a un inicio con enlaces a las funciones de la plataforma. Puede recorrer las once pantallas sin depender de roles simulados en el navegador.

**Motivo de prioridad**: la identidad y la navegación son requisitos previos para los recorridos protegidos.

**Prueba independiente**: iniciar sesión con una identidad de desarrollo aprobada, navegar por las páginas y comprobar que una identidad no autenticada o inactiva no puede realizar operaciones protegidas.

**Escenarios de aceptación**:

1. **Dado** un usuario de desarrollo activo, **cuando** inicia sesión, **entonces** la aplicación establece una sesión autenticada y muestra el inicio.
2. **Dado** un usuario de desarrollo inactivo o inválido, **cuando** intenta iniciar sesión, **entonces** se deniega el acceso con un mensaje claro que no revela datos sensibles.
3. **Dado** un usuario sin sesión, **cuando** abre una pantalla u operación protegida, **entonces** los datos y las acciones protegidas siguen inaccesibles.

### Historia 2 — Descubrir y gestionar eventos (Prioridad: P1)

Un usuario activo consulta eventos en el calendario, el inicio y su agenda personal; abre su ficha, confirma asistencia o publica un evento.

**Motivo de prioridad**: los eventos y calendarios son funciones centrales y proporcionan destinos para hackatones y trayectos compartidos.

**Prueba independiente**: publicar un evento con una identidad de prueba activa, encontrarlo en el calendario y su ficha, confirmar asistencia y comprobar el estado tras recargar.

**Escenarios de aceptación**:

1. **Dado** un conjunto de eventos publicados, **cuando** el usuario cambia entre vistas mensual, semanal, diaria o agenda, **entonces** se muestran los mismos eventos en sus fechas correspondientes.
2. **Dado** un usuario activo que completa el formulario, **cuando** publica el evento, **entonces** sus datos aparecen en el calendario y en la ficha.
3. **Dado** otro evento con la misma web y fecha, **cuando** se intenta publicar un evento duplicado, **entonces** se advierte de la coincidencia sin afirmar falsamente que se ha guardado o rechazado.
4. **Dado** un evento, **cuando** un usuario activo selecciona «Asistiré», **entonces** su asistencia y el contador se actualizan de forma persistente.

### Historia 3 — Encontrar hackatones y formar equipos (Prioridad: P2)

Un usuario activo encuentra un hackatón, consulta sus datos y se une a un equipo o crea uno con capacidad y perfiles buscados visibles.

**Motivo de prioridad**: los equipos permiten participar en los hackatones y son una función central de la comunidad.

**Prueba independiente**: publicar un hackatón vinculado a un evento, crear un equipo, unirse desde otra identidad y comprobar miembros y plazas después de recargar.

**Escenarios de aceptación**:

1. **Dado** un hackatón, **cuando** se abre su ficha, **entonces** la fecha y el lugar proceden del evento vinculado y se muestran la descripción y los equipos.
2. **Dado** un equipo con plazas, **cuando** un usuario apto entra o sale, **entonces** se actualizan los miembros y la capacidad disponible.
3. **Dado** un usuario que ya pertenece a un equipo de ese hackatón, **cuando** intenta entrar en otro, **entonces** se rechaza la segunda pertenencia sin alterar ningún equipo.
4. **Dado** un hackatón finalizado, **cuando** hay resultados o enlaces a repositorios/demos, **entonces** se muestran en su ficha.

### Historia 4 — Publicar y utilizar un trayecto compartido (Prioridad: P1)

Un conductor publica un trayecto y un viajero busca, solicita una plaza y consulta la decisión y la conversación resultante.

**Motivo de prioridad**: movilidad es un recorrido principal y tiene garantías de privacidad y concurrencia ya definidas en `001-reserva-plaza` y `005-coche-compartido`.

**Prueba independiente**: probar búsqueda, solicitud, aceptación/rechazo, pertenencia al grupo y permisos de conversación con identidades distintas de conductor y viajero contra SQL Server.

**Escenarios de aceptación**:

1. **Dado** un trayecto futuro publicado, **cuando** el viajero busca con filtros admitidos, **entonces** solo ve trayectos válidos y no se revelan direcciones particulares.
2. **Dada** una solicitud pendiente, **cuando** su conductor pulsa **Aceptar**, **entonces** solo se acepta esa solicitud, el viajero entra en el grupo y su privado queda en solo lectura.
3. **Dada** una solicitud pendiente, **cuando** su conductor pulsa **Rechazar**, **entonces** solo se rechaza esa solicitud, no consume plaza y su privado queda en solo lectura.
4. **Dadas** varias solicitudes para un trayecto, **cuando** se envía un mensaje al grupo, **entonces** no se registra como decisión ni respuesta de ninguna otra solicitud.
5. **Dada** una solicitud aceptada o rechazada, **cuando** una persona autorizada abre su conversación, **entonces** puede consultar el historial según `001` y `005`.

### Historia 5 — Revisar denuncias (Prioridad: P2)

Un administrador autorizado revisa y resuelve denuncias. La entrega se limita a estas operaciones; no administra usuarios ni eventos.

**Motivo de prioridad**: la moderación protege a la comunidad sin conceder acceso excesivo ni exponer funciones administrativas a otros roles.

**Prueba independiente**: comparar el acceso de un administrador y un usuario no administrador a la misma denuncia y comprobar autorización del servidor y persistencia tras recargar.

**Escenarios de aceptación**:

1. **Dada** una denuncia de un usuario activo, **cuando** un administrador autorizado abre la cola, **entonces** ve los datos necesarios para revisarla, sin información privada ajena al caso.
2. **Dada** una denuncia pendiente, **cuando** el administrador la resuelve, **entonces** su nuevo estado persiste y se ve al volver a abrirla.
3. **Dado** un usuario no administrador, **cuando** abre la página o llama directamente a una operación administrativa, **entonces** no recibe datos protegidos ni puede cambiar el estado.

### Casos límite

- Si falla el servicio o la base de datos, la página muestra un error explícito y no presenta un estado de éxito.
- Si no hay próximos eventos, viajes, equipos o denuncias, se muestra un estado vacío y no se inventan registros.
- Si el trayecto se llena mientras se tramita una solicitud, prevalecen las garantías de concurrencia de `001`.
- Si un evento o trayecto ya no está disponible al abrir un enlace antiguo, se muestra el estado vigente y se impiden acciones obsoletas.
- Si se recarga o reconecta el navegador durante una conversación, solo se recuperan el historial autorizado y los permisos de escritura vigentes.
- La interfaz debe poder usarse con teclado, en una pantalla estrecha y con movimiento reducido.

## Requisitos

### Requisitos funcionales

- **REQ-001**: La aplicación DEBE ofrecer páginas navegables para las once pantallas de la tabla y todos sus enlaces internos deben resolver a una página válida.
- **REQ-002**: En esta entrega, el inicio de sesión DEBE usar únicamente la identidad de prueba ya disponible en Development y DEBE estar deshabilitado como mecanismo de autenticación en producción. El servidor DEBE derivar el actor de la sesión autenticada y denegar operaciones protegidas a identidades no autenticadas o inactivas. La autenticación real de Tajamar queda aplazada hasta aprobar su contrato.
- **REQ-003**: El inicio DEBE resumir la actividad próxima del usuario y enlazar con el evento, hackatón, trayecto o conversación correspondiente.
- **REQ-004**: El calendario DEBE mostrar los mismos eventos en vistas mensual, semanal, diaria y agenda. «Mi agenda» DEBE incluir los eventos, hackatones, equipos y trayectos relevantes de la identidad autenticada.
- **REQ-005**: Un usuario activo DEBE poder publicar un evento con nombre, ubicación, fecha/hora y estado. La web es obligatoria. Si ya existe un evento con la misma web y fecha, se DEBE mostrar una advertencia de posible duplicado.
- **REQ-006**: Un usuario activo DEBE poder registrar su asistencia a un evento. El contador y la asistencia del usuario DEBEN proceder de datos persistidos.
- **REQ-007**: Un hackatón DEBE estar vinculado a un único evento que aporta fecha y ubicación. Su ficha DEBE admitir descripción, equipos, resultados, galería y enlaces a repositorios/demos según el README.
- **REQ-008**: Un equipo DEBE tener capacidad y perfiles de habilidades que busca. Cada usuario DEBE pertenecer como máximo a un equipo por hackatón; entrar o salir DEBE actualizar las plazas. La búsqueda DEBE poder sugerir equipos cuyas habilidades buscadas coincidan con el perfil del usuario.
- **REQ-009**: La búsqueda, publicación, solicitud de plaza, decisiones del conductor, cancelación y chat DEBEN cumplir [`001-reserva-plaza`](../001-reserva-plaza/spec.md) y [`005-coche-compartido`](../005-coche-compartido/spec.md). Cada solicitud pendiente DEBE tener acciones independientes **Aceptar** y **Rechazar**; un mensaje grupal NO DEBE resolver otras solicitudes.
- **REQ-010**: Cada reserva pendiente DEBE tener un plazo individual de respuesta de 24 horas desde que pasa a **Pendiente**. **Aceptar** o **Rechazar** en esa reserva detiene solo su plazo. Si vence sin decisión, solo esa reserva pasa a **Cerrada**, su privado queda en solo lectura y se avisa al viajero; el trayecto y las demás solicitudes no cambian. Un mensaje grupal NO DEBE detener otro plazo.
- **REQ-011**: Un usuario activo DEBE poder denunciar un objetivo al que tenga acceso y un administrador DEBE poder revisar y resolver la denuncia. Esta entrega se limita a denuncias y su revisión; la gestión de usuarios y eventos queda fuera hasta su aprobación específica en [`002-acceso-usuarios`](../002-acceso-usuarios/spec.md).
- **REQ-012**: Toda acción que cambie estado DEBE persistirse y mostrar el resultado persistido, o mostrar un fallo explícito. La interfaz NO DEBE simular que se ha guardado una publicación, asistencia, equipo, reserva, mensaje o acción administrativa.
- **REQ-013**: Las pantallas con datos DEBEN mostrar estados de carga, vacío y error. La aplicación NO DEBE incluir contraseñas de ejemplo, secretos ni controles de rol en cliente como mecanismo de autorización.
- **REQ-014**: Todas las pantallas DEBEN adaptarse a móvil y poder usarse con teclado, foco visible, etiquetas de formulario y mensajes de estado/error accesibles.
- **REQ-015**: Se DEBE mantener la privacidad de reservas vigente: no publicar direcciones particulares y limitar el historial y la escritura de las conversaciones a participantes autorizados.
- **REQ-016**: Los cambios o cancelaciones de eventos/hackatones DEBEN seguir su especificación de dominio aprobada. La interfaz NO DEBE inventar una transición de estado si no existe una regla aprobada.

### Entidades principales

- **Usuario**: alumno, profesor o administrador cuya identidad activa y permisos verifica el servidor.
- **Evento**: actividad con fecha, ubicación, web, estado de publicación y asistentes.
- **Hackatón**: competición vinculada a un evento, con descripción, equipos, resultados y galería.
- **Equipo**: grupo de un hackatón con capacidad, habilidades buscadas y miembros.
- **Trayecto y reserva**: viaje publicado por un conductor y solicitud de plaza individual de un viajero.
- **Conversación y mensaje**: conversación privada o grupal con permisos según membresía y estado vigentes.
- **Denuncia**: caso asociado al actor autenticado y a un objetivo que puede consultar.

## Criterios de éxito

### Resultados medibles

- **SC-001**: Las 11 pantallas se abren desde la aplicación y el 100 % de sus enlaces internos conduce a una página incluida.
- **SC-002**: Se completan los recorridos aprobados de inicio de sesión, consulta y asistencia a evento, búsqueda de equipo, solicitud de trayecto y revisión de denuncia sin falsos éxitos.
- **SC-003**: El 100 % de los cambios persistidos sigue visible después de recargar la página pertinente.
- **SC-004**: El 100 % de las operaciones administrativas o de reserva no autorizadas se deniega sin alterar datos persistidos.
- **SC-005**: El contenido principal de cada pantalla se puede utilizar en una vista móvil de 360 píxeles y una vista de escritorio de 1280 píxeles sin desplazamiento horizontal.
- **SC-006**: Las acciones principales se pueden completar con teclado y muestran un resultado o error accesible.

## Supuestos y decisiones

- El borrador se basa en el README, los documentos de dominio existentes y las 11 pantallas de Stitch. Las maquetas no reemplazan decisiones de negocio aprobadas.
- Las reglas de coche compartido siguen gobernadas por `001` y `005`; el plazo individual de REQ-010 recoge la decisión aprobada para esta entrega.
- Al aceptar, el viajero entra en el grupo y el chat privado queda en solo lectura; al rechazar, el privado también queda en solo lectura. Mientras la solicitud siga pendiente, el privado permite coordinar; al retirarla, pasa a solo lectura.
- La autenticación real de Tajamar queda aplazada; esta entrega usa la identidad de desarrollo existente.
- El panel se limita a crear, consultar y resolver denuncias. La gestión de usuarios y eventos queda fuera.
- Los cambios/cancelaciones de eventos o hackatones no se implementan aquí si no existe una regla aprobada.
