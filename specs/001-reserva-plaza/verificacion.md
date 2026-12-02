# Verificación del piloto de reserva de plaza

El diseño aprobado se documentó en el PR #1 y la implementación está en el PR #2 hacia `dev`. [Diseño](https://github.com/Gabriel6966/TajamarProyect/pull/1) · [Implementación](https://github.com/Gabriel6966/TajamarProyect/pull/2) · [Lista de revisión humana](checklists/revision-humana.md).

## Ejecución verificada

Se restauró y compiló `Tajamar.slnx` con .NET 10. La compilación terminó con cero errores y advertencias. En SQL Server LocalDB pasaron las 21 pruebas, con cero errores y cero omitidas. Cada prueba usó una base temporal con identidades ficticias y las migraciones del piloto. [Guía de desarrollo local](../../docs/desarrollo-local.md).

También se comprobó el arranque en `Development` sobre una base temporal separada. Se aplicó `InicialReservas`, se ejecutó el SQL de la guía y `GET /health` devolvió `200`. El viajero ficticio inició sesión, creó la solicitud `1` en estado `Pendiente` y pudo consultar el privado `1`.

```powershell
dotnet restore Tajamar.slnx
dotnet build Tajamar.slnx --no-restore
dotnet test Tajamar.slnx --no-build
```

## Criterios y pruebas

| Criterio | Prueba de integración ejecutada | Resultado |
|---|---|---|
| AC-01 | `CreaSolicitudPendienteYPrivadoParaSusDosParticipantesSinOcuparPlaza` | `201`, una pendiente y un privado accesible a sus dos participantes. La plaza sigue disponible. |
| AC-02 | `ConservaUnaSolaSolicitudActivaSiElViajeroRepiteLaPeticion`, `ImpideQueElConductorSoliciteEnSuPropioTrayecto`, `ImpideSolicitarConUnUsuarioInactivoAunqueConserveSuToken` | El doble envío consecutivo y el simultáneo dan `201` y `409` y guardan una sola solicitud activa. El conductor y el usuario inactivo reciben `403`. |
| AC-03 | `LasDosAceptacionesOcupanUnaPlazaCadaUnaYCompartenElGrupo` | Las plazas libres pasan de dos a una y luego a cero. Ambas aceptaciones usan el mismo grupo y añaden un viajero cada una. |
| AC-04 | `RechazarCierraLaEscrituraDelPrivadoYConservaSuHistorial` | La solicitud queda rechazada y la plaza sigue libre. Ambos participantes pueden leer el historial y reciben `409` al intentar escribir. |
| AC-05 | `RetirarDejaLaPlazaLibreEImpideResolverLaSolicitudMasTarde` | La solicitud queda retirada, el viajero queda fuera del grupo y la plaza sigue libre. Una aceptación posterior devuelve `409` con el estado vigente. |
| AC-06 | `UltimaPlazaCierraLasDemasSolicitudesYAvisaUnaVezACadaViajero`, `FalloAntesDelCommitRevierteLaUltimaPlazaYSusAvisos` | Dos conexiones compiten por una plaza. Quedan una aceptada, dos cerradas y dos avisos. Repetir ambas decisiones conserva el resultado. Un fallo antes del commit revierte la reserva, los cierres y los avisos. |
| AC-07 | `TrayectoLlenoSaleDeLaBusquedaYSuGrupoSigueActivo` | El viaje lleno desaparece de la búsqueda. El conductor y el ocupante conservan acceso y reciben los eventos de los mensajes del grupo. |
| AC-08 | `LaBajaDevuelveUnaPlazaYRevocaElGrupoEnLaConexionAbierta` | La baja y su reintento dejan una sola plaza libre. Vuelve el trayecto publicado y futuro. El antiguo ocupante pierde lectura, escritura y eventos del grupo con su conexión SignalR abierta. |
| AC-09 | `TrasLaBajaUnaNuevaSolicitudMantieneSeparadosAmbosPrivados` | Se crea una nueva pendiente con otro chat. El privado histórico queda en solo lectura y cada mensaje permanece en su conversación. |

[Pruebas de creación](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.cs) · [Pruebas de decisiones](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Decisiones.cs) · [Pruebas de aforo](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Aforo.cs) · [Pruebas de baja](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Baja.cs).

## AC-06 y AC-09 en la ejecución

AC-06 partió de tres solicitudes pendientes y una plaza libre. De los dos intentos de aceptación simultáneos, uno devolvió `200` y el otro `409`. Ambos reintentos devolvieron `409` con el estado guardado.

| Momento | Solicitudes | Plazas libres | Grupo | Avisos persistidos |
|---|---|---|---|---|
| Tras las dos aceptaciones | 1 Aceptada, 2 Cerrada, 3 Cerrada | 0 | ID 4 | 1 para solicitud 2 y destinatario 3. 2 para solicitud 3 y destinatario 5. |
| Tras repetir las dos aceptaciones | 1 Aceptada, 2 Cerrada, 3 Cerrada | 0 | ID 4 | Los mismos avisos 1 y 2 para los mismos destinatarios. |

En AC-09, el historial y los identificadores se comprobaron por HTTP y SQL Server.

| Solicitud | Estado | Privado | Historial |
|---|---|---|---|
| 2 | Cerrada | ID 2, solo lectura | «Mensaje original de la solicitud 2» |
| 3 | Pendiente | ID 4, abierto | «Mensaje de la nueva solicitud» |

Cada prueba prepara su propia base. En AC-06 puede ganar cualquiera de las dos aceptaciones en una nueva ejecución. El informe de prueba registra los valores observados en esa ejecución.

```powershell
dotnet test Tajamar.slnx --no-build --filter 'FullyQualifiedName~UltimaPlazaCierraLasDemasSolicitudesYAvisaUnaVezACadaViajero|FullyQualifiedName~TrasLaBajaUnaNuevaSolicitudMantieneSeparadosAmbosPrivados' --logger 'console;verbosity=detailed'
```

Las pruebas y los resultados quedan disponibles para la revisión humana del PR #2.
