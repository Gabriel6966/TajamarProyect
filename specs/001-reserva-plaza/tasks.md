# Tareas de implementación de la reserva de plaza

Estas tareas corresponden al PR de `feat/001-reserva-plaza` hacia `dev`. El diseño entró en `main` con el PR #1. Quien inicia el piloto toma T001. Al retomar el trabajo, continúa en la misma rama y el mismo PR a partir de la primera tarea pendiente. Consulta la [especificación](./spec.md) y el [plan técnico](./plan.md) y marca cada tarea cuando puedas aportar la evidencia indicada.

| Tarea | Criterios | Depende de |
|---|---|---|
| T001. Base de pruebas y modelo | Base de AC-01 a AC-09 | Diseño fusionado |
| T002. Crear solicitudes | AC-01, AC-02 | T001 |
| T003. Resolver una solicitud | AC-03, AC-04, AC-05 | T002 |
| T004. Ocupar la última plaza | AC-06, AC-07 | T003 |
| T005. Liberar y volver a solicitar | AC-08, AC-09 | T004 |
| T006. Verificar y entregar | AC-01 a AC-09 | T005 |

- [x] T001 **Preparar una ejecución repetible.** Crear la solución .NET 10 en la raíz y los proyectos web y de integración descritos en el plan. Preparar una base SQL Server desechable y las migraciones de EF Core para trayectos, solicitudes, conversaciones, miembros, mensajes y avisos. Usar cuentas activas e inactivas ficticias y trayectos de prueba. Documentar la puesta en marcha con una cadena de conexión local de ejemplo sin secretos. Verificar que las migraciones se aplican a una base vacía y que una prueba puede crear y consultar un trayecto. [Guía de desarrollo local](../../docs/desarrollo-local.md).

  **Evidencia del relevo.** La solución compiló con cero errores y advertencias. `dotnet test Tajamar.slnx --no-build` pasó en SQL Server LocalDB (1 de 1). La prueba aplicó `InicialReservas` sobre una base vacía, guardó tres usuarios ficticios y un trayecto, y los recuperó desde otro contexto. EF confirmó que el modelo coincide con la migración. La web respondió `200 Healthy` en `/health`.

- [x] T002 **Crear la solicitud y el privado en una sola operación.** Implementar el acceso de desarrollo, la autorización en el servidor y la creación con unicidad activa. Probar una petición normal, un usuario inactivo, el conductor que solicita su propio viaje y un viajero que repite la petición, incluso con dos conexiones concurrentes. En el caso válido deben quedar una pendiente, un privado accesible a sus dos participantes y las mismas plazas disponibles. Los intentos denegados y duplicados carecen de efectos adicionales.

  **Evidencia del relevo.** La solución compiló con cero errores y advertencias. `dotnet test Tajamar.slnx --no-build` pasó en SQL Server LocalDB (10 de 10). AC-01 creó una solicitud pendiente, un chat con exactamente dos miembros y cero plazas ocupadas. Los dos participantes pudieron leer el historial y un tercero recibió `404`. AC-02 devolvió `403` al conductor y al usuario inactivo. Los envíos duplicados consecutivos y simultáneos produjeron un `201` y un `409`, con una sola solicitud y un solo privado en la base. La prueba simultánea abrió dos conexiones SQL distintas. EF verificó que el esquema coincide con la migración inicial.

- [x] T003 **Implementar aceptación, rechazo y retirada.** Aplicar las transiciones previstas como conductor o solicitante, comprobar el actor en el servidor y rechazar la transición si el estado ya ha cambiado. Con dos plazas y dos aceptaciones sucesivas, probar que el grupo sólo se crea en la primera, tiene los miembros correctos y cada aceptación ocupa una plaza. Cubrir también rechazo, escritura denegada en ese privado y retirada de una pendiente sin consumir plaza. Las pruebas de AC-03 a AC-05 deben comprobar estados, plazas, derechos del actor y unicidad del grupo en SQL Server.

  **Evidencia del relevo.** La solución compiló con cero errores y advertencias y `dotnet test Tajamar.slnx --no-build` pasó en SQL Server LocalDB (16 de 16). AC-03 pasó de dos plazas libres a una y luego a cero, con el mismo grupo y sus miembros correctos. AC-04 conservó el historial del privado, bloqueó los envíos del conductor y el viajero y mantuvo la plaza libre. AC-05 registró la retirada sin ocupar plaza ni crear un grupo. Las pruebas comprobaron los permisos de cada actor y que una aceptación simultánea con una retirada, desde conexiones SQL distintas, confirma una sola decisión y devuelve el mismo estado vigente en ambas respuestas. EF comprobó que la migración existente cubre el modelo. [Guía de desarrollo local](../../docs/desarrollo-local.md).

- [x] T004 **Implementar y demostrar el cierre por aforo.** En la transacción del plan, cerrar todas las demás pendientes al llenarse el trayecto, conservar los privados como historiales de sólo lectura y persistir un aviso por solicitud cerrada. Autorizar los envíos del grupo y entregar las actualizaciones de SignalR tras confirmar. Verificar la búsqueda y el acceso directo con conductor, ocupante, solicitante cerrado y tercero. Ejecutar AC-06 con tres pendientes y sólo una plaza. Coordinar dos aceptaciones distintas mediante una barrera y dos conexiones SQL, cada una con su propio `DbContext`. Comprobar una aceptación, dos cierres, cero plazas, un grupo y dos avisos. Repetir ambas decisiones, comprobar que no se duplican efectos y verificar que cada privado cerrado conserva el historial, accesible sólo para sus dos participantes. Intentar escribir como conductor y como viajero en cada privado cerrado y comprobar que el historial sigue igual. Un fallo inducido antes del commit debe revertir los cambios y no emitir ningún aviso en tiempo real. AC-07 debe demostrar que el grupo aún admite mensajes y que el trayecto lleno desaparece de la búsqueda.

  **Evidencia del relevo.** La solución compiló con cero errores y advertencias y `dotnet test Tajamar.slnx --no-build` pasó en SQL Server LocalDB (19 de 19). AC-06 obtuvo una aceptación, dos cierres (incluida la solicitud que nadie intentó aceptar), cero plazas, un grupo y dos avisos. Los reintentos conservaron el resultado. Cada privado cerrado conservó su historial y bloqueó los envíos de ambos participantes. El viajero conectado recibió su aviso en SignalR y el desconectado recuperó el suyo por HTTP. Un fallo inducido antes del commit restauró las solicitudes pendientes y sus privados abiertos, con cero reservas, grupos, avisos persistidos o eventos en directo. AC-07 verificó la búsqueda y el acceso de cada rol y recibió los eventos de los mensajes de grupo únicamente en las conexiones del conductor y el ocupante. EF comprobó que la migración existente cubre el modelo. [Guía y ejecución individual de AC-06](../../docs/desarrollo-local.md).

  **Siguiente paso.** Continuar con T005 en esta rama. Cambiar la reserva a Cancelada y retirar al ocupante del grupo en la misma transacción, con el bloqueo del trayecto. La disponibilidad se calcula con las solicitudes Aceptadas y la publicación de mensajes comprueba los miembros activos después del commit.

- [ ] T005 **Implementar la baja y la solicitud posterior.** Cancelar la reserva del ocupante y retirar su acceso como miembro del grupo en la misma transacción. Comprobar que repetir la baja sólo libera una plaza. Probar por separado la búsqueda de un viaje aún publicado y futuro, de otro pasado y de otro sin publicar. Realizar una nueva solicitud como uno de los viajeros cuyo privado se cerró por aforo. El trayecto futuro y publicado debe reaparecer. La nueva solicitud queda pendiente con otro identificador y otro privado que admite mensajes. El privado anterior conserva sus mensajes y su cierre, y ningún tercero puede acceder a él. Enviar un mensaje en el privado nuevo y comprobar que aparece únicamente allí.

- [ ] T006 **Entregar evidencia reproducible.** Ejecutar los comandos siguientes desde la raíz con la base SQL Server de pruebas disponible. En el PR de implementación, enlazar el diseño, indicar cómo arrancar la aplicación con usuarios ficticios y relacionar AC-01 a AC-09 con las pruebas ejecutadas. Incluir el resultado concreto de AC-06 antes y después de repetir las decisiones y de AC-09 al comparar los identificadores y los historiales. Un compañero podrá repetir la secuencia con los datos documentados.

```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

La comprobación de concurrencia requiere SQL Server con conexiones simultáneas. Documentar junto a las pruebas cómo configurar esa conexión y cómo ejecutar de forma individual el caso AC-06 para facilitar su revisión.
