# Tareas 002. Acceso, administración y moderación

Leer primero la especificación y el plan técnico. Cada tarea de código comienza después de aprobar el diseño y se entrega con el resultado real de sus pruebas. [Especificación](spec.md) · [Plan técnico](plan.md).

## Hecho en la fase documental

- [x] T001 **Preparar la 002 para revisión.** Leer las guías y acuerdos, redactar la especificación, el plan y estas tareas en `docs/002-especificacion` y registrar la aprobación de Gabriel de D01 a D05. Álvaro aprobó formalmente el PR documental y se fusionó en `dev`. [PR #8](https://github.com/Gabriel6966/TajamarProyect/pull/8) · [Decisiones de diseño](spec.md#decisiones-de-diseño).

- [x] T002 **Documentar la identidad común y la matriz de permisos.** El PR #10 incorporó a `dev` el contrato interno, los consumidores, la coordinación de D01 a D03 y los casos positivos y negativos previstos para AC-01 a AC-03. [Identidad y permisos](identidad-y-permisos.md) · [Revisión humana de T002](#revisión-humana-de-t002).

- [x] T004 **Documentar el contrato de acceso real.** En la prueba manual en Swagger, un alumno activo inició sesión y la consulta de su perfil devolvió HTTP `200`. [Contrato y evidencia](plan.md#confirmaciones-para-el-acceso-real).

## Estado de la implementación

- [x] T003 **Identidad y permisos comunes.** Fusionada en `dev` en `85092ca`. La prueba de una operación administrativa real corresponde a T012. [PR #13](https://github.com/Gabriel6966/TajamarProyect/pull/13) · [Comprobaciones de T003](#comprobaciones-de-t003).
- [ ] T005 **Acceso real.** Implementación local y comprobaciones automatizada y manual de AC-05 completadas. Pendiente de revisión y fusión. [Comprobaciones de T005](#comprobaciones-de-t005).

- [ ] T010 **Denuncias de mensajes.** Implementación y comprobaciones terminadas en la rama local, con migración aprobada por Adriana. Pendiente de revisión y fusión. [Comprobaciones de T010](#comprobaciones-de-t010).

- [ ] T011 **Bloqueo entre usuarios.** Reglas, avisos y persistencia comprobados en la rama local con el esquema aprobado por Adriana. Pendiente de revisión humana. [Comprobaciones de T011](#comprobaciones-de-t011).
- [ ] T012 **Administración de denuncias.** Cola y resolución comprobadas. También se verificaron el acceso a la cola con la cuenta real autorizada y la revocación de su sesión al salir. Pendiente de revisión humana. [Comprobaciones de T012](#comprobaciones-de-t012).

## Tareas y evidencias previstas

La tabla recoge la evidencia documental disponible y las pruebas previstas para las tareas pendientes. Las decisiones D01 a D05 indican el alcance aprobado por Gabriel y qué detalles quedan por acordar. [Decisiones de diseño](spec.md#decisiones-de-diseño).

| Tarea | Trabajo | Dependencias | Criterios y evidencia esperada |
|---|---|---|---|
| T002 | Documentar la identidad interna, los consumidores y la matriz aprobada por Gabriel. | T001, revisión y fusión del diseño en `dev` cumplidas en el PR #8. | AC-01 a AC-03. Revisión documental aprobada y fusionada en el PR #10. Identificador, nombre, estado y rol descritos en el contrato interno. |
| T003 | Identidad y políticas comunes en `Acceso/`. Leer el actor y el rol reconocido de la sesión autenticada y comprobar el estado activo en SQL Server. La sesión de desarrollo emite solo el identificador y los roles de prueba se proporcionan en el host de integración. | T002 documentada y fusionada. | AC-01, AC-02 y AC-04 comprobados. AC-03 comprobado en las políticas del servidor y en los recursos existentes. [Comprobaciones de T003](#comprobaciones-de-t003). |
| T004 | Obtener y registrar las confirmaciones de Tajamar para integrar el acceso real. | T001. Puede avanzar por separado del acceso local. | AC-05. [Contrato de la API y prueba manual](plan.md#confirmaciones-para-el-acceso-real), sin datos de credenciales. |
| T005 | Integrar el inicio y cierre reales en Acceso/, la vinculación única con el UsuarioId interno y la sesión revocable en SQL. | T003 fusionada, contrato de T004 documentado y migración aprobada con Adriana. | AC-05. Pruebas automatizadas con proveedor simulado y comprobación manual con la API de pruebas real superadas. [Resultados](#comprobaciones-de-t005). |
| T006 | Conectar el acceso en Angular y revisar el recorrido con David. | T005 validada y coordinación de la pantalla. | AC-06. Registro del recorrido con teclado, errores, destino al entrar y acceso protegido tras el cierre de sesión. |
| T007 | Aplicar la decisión de desactivación a sesiones y conexiones abiertas. | T003 y D01. La variante de sesión real requiere T005. | AC-07. Secuencia reproducible con la misma sesión antes y después de la desactivación, nueva petición y reconexión. |
| T008 | Aplicar D02 al conductor y al viajero, con corte a la hora de salida y aviso privado al conductor. | T003, T007 ya fusionada y D02. | AC-08. Comparar visibilidad, límite temporal, estados, plazas, aviso, aislamiento, repetición, concurrencia y reversión. [Comprobaciones de T008](#comprobaciones-de-t008). |
| T009 | Aplicar D03 a entregas, membresías de grupo, privados e historial. | T007 y T008 fusionadas en `dev`. Pendiente de revisión humana. | AC-09. Baja integrada, límite de salida, reversión, reactivación y avisos. [Verificación de T009](verificacion-t009.md). |
| T010 | Permitir que una cuenta activa denuncie mensajes ajenos que puede leer. Validar categoría, comentario y duplicados. | T003, alcance D05 y esquema aprobado por Adriana. | AC-10. Permisos, validación, persistencia, migración y concurrencia comprobados con LocalDB temporal. La cola se comprueba en T012. [Esquema y contrato](denuncias-t010.md). |
| T011 | Aplicar el bloqueo direccional a las interacciones directas, ocultar privados de forma unilateral, comprobar el consentimiento del solicitante y avisar en privado al confirmar la plaza. | Alcance D04 aprobado por Gabriel y esquema aprobado por Adriana, según confirmó Gabriel. | AC-11. Permisos, aislamiento, reciprocidad, concurrencia, migración y entrega privada comprobados. [Comprobaciones de T011](#comprobaciones-de-t011). |
| T012 | Implementar las operaciones administrativas y protegerlas con la política correspondiente. | T003, T010 y acciones de administración acordadas según D05. La acción de desactivar requiere T007 a T009. Las acciones sobre eventos se coordinan con Adriana. | AC-10 y AC-12. Cola y resolución de denuncias, operaciones aprobadas y pruebas de API que impiden el acceso a roles sin permiso. |
| T013 | Conectar `admin.html` a las operaciones administrativas y revisar la pantalla con David. | T012 y coordinación de la pantalla. | AC-12. Recorrido de administración con resultado visible tras recargar y comprobación de acceso directo sin permiso. |
| T014 | Ejecutar las comprobaciones del bloque y registrar el relevo para el PR hacia `dev`. | T003 y T005 a T013. | AC-01 a AC-12. Comandos y resultados de compilación, pruebas de la 002 y regresión de la 001, y recorridos de pantalla. Vincular criterios y evidencias y dejar cualquier bloqueo explícito. |

## Comprobaciones de T001

- Rama documental creada desde `dev` con árbol limpio, en `fdae848`. Al preparar la publicación, se verificó la misma base en `origin/dev` y que la rama documental aún carecía de referencia remota.
- Leídos el [README](../../README.md), [AGENTS.md](../../AGENTS.md), la [constitución](../../.specify/memory/constitution.md), la [arquitectura](../../docs/architecture.md), la [guía local](../../docs/desarrollo-local.md), los [acuerdos](../../docs/acuerdos/README.md), la [guía de estilo](../../docs/marca/guia-de-estilo.md) y las dos guías del encargo, de 1 y 9 páginas respectivamente. [Guía de trabajo con IA](<../../docs/guia-trabajar-con-ia (1).pdf>) · [Plan del equipo](<../../docs/plan-completo-15-diciembre (2).pdf>).
- El formato de criterios, relevo y evidencia se contrastó con la [lista de revisión humana](../001-reserva-plaza/checklists/revision-humana.md) y la [verificación de la 001](../001-reserva-plaza/verificacion.md).
- Se comprobaron los enlaces y anclas de los tres documentos, la relación entre criterios, decisiones y tareas, el alcance del diff y `git diff --check`.
- Pruebas de aplicación, SQL Server, SignalR y pantallas. **Planificadas, sin ejecutar en esta fase documental.**

## Comprobaciones de T002

- Se verificó `dev` limpio en `634d061`, con los PR #8 y #9 fusionados. La rama de trabajo se creó desde ese commit.
- Se contrastaron el acuerdo de Usuario, la especificación de la 002 y las reglas de la 001 y la 005 con el código que obtiene el actor y autoriza reservas, conversaciones y entregas en el piloto.
- Se comprobaron los enlaces y anclas de la propuesta y el relevo, el alcance de los cambios y `git diff --check`. Las pruebas de T003 están **propuestas y sin ejecutar**. [Casos previstos](identidad-y-permisos.md#pruebas-propuestas-para-t003).
- Se verificaron los diffs del índice y del árbol de trabajo, el alcance de las cinco ediciones documentales y sus enlaces.

## Revisión humana de T002

- [x] Gabriel aprueba la matriz de T002 y confirma `UsuarioId` de tipo `int` para el contrato interno. [Matriz de permisos](identidad-y-permisos.md#matriz-de-permisos).
- [x] `DavidRehak99` aprobó formalmente la revisión documental de T002. Se fusionó en `dev` en `c5b289aed4fbfbe9c893228c82612df4fbdbb3f7`. [PR #10](https://github.com/Gabriel6966/TajamarProyect/pull/10).

## Comprobaciones de T003

- Rama `feat/002-t003-identidad-permisos` desde `dev` en `c06eeaf9371c2f5753529c6deef93e927b4df387`. [PR #12](https://github.com/Gabriel6966/TajamarProyect/pull/12).
- Los roles se leen de la misma identidad autenticada que aporta el ID. `Administrador` exige una asignación explícita y una cuenta activa. La decisión de Gabriel deja `Rol` fuera del esquema y de la configuración manual de desarrollo. El host de pruebas aporta las identidades con rol.
- `dotnet build Tajamar.slnx --no-restore` pasó con 0 avisos y 0 errores. `dotnet test` con los filtros de Acceso, Solicitudes, Trayectos y Conversaciones superó 42 de 42 casos sobre bases temporales en `MSSQLLocalDB`. Pasaron 16 de Acceso, 20 de Solicitudes, 1 de Trayectos y 5 de Conversaciones. Pasó `git diff --check`. [Pruebas de Acceso](../../tests/Tajamar.IntegrationTests/AccesoTests.cs).

| Criterio | Resultado observado |
|---|---|
| AC-01 | Las peticiones anónimas para solicitar plaza y enviar un mensaje recibieron `401`. Una misma sesión registró su ID como viajero y autor aunque el cuerpo indicara otro usuario. Se guardó una solicitud y un mensaje. |
| AC-02 | La lectura con la cuenta activa obtuvo `200`. Tras desactivarla, un nuevo inicio de sesión y las lecturas y escrituras con el token anterior recibieron `403`. Se conservó la solicitud pendiente y se denegó la escritura del mensaje. La política administrativa rechazó también al administrador inactivo. |
| AC-03 | En el servicio de autorización se concedió la política administrativa solo al administrador activo con rol reconocido. Alumno y Profesor pudieron solicitar y consultar su conversación. Un administrador ajeno recibió `403` al intentar aceptar la solicitud y `404` al leer o escribir en el chat. La sesión de desarrollo ignoró el rol presentado por el cliente. Queda por probar una operación HTTP administrativa real cuando se incorpore en T012. |
| AC-04 | El inicio local en `Development` desde loopback obtuvo `200` con el ID existente. En `Production` y desde una IP fuera de loopback en `Development` obtuvo `404`. |

## Comprobaciones de T005

- Rama `feat/002-t005-acceso-real` creada desde `dev` limpio en `85092cae4c63145d616be6e39305d774d6cdac39`, verificado también en `origin/dev`. Gabriel aprobó la integración y confirmó el visto bueno de Adriana a la migración. [Decisiones de T005](plan.md#integración-t005).
- `dotnet build Tajamar.slnx --no-restore` pasó con 0 avisos y 0 errores. `dotnet test Tajamar.slnx --no-restore --filter "FullyQualifiedName~AccesoRealTests"` pasó 18 de 18 casos. La suite completa con `dotnet test Tajamar.slnx --no-build --no-restore` pasó 85 de 85 casos, sin fallos ni omisiones. Se usaron bases temporales en `MSSQLLocalDB`. Pasó `git diff --check`. [Pruebas de T005](../../tests/Tajamar.IntegrationTests/AccesoRealTests.cs).

| Criterio | Resultado observado |
|---|---|
| AC-05 · Intercambio e identidad | El proveedor simulado recibió el inicio y la consulta de perfil por separado. Una cuenta activa obtuvo `204` y los dos recursos propios respondieron `200` con el mismo actor interno. Cuatro accesos concurrentes y uno posterior usaron una sola cuenta nueva. Una coincidencia numérica con un ID del piloto conservó ambas cuentas separadas. |
| AC-05 · Rechazos | Credenciales incorrectas, cuenta inactiva y token rechazado o caducado devolvieron `401`. Perfiles ausentes o inválidos, token ausente o inválido y errores de disponibilidad devolvieron `503`. En todos los casos se comprobó que la sesión no se creó y el acceso de desarrollo quedó deshabilitado. |
| AC-05 · Protección y cierre | Se comprobaron HTTPS, CSRF en inicio y cierre, atributos de la cookie, caducidad SQL y sustitución de sesión al volver a entrar. Tras salir, la fila SQL se eliminó y la cookie anterior obtuvo `401` al consultar la solicitud y el chat y al reconectar a SignalR. |
| AC-05 · Migración | Se migró una base temporal desde `20261208175317_AmpliarModeloCocheCompartido` con datos previos. Se conservaron IDs, estado de la reserva, membresía, estado del chat e historial. El índice rechazó un identificador externo duplicado. La prueba comprobó la concordancia del modelo con el snapshot. |
| AC-01 a AC-04 · Regresión | Ambos recursos rechazaron al actor ajeno. El rol administrativo simulado del proveedor no concedió el permiso de administrador. Una desactivación local bloqueó nuevas peticiones y nuevos inicios. Pasaron los casos anteriores de acceso, reservas y conversaciones incluidos en la suite completa. |

**Verificación manual de AC-05 (11 de diciembre de 2026).** Se ejecutó el servidor de nuestra aplicación en una copia aislada, con la API autorizada de pruebas de Tajamar y una base temporal de LocalDB. El titular introdujo personalmente las credenciales de una cuenta autorizada; no se registraron credenciales, tokens ni datos personales. La API devolvió HTTP 200 en login y perfil, y nuestra aplicación devolvió 204 al iniciar y cerrar sesión. Sin sesión, las consultas de reservas y chat devolvieron 401; con sesión, devolvieron 404 para recursos deliberadamente inexistentes; tras cerrar sesión, ambas rechazaron la sesión anterior con 401. La base temporal se eliminó.

**Alcance de la evidencia.** Esta comprobación usó el servidor de la app, no Swagger ni Angular. La cobertura de titularidad y membresía con recursos existentes y los casos de error corresponden a las pruebas automatizadas con Tajamar simulado. T004 conserva la evidencia del contrato. Las conexiones ya abiertas al desactivar una cuenta se comprueban en T007 y la operación administrativa real en T012.

## Comprobaciones de T006

- Rama `codex/002-t006-acceso-web` desde `origin/dev` en `c29e1e8`, con T005 fusionada. Gabriel confirmó la pantalla 01 de Stitch. `wwwroot/login.html` usa HTML, CSS y JavaScript nativos. [Maqueta confirmada](https://github.com/Gabriel6966/TajamarProyect/blob/5d375a55721ddbba059346b42de53f7bde5c6f0a/src/Tajamar.Web/Vista/stitch_plataforma_web_tajacar/01._inicio_de_sesi_n/code.html).
- **AC-06, recorrido comprobado.** Chrome y Playwright sobre el servidor ASP.NET por HTTPS, con proveedor Tajamar simulado y LocalDB temporal. Se comprobó a 1280 y 360 píxeles el formulario, el foco por teclado y el ojo mostrar u ocultar. La carga correspondía a una respuesta pendiente y una segunda activación no duplicó el envío.
- La cuenta activa inició y cerró sesión con `204` y un valor CSRF actualizado para cada acción. En la misma página se confirmó el inicio y se pudo cerrar sesión. Una consulta protegida devolvió `401 → 200 → 401`. Tras salir, repetir la consulta con la cookie anterior devolvió `401`. Un cierre fallido mostró un error y permitió reintentar.
- La cuenta inactiva y las credenciales inválidas devolvieron `401` con el mismo mensaje. Se verificaron también `503`, fallo de red antes del envío y formulario inactivo sin JavaScript. El recorrido no escribió en `localStorage` ni `sessionStorage`.
- La suite completa de integración pasó 85 de 85 casos en LocalDB temporal. Pasó también `git diff --check`.
- **Pendiente de AC-06.** Integrar el dashboard y acordar con David la navegación de entrada y el cierre desde esa pantalla. El inicio y el cierre actuales se verifican en `login.html`.

## Comprobaciones de T008

**Primer avance verificado.** Reglas del conductor implementadas en `codex/002-t008-reservas-desactivacion` desde `origin/dev` en `857bf2e19242a7afc8083e397acc5a6cf5825fee`. Gabriel aprobó la actualización de D02. [Criterio AC-08](spec.md#criterios-de-aceptación).

- **Conductor en el piloto.** Al marcar solo su cuenta como inactiva en LocalDB temporal, el trayecto con una plaza libre salió del listado general y del filtrado por evento. El detalle público y la solicitud directa devolvieron `404`. El otro trayecto siguió visible. El ocupante conservó el detalle y el solicitante conservó su consulta. En SQL se mantuvieron la capacidad, los estados `Pendiente` y `Aceptada`, las conversaciones existentes y el estado de publicación y cancelación del trayecto.
- **Solicitud concurrente con la baja del conductor.** Tras comprobar la actividad y antes de escribir la solicitud, una segunda conexión no pudo cambiar `Activo`. La solicitud en curso se confirmó antes de la baja. Una nueva solicitud posterior devolvió `404` y en SQL quedó una sola solicitud.
- **Resultados ejecutados.** `dotnet build Tajamar.slnx --no-restore --nologo` pasó con 0 avisos y 0 errores. Las dos pruebas nuevas pasaron y la suite completa en LocalDB temporal pasó 103 de 103 pruebas, sin fallos ni omisiones. Pasó `git diff --check`. [Pruebas de T008](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Desactivacion.cs).
- **Base de la integración.** T007 se fusionó en `69fef98`. T008 conserva el avance anterior y se actualizó a `origin/dev` en `1bf13dd`. La decisión posterior fija el límite en la hora de salida. [PR de T007](https://github.com/Gabriel6966/TajamarProyect/pull/23) · [Plan de integración](plan.md#integración-de-la-baja-en-reservas-t008).

### Resultados de la integración con T007

- La baja y sus efectos en reservas y avisos se confirman juntos. Se verificaron los estados, el aforo y el aviso privado justo antes de salir. A la hora exacta y después se mantuvieron las reservas y no se generó el aviso del conductor. La operación siguió revocando el acceso de la cuenta.
- Se comprobó el aislamiento de otras cuentas y trayectos, la repetición sin duplicar plazas ni avisos, las carreras con una solicitud o aceptación en curso, las bajas cruzadas y la reversión de los cambios al fallar la confirmación. [Pruebas de reservas](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.BajaDeCuenta.cs).
- La primera versión del aviso se guardó para el conductor y se emitió en privado tras el commit. La consulta autenticada con cookie se verificó con Tajamar simulado, sin datos reales. Chrome con red y SignalR simulados comprobó la recuperación, el mensaje accesible en directo, la repetición por identificador y el tratamiento del nombre como texto. En esa versión aún se podía mostrar el marcador de T005. [Pruebas con sesión real de la app](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.cs).
- La compilación final terminó con 0 avisos y 0 errores. La suite final aislada sobre bases temporales de LocalDB pasó 130 de 130 pruebas. En una pasada simultánea con la suite de T009 hubo errores de conexión de LocalDB. La repetición en serie pasó completa. Pasaron `git diff --check` y la comprobación de sintaxis de JavaScript.
- T008 devuelve los identificadores de las reservas que pasan a `Cancelada`. Una vez fusionada T008, la rama de T009 usará ese conjunto dentro de la transacción y se verificará el recorrido completo. Los cambios siguen locales para revisión.

### Nombre visible en el aviso al conductor

- El inicio real reutiliza `usuario.nombre` del perfil confirmado en T004 y actualiza `UsuarioPrueba.Nombre` al confirmar la sesión. La baja opera con el dato local. Si el perfil no ofrece un nombre válido, la cuenta guarda el marcador local y el conductor recibe un aviso genérico sin nombre ni referencias a la solicitud o al trayecto.
- En LocalDB temporal con Tajamar simulado se verificó un nombre válido con un correo de inicio distinto, la ausencia del campo, un marcador, un correo en el campo de nombre y un valor no textual. El conductor recibió el aviso en directo y pudo recuperarlo con su cookie. Un tercero activo quedó fuera de ambas entregas. Se comprobó que la baja no consultó al proveedor. [Pruebas con sesión real de la app](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.cs).
- Chrome con red y SignalR simulados comprobó el aviso con nombre y el genérico, la recuperación, la presentación como texto y la deduplicación. La compilación terminó con 0 avisos y 0 errores. Pasaron 32 de 32 pruebas enfocadas y 134 de 134 en la suite completa, ejecutadas en serie. Se ajustó la barrera de la prueba de concurrencia para distinguir la actualización de estado de la actualización del nombre.

## Coordinación de acuerdos compartidos

- Revisar con Adriana (P2) y Álvaro las decisiones de Evento y el detalle del plazo del conductor. [Evento](../../docs/acuerdos/evento.md).
- Revisar con David (P3) los detalles de Angular. [Frontend](../../docs/acuerdos/frontend.md).

## Comprobaciones de T007

**Estado.** AC-07 implementado y comprobado localmente en `codex/002-t007-desactivacion`, sobre `origin/dev` en `857bf2e19242a7afc8083e397acc5a6cf5825fee`. Gabriel confirmó que T012 invocará la operación interna y Álvaro dio el visto bueno al alcance de SignalR.

- La baja marca la cuenta inactiva y revoca todas sus sesiones SQL en una transacción. Tras confirmar, intenta avisar solo a las conexiones registradas de esa cuenta. El servidor espera hasta dos segundos en total a que los clientes confirmen la recepción y después corta esas conexiones, incluso si alguna entrega falla. El aviso incluye «Tu cuenta se ha desactivado» y, cuando se proporciona, únicamente el motivo autorizado para esa persona.
- Desde la portada, `chat.html` abre SignalR con la cookie de T005. El servidor lista solo las conversaciones de las que el actor es miembro, exige CSRF en el envío y conserva la restricción de solo lectura. El navegador no usa el token del piloto en ese recorrido. El registro de cada conexión precede a una segunda comprobación de actividad para cubrir la carrera con la baja.
- **Pruebas automatizadas de la versión integrada.** `dotnet build Tajamar.slnx -p:RestoreIgnoreFailedSources=true -p:NuGetAudit=false --nologo` pasó con 0 avisos y 0 errores. `dotnet test Tajamar.slnx --no-build --no-restore --nologo` pasó 109 de 109 casos en bases temporales de LocalDB, incluidos los 8 de T007. Se comprobó el aviso genérico sin motivo, el cierre si falla el envío, la cancelación del solicitante al confirmar la baja, los dos órdenes del inicio concurrente y la reversión ante un fallo previo al commit. [Pruebas de T007](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.cs).
- **Chrome desde el inicio de sesión y la portada.** Con Tajamar simulado y LocalDB temporal, dos sesiones de la cuenta afectada y dos pestañas de una cuenta de control abrieron cuatro WebSockets. Se verificaron los rechazos de chat ajeno (`404`), envío sin CSRF (`400`) y conexión desde otro origen (`403`). Al ejecutar la operación interna, ambas sesiones afectadas vieron el aviso accesible con el motivo público simulado, perdieron el acceso y sus WebSockets se cerraron. La lectura, el envío y la reconexión devolvieron `401`. La cuenta de control no recibió el aviso y siguió enviando y recibiendo mensajes. La comparación en SQL confirmó que se conservaron la reserva, el aforo, las membresías y el historial.
- **Chrome con pérdida simulada del aviso.** Se descartó el aviso para una de las conexiones afectadas durante un segundo recorrido. El servidor cerró las dos conexiones afectadas, ambas sesiones quedaron revocadas y la cuenta de control siguió conectada y recibiendo mensajes.
- **Evidencia anterior a la integración.** La suite en la base `2410935c9e4009a913fa746f2de6707b6a226f8c` pasó 107 de 107 casos, incluidos 7 de T007. En el chat del piloto se verificó con SignalR simulado que el motivo con caracteres de marcado se presentaba como texto y el aviso seguía visible tras el cierre.

**Límites y relevo.** El registro y el corte de conexiones operan en una instancia del servidor. La entrega del aviso es de mejor esfuerzo y no se guarda para clientes desconectados. El corte en otras instancias necesitaría coordinación entre ellas. La revocación SQL bloquea las nuevas peticiones y reconexiones. T012 conectará la operación interna con la administración.

## Comprobaciones de T010

- **Migración.** Gabriel confirmó el visto bueno de Adriana. La prueba parte del esquema `20261212210820_AnadirPush`, aplica `20261213205044_AnadirDenuncias` en LocalDB temporal y comprueba el historial anterior y el índice único filtrado. EF Core confirmó que el modelo y el snapshot coinciden. [Prueba de actualización](../../tests/Tajamar.IntegrationTests/ModeracionMigracionTests.cs).
- **Servidor.** Los 15 casos de moderación pasaron en LocalDB temporal con Tajamar simulado. Dos sesiones del mismo usuario enviaron en paralelo y obtuvieron `201` y `409` con una sola fila pendiente. Una segunda inserción directa con esa pareja también fue rechazada por el índice de SQL Server. Se admitieron otro mensaje de la misma autora y el mismo mensaje por otro denunciante. Al marcar la primera denuncia como resuelta mediante un fixture, se pudo registrar otra pendiente para la misma pareja. También se verificaron los permisos, privacidad, revocación, CSRF, categorías y límites del comentario. [Pruebas de integración](../../tests/Tajamar.IntegrationTests/ModeracionTests.cs).
- **Chrome.** Con la app en HTTPS local, una sesión iniciada con Tajamar simulado abrió un chat privado en solo lectura. El formulario real obtuvo `201` con estado Pendiente y `409` al repetir la denuncia. LocalDB confirmó una única fila, el comentario recortado y el historial intacto. La repetición devolvió el aviso antes de una segunda escritura y no produjo un error del índice en los logs de la app. En el avance anterior se comprobaron también el teclado, el foco y la validación del formulario a 1200 y 360 píxeles con respuestas de API simuladas.
- **Compilación y regresiones.** `dotnet build Tajamar.slnx -p:RestoreIgnoreFailedSources=true -p:NuGetAudit=false --nologo` pasó con 0 avisos y 0 errores. `dotnet test Tajamar.slnx --no-build --no-restore --nologo -- RunConfiguration.MaxCpuCount=1 xUnit.ParallelizeTestCollections=false` pasó 153 de 153 casos. En la primera pasada hubo un timeout en una prueba de avisos de T008. La repetición de ese escenario y las pasadas en serie lo superaron. Pasaron `node --check` de `chat.js` y `git diff --check`.
- **Alcance de la comprobación.** Se aplicó la migración a bases temporales con datos ficticios. La cola y la resolución se entregarán en T012. [Esquema y contrato](denuncias-t010.md).

## Comprobaciones de T011

- **Persistencia.** Gabriel confirmó el visto bueno de Adriana a las tres tablas. Se aplicó `20261214153855_AnadirBloqueosUsuarios` a bases nuevas y desde `20261213205044_AnadirDenuncias`, siempre en LocalDB temporal. La actualización conservó la conversación y su historial. SQL Server confirmó los tres índices únicos y rechazó tanto una pareja duplicada como un autobloqueo. EF Core confirmó que el modelo y el snapshot coinciden. [Prueba de migración](../../tests/Tajamar.IntegrationTests/BloqueosMigracionTests.cs).
- **Servidor y SignalR.** Pasaron los nueve casos de T011 con el registro SQL y cuentas ficticias. Se comprobó autorización, CSRF, reciprocidad, ocultación unilateral, historial, grupos y la carrera entre el alta de un bloqueo y una solicitud. Con bloqueos entrantes o mutuos la plaza queda Pendiente hasta la decisión del conductor. Cuatro conexiones WebSocket comprobaron que solo la viajera que había bloqueado al solicitante recibe el aviso al aceptar la plaza, una sola vez. Crear o rechazar la solicitud no emitió ese aviso. También se verificó que el consentimiento propio se invalida al retirar el bloqueo y que un bloqueo posterior requiere un aviso nuevo. [Pruebas de T011](../../tests/Tajamar.IntegrationTests/BloqueosTests.cs).
- **Chrome.** El chat en HTTPS local con Tajamar simulado permitió bloquear, conservar y leer el historial en ambas cuentas, desbloquear y ocultar un privado solo para una cuenta tras recargar. En el piloto de movilidad se comprobó el aviso previo, la confirmación del solicitante, la solicitud Pendiente y su aceptación por el conductor sin un paso para la ocupante. La entrega privada se verificó con WebSockets en las pruebas del servidor.
- **Regresiones.** Compilación con 0 avisos y 0 errores. En la primera pasada, una prueba de concurrencia pausó en la consulta nueva de ocupantes. Se ajustó el punto de pausa y se comprobó de nuevo que SQL bloquea la baja del conductor mientras está en curso la solicitud. La repetición de la suite completa en serie pasó 184 de 184 casos en LocalDB temporal. Pasó `node --check` en los cuatro módulos JavaScript modificados, junto con `git diff --check`.
- **Límites de la base verificada.** El aviso por incorporación se entrega a las sesiones conectadas al chat o al mapa, sin bandeja para quienes estén desconectados. El recorrido de solicitud y aceptación conserva las rutas locales de desarrollo del piloto. [Contrato de T011](bloqueos-t011.md).

## Ampliación de avisos de T011

- **Aviso persistente.** La migración `20261214162734_AnadirAvisosIncorporacionTrayecto` conservó el historial al actualizar desde el esquema anterior. Las pruebas comprobaron el alta en la misma transacción de la aceptación, el rollback al fallar, dos destinatarios, la unicidad SQL, la privacidad de la proyección, la paginación y la lectura idempotente con CSRF. Pasaron 12 casos de T011 y 187 de 187 en la suite en serie. La compilación terminó con 0 avisos y 0 errores. EF Core confirmó que el modelo coincide con el snapshot.
- **Web Push.** La migración `20261214163552_VincularSuscripcionesPushASesion` conservó las suscripciones anteriores y permitió eliminar en cascada solo las vinculadas a la sesión que se cierra. Con el proveedor simulado se verificaron el alta y la baja voluntarias, CSRF, la entrega cifrada una vez por dispositivo tras confirmar la plaza, el rechazo a otra sesión o a un ticket vencido, y la conservación de la plaza y el aviso si falla el envío. Pasaron 11 casos específicos de Web Push.
- **App cerrada.** Después de que el registro en un contexto incógnito devolviera un error, un perfil temporal de Chrome sin cuentas se suscribió al proveedor real. El transporte de la app obtuvo HTTP `201` con una suscripción y una clave VAPID temporales. El service worker mostró «Hay una novedad en tu trayecto» con todas las pestañas de la app cerradas. El endpoint de autorización estaba simulado en ese ensayo y rechazó un nuevo intento tras retirar la sesión. No hubo prueba en móvil.
- **Regresiones de la ampliación.** La compilación terminó con 0 avisos y 0 errores. La suite en serie pasó 191 de 191 casos en LocalDB temporal. Pasaron la comprobación de EF, `node --check` en los seis scripts de la ampliación y `git diff --check`.
- **Entrega.** La primera parte reúne el bloqueo, la migración del aviso y la bandeja. La segunda incorpora la vinculación del navegador y la entrega Web Push. [Esquema aprobado](bloqueos-t011.md#ampliación-aprobada-por-gabriel).

## Comprobaciones de T012

- **Base.** `codex/002-t012-administracion` parte de `origin/dev` en `9e075c7`, con T011 fusionada. [PR #34](https://github.com/Gabriel6966/TajamarProyect/pull/34).
- **AC-10 y AC-12, API de denuncias.** Pasaron siete casos con LocalDB temporal. Una petición anónima devuelve `401`; alumno, profesor, rol desconocido y administrador inactivo obtienen `403` en las tres operaciones. Un administrador activo pagina y consulta las denuncias. El detalle se limita al mensaje denunciado. En acceso real, un CSRF ausente o ajeno devuelve `400`. Dos administradores concurrentes obtienen `200` con una sola transición, un solo evento operativo y el estado **Resuelta** al volver a consultar. [Pruebas de administración](../../tests/Tajamar.IntegrationTests/AdminDenunciasTests.cs).
- **Identidad real.** Gabriel aprobó la asignación administrativa y confirmó el visto bueno verbal de Adriana a `SesionesAcceso.RolAutorizado`. La migración inmediata anterior se probó con una sesión vigente y una suscripción vinculada. La actualización deja esa sesión como Alumno y conserva la suscripción. Con Tajamar simulado, un perfil activo sin curso accedió a la cola como Administrador, resolvió una denuncia con CSRF y dejó de acceder al cerrar sesión. La operación interna de baja revocó dos sesiones de prueba. Los casos con rol ausente, inválido o discrepante mantuvieron acceso ordinario y recibieron `403` de la API de administración. [Pruebas de Acceso real](../../tests/Tajamar.IntegrationTests/AccesoRealTests.cs) · [Condiciones de asignación](administracion-t012.md#asignación-administrativa-y-decisiones-del-equipo).
- **Cuenta real autorizada.** En HTTPS local, con la API de pruebas de Tajamar y LocalDB temporal, iniciar sesión devolvió `204`, consultar `GET /api/admin/denuncias` devolvió `200` y salir devolvió `204`. Repetir la consulta con la sesión anterior devolvió `401`. [Comprobación real](administracion-t012.md#comprobación-con-la-cuenta-real).
- **Interfaz.** El subagente de frontend revisó el marcador de `admin.html`, los enlaces de navegación y el uso de sesión y CSRF. Gabriel entregó la captura de Stitch. El recorrido visual y la conexión al contrato corresponden a T013. [Relevo de frontend](administracion-t012.md#relevo-para-t013).
- **Compilación y regresiones.** Compilación con 0 avisos y 0 errores. EF Core confirmó que el modelo y el snapshot coinciden. Pasaron 53 casos específicos de acceso real, administración y baja, y 216 de 216 en la suite completa en serie con LocalDB temporal. La primera pasada detectó que la prueba de Web Push asumía que su migración era la última. Se ajustó para seleccionar su migración y comprobar que las suscripciones se conservan al aplicar también T012. Pasó `git diff --check`.

## Relevo

- **Último avance.** API de denuncias de T012 y relevos de identidad y frontend en la rama local `codex/002-t012-administracion`. [Contrato y decisiones](administracion-t012.md).
- **Siguiente paso.** Revisar el cambio local de T012 antes de publicar su PR hacia `dev`. T013 parte de `dev` tras la fusión de su dependencia y continúa con la captura recibida.
- **Pendientes posteriores.** Coordinar T006 con David. T007 cubre las conexiones abiertas y T012 la operación administrativa real. El acuerdo de las 24 horas sigue en su trabajo separado.
