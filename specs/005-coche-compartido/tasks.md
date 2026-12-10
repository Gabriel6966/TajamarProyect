# Tareas de implementación de coche compartido (005)

Estas tareas continúan el bloque **P4** sobre `dev`, partiendo del diseño de [`spec.md`](./spec.md) y [`plan.md`](./plan.md). Cada bloque puede entregarse en su rama desde `dev` (`feat/005-*`) mediante PR revisado por otro compañero, manteniendo en verde `AC-01` a `AC-09` en todo momento. Marca cada tarea solo cuando puedas aportar la evidencia real ejecutada.

| Tarea | Criterios | Rama sugerida | Depende de |
|---|---|---|---|
| T001. Ampliar modelo y migración EF Core | Base de AC-10 a AC-20 | `feat/005-publicar-trayectos` | Revisión humana del diseño 005 + coordinación `Datos/` (P2) |
| T002. Publicar, filtrar y cancelar trayectos | AC-10, AC-11, AC-12, AC-20 | `feat/005-publicar-trayectos` | T001 |
| T003. Paradas y cálculo de rutas (ORS) | AC-13, AC-14, AC-15, AC-20 | `feat/005-paradas` / `feat/005-mapa-rutas` | T002 |
| T004. Mejoras de conversaciones y acuerdos de privados | AC-16, AC-17, AC-20 | `feat/005-chat` | T001 |
| T005. Token SignalR para navegador y eventos nuevos | AC-18, AC-20 | `feat/005-chat` | T003, T004 + coordinación `Program.cs` (P1) |
| T006. Pantallas `trayectos.html` y `chat.html` (`mapa.js`, `chat.js`) | AC-17, AC-18, AC-19 | `feat/005-mapa` / `feat/005-chat` | T002, T003, T005 + `api.js` (P3) |
| T007. Verificación integral y entrega final | AC-01 a AC-20 | PR hacia `dev` | T006 |

- [ ] T001 **Ampliar el modelo y generar la nueva migración.** Añadir a `Trayecto` los campos de sentido, `EventoId?`, `AdmiteParadas`, `Cancelado`, zona aproximada, coordenadas y ruta/duración estimada. `EventoId` se añade como columna nullable sin clave foránea inicial; añadir la clave foránea y los avisos automáticos de eventos en una migración posterior, una vez fusionado `Evento` (`T-05`) en `dev`. Crear la entidad `Parada` y su configuración EF en `src/Tajamar.Web/Datos/Configuraciones/`. Generar una migración nueva sin modificar `InicialReservas`, coordinarla con P2 y someterla a revisión humana. Verificar que aplica sobre una base vacía y sobre una base con `InicialReservas`, y que `dotnet test` sigue pasando.

- [ ] T002 **Implementar publicación, cancelación y búsqueda con filtros.** Crear `PublicacionEndpoints.cs` (`POST /api/trayectos` y `POST /api/trayectos/{id}/cancelar`) y ampliar `TrayectosEndpoints.cs`. Validar usuario activo, fechas futuras, plazas válidas y límites geográficos oficiales de la Comunidad de Madrid. Garantizar que las respuestas nunca incluyan direcciones particulares. Usar `BloquearTrayectoAsync` al cancelar, pasar pendientes y aceptadas a **Cerrada** según la opción B ratificada por el equipo, persistir un aviso por viajero afectado y emitir notificación SignalR tras confirmar. Cubrir AC-10, AC-11 y AC-12 con pruebas de integración en SQL Server.

- [x] T003 **Implementar paradas acordadas e integrar `RutasServicio`.** Añadir endpoints para proponer parada sobre una solicitud activa (si `AdmiteParadas = true`) y para que el conductor la acepte o rechace. Integrar el `RutasServicio` ya incorporado en `dev` por el PR #6, manteniendo la clave de OpenRouteService solo en servidor, el timeout breve y la degradación controlada. Al aceptar una parada, recalcular ruta/hora estimada y notificar a los ocupantes (`RutaActualizada`) tras confirmar. Probar AC-13, AC-14 y AC-15 en SQL Server usando un handler HTTP simulado para OpenRouteService.

  **Evidencia ejecutada (2026-12-08).** `dotnet build Tajamar.slnx --no-restore` pasó con cero errores y advertencias. Las cinco pruebas `ParadasEndpointsTests` pasaron en SQL Server Developer: propuesta por el viajero y visibilidad restringida; rechazo si el trayecto no admite paradas o el punto queda fuera de Madrid; aceptación y recálculo con ORS simulado; evento `RutaActualizada` solo al conductor y ocupantes activos; rechazo sin recálculo y degradación controlada cuando ORS responde `503`. Una prueba bloqueó deliberadamente el handler ORS y confirmó que otra operación SQL del trayecto podía continuar, sin mantener el bloqueo durante la llamada externa. La suite completa pasó **48/48**. LocalDB no está instalado en esta máquina; se usó `TAJAMAR_TEST_SQLSERVER` apuntando a SQL Server Developer.

- [x] T004 **Verificar límites y paginación; aplicar las reglas de privados en `Conversaciones/`.** El PR #5 ya añadió el máximo de 1.000 caracteres y la paginación determinista por cursor (`antesDeId`, `limite`); verificar y conservar esas garantías y el `404` para terceros. Aplicar la regla aclarada: privados en solo lectura tras **Aceptar**, **Rechazar** o **Retirar**, afectando solo a la solicitud correspondiente, y cancelación voluntaria de una reserva permitida incluso después de la salida. Cubrir AC-16 y AC-17 con pruebas de integración.

  **Evidencia ejecutada (2026-12-10).** Los privados pasan a solo lectura en la misma transacción al aceptar, rechazar o retirar; los participantes conservan el historial, y el grupo sigue admitiendo mensajes tras la aceptación. Se añadió cobertura para la baja voluntaria después de la salida. Las suites `ConversacionesTests` y `SolicitudesSqlServerTests` pasaron **27/27** contra SQL Server Developer.

- [x] T005 **Configurar `access_token` en `/hubs/reservas` y emitir eventos nuevos.** Permitir la lectura del token en query string para las conexiones WebSocket hacia `/hubs/reservas` (coordinado con P1 en `Acceso/` y `Program.cs`) validando siempre usuario activo. Verificar con una conexión SignalR real que un cliente autenticado por query recibe `MensajePublicado`, `RutaActualizada` y `TrayectoCancelado` únicamente cuando está autorizado, y que un usuario inactivo o no participante no recibe eventos.

  **Evidencia ejecutada (2026-12-10).** `Program.cs` copia `access_token` a la cabecera de autorización solo en `/hubs/reservas`, sin reemplazar una cabecera existente; la política de usuario activo sigue aplicándose. Las pruebas usan WebSockets con token exclusivamente en query string, verifican rechazo para usuario inactivo y ausencia de autenticación por query en otras rutas. Las cuatro pruebas de autenticación y de los eventos `MensajePublicado`, `RutaActualizada` y `TrayectoCancelado` pasaron **4/4**; los eventos llegaron solo a destinatarios autorizados.

- [ ] T006 **Implementar la interfaz web de mapa y chat.** Construir `trayectos.html` + `js/mapa.js` (Leaflet + OpenStreetMap con atribución, filtros, publicación/cancelación, solicitud de plaza y gestión de paradas) y `chat.html` + `js/chat.js` (historial paginado, envío con límite visible, cliente SignalR con reconexión y recarga por HTTP). Cada solicitud pendiente debe mostrar acciones independientes **Aceptar** y **Rechazar**: aceptar incorpora al viajero al grupo y deja el privado en solo lectura; rechazar deja solo en lectura el chat de esa solicitud. Los mensajes del grupo no deben resolver otras solicitudes. Pasar todas las peticiones por `js/api.js` (P3) y usar `textContent` para datos de usuario. Documentar comprobación visual sin errores de consola y manejo legible de errores HTTP.

- [ ] T007 **Verificar el conjunto completo y entregar.** Ejecutar la suite completa en SQL Server LocalDB comprobando que pasan tanto `AC-01` a `AC-09` como todas las pruebas nuevas (`AC-10` a `AC-20`), validar la configuración de secretos fuera del repositorio y completar la segunda sección de [`checklists/revision-humana.md`](./checklists/revision-humana.md) en el PR correspondiente hacia `dev`.

### Pendiente aparte (fuera del PR actual)

- Definir e implementar el plazo individual de 24 horas por solicitud pendiente. **Aceptar** o **Rechazar** en esa solicitud detiene solo su plazo; los mensajes del grupo no cuentan como respuesta. Antes de implementarlo, ratificar cuándo comienza el plazo y qué estado y aviso corresponden al vencer.

```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

## Estado de ejecución (2026-12-08 a 2026-12-10)

- **AC-16, verificación parcial de T004 (no completa la tarea):** las pruebas `ConversacionesTests` cubren mensajes vacíos y el límite de 1.000 caracteres, paginación ascendente por cursor, parámetros inválidos y `404` para terceros. Ejecutadas contra SQL Server Developer mediante `TAJAMAR_TEST_SQLSERVER`: **5/5 pasaron**. La ejecución inicial con la conexión predeterminada falló porque esta máquina no tiene LocalDB instalado.
- **T001, implementación iniciada (2026-12-08):** añadidos los campos de `Trayecto`, la entidad y configuración de `Parada`, y la migración `20261208175317_AmpliarModeloCocheCompartido`. La migración conserva filas previas, agrega defaults para los nuevos campos no anulables y no crea FK para `EventoId`. Las pruebas de migración (base vacía y actualización desde `InicialReservas`) pasaron **2/2**.
- **Verificación general:** `dotnet test .\Tajamar.slnx --no-restore --logger "console;verbosity=minimal"` contra SQL Server Developer pasó **37/37**. La ejecución predeterminada requiere LocalDB, que no está instalado en esta máquina.
- **Pendiente:** T001 permanece sin marcar hasta completar la coordinación de la migración con P2 y la revisión humana de diseño. Las decisiones 1–4 fueron ratificadas por el equipo el 8 de diciembre de 2026. T004 depende de T001.
- **Siguiente paso:** T004 y T005 están implementadas y verificadas; continuar con T006. T001 y T002 siguen sin marcarse como completadas hasta cerrar la revisión humana y la coordinación de la migración con P2.

- **T002, implementación en curso:** publicación, filtros y cancelación implementados; se rechazan temporalmente destinos con `EventoId` hasta que exista la fuente de eventos (`T-05`). La cancelación está cubierta para conductor/tercero, transición de solicitudes, cierre de conversaciones, avisos persistidos, consulta histórica autorizada y emisión SignalR solo a participantes activos.
- **Privacidad geográfica:** por decisión de P4, las respuestas públicas redondean coordenadas y geometría GeoJSON a dos decimales (aprox. 1 km); se conserva la precisión completa solo en servidor.
- **Pruebas T002 ejecutadas:** `PublicacionTrayectosTests`, **6/6 pasaron** contra SQL Server Developer, incluida aproximación de coordenadas/ruta y cancelación. Tras corregir regresiones de compatibilidad de trayectos heredados y permisos de consulta, la suite completa pasó **43/43** también después del cambio de redondeo.
- **Pendiente:** T001 y T002 siguen sin marcar como completadas hasta completar la revisión humana y la coordinación de la migración con P2. La comprobación de LocalDB no se pudo ejecutar en esta máquina; se usó SQL Server Developer mediante `TAJAMAR_TEST_SQLSERVER`.
- **Verificación integral (2026-12-10):** `dotnet test .\Tajamar.slnx --no-restore --logger "console;verbosity=minimal"` pasó **51/51** en SQL Server Developer mediante `TAJAMAR_TEST_SQLSERVER`; LocalDB no está instalado.
