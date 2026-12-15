# T014 · Verificación del bloque 002

La rama `codex/002-t014-verificacion` conserva la evidencia previa sobre `d5b34dc3543b9d2feb077ef58a5189ed51f7378c` y la comprobación integrada sobre `220b7896ed141bf697e840d66df855bb7c32a94d`. El PR #42 aprobó y fusionó la verificación técnica de ese alcance en `dev`. [PR #42](https://github.com/Gabriel6966/TajamarProyect/pull/42) · [Ejecución integrada](#verificación-integrada-tras-t013) · [Criterios de la 002](spec.md#criterios-de-aceptación) · [Tareas de la 002](tasks.md).

## Verificación independiente previa a T013

- Compilación con .NET SDK `10.0.102`, **0 avisos y 0 errores**. EF Core `10.0.15` confirmó que el modelo coincide con el snapshot.
- **222 de 222 pruebas superadas**, 0 fallos y 0 omitidas. La suite se ejecutó en serie en una instancia LocalDB separada y usó bases `TajamarTests_*` aisladas por caso. Los clientes de prueba simularon Tajamar y los transportes externos que ejercita la suite. Tras la ejecución quedaron cero bases de prueba y se eliminó la instancia.
- Las pruebas de migración incluyeron el acceso y el rol de sesión de T012, las denuncias, los bloqueos, Push y el chat de equipo. La aplicación del esquema completo se probó en las bases temporales. [Guía de desarrollo local](../../docs/desarrollo-local.md).

### Comandos de compilación, EF y suite

Ejecutar en una terminal nueva de PowerShell desde una copia aislada, con el SDK y los paquetes ya en caché.

```powershell
$instanciaT014 = 'TajamarT014_' + [Guid]::NewGuid().ToString('N')
$paquetesT014 = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'
SqlLocalDB.exe create $instanciaT014
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear la instancia temporal de T014.' }
try {
    SqlLocalDB.exe start $instanciaT014
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo iniciar la instancia temporal de T014.' }
    $env:TAJAMAR_TEST_SQLSERVER = "Server=(localdb)\$instanciaT014;Database=master;Integrated Security=true;TrustServerCertificate=true"
    $env:ConnectionStrings__Tajamar = $env:TAJAMAR_TEST_SQLSERVER
    $env:HTTP_PROXY = 'http://127.0.0.1:1'
    $env:HTTPS_PROXY = 'http://127.0.0.1:1'
    $env:ALL_PROXY = 'http://127.0.0.1:1'
    $env:NO_PROXY = 'localhost,127.0.0.1,[::1]'
    dotnet build Tajamar.slnx --nologo "-p:RestoreSources=$paquetesT014" -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }
    dotnet tool restore --ignore-failed-sources --add-source $paquetesT014
    if ($LASTEXITCODE -ne 0) { throw 'Falló la restauración de la herramienta EF.' }
    dotnet ef migrations has-pending-model-changes --project src/Tajamar.Web --context TajamarDbContext --no-build
    if ($LASTEXITCODE -ne 0) { throw 'El modelo no coincide con el snapshot o EF no pudo comprobarlo.' }
    dotnet test Tajamar.slnx --no-build --no-restore --nologo -- RunConfiguration.MaxCpuCount=1 xUnit.ParallelizeTestCollections=false
    if ($LASTEXITCODE -ne 0) { throw 'Falló la suite de T014.' }
}
finally {
    SqlLocalDB.exe stop $instanciaT014
    SqlLocalDB.exe delete $instanciaT014
}
```

## Evidencia por criterio de la 002

| Criterio | Comprobado en `d5b34dc` | Evidencia previa o pendiente |
| --- | --- | --- |
| AC-01 · Identidad | Reservas y chat usan al mismo actor de la sesión. Las peticiones anónimas se rechazan y el identificador de otra persona en el cuerpo no cambia el actor ni las filas persistidas. [Acceso común](../../tests/Tajamar.IntegrationTests/AccesoTests.cs) · [Acceso real](../../tests/Tajamar.IntegrationTests/AccesoRealTests.cs). | |
| AC-02 · Cuenta activa | Acceso permitido a la cuenta activa y denegado a la inactiva. La sesión anterior queda sin acceso tras la baja, también si estaba autorizada como Administrador. Se comprueban lecturas, escrituras y revocación SQL. [Acceso común](../../tests/Tajamar.IntegrationTests/AccesoTests.cs) · [Acceso real](../../tests/Tajamar.IntegrationTests/AccesoRealTests.cs). | |
| AC-03 · Roles y recursos | Alumno y Profesor conservan sus acciones ordinarias autorizadas. Las rutas administrativas admiten al Administrador activo y rechazan anónimo (`401`), Alumno, Profesor, rol desconocido y administrador inactivo (`403` para identidades autenticadas sin permiso). El rol administrativo no otorga titularidad de reservas ni membresía de chats. [Acceso común](../../tests/Tajamar.IntegrationTests/AccesoTests.cs) · [Administración](../../tests/Tajamar.IntegrationTests/AdminDenunciasTests.cs). | La asignación administrativa de Tajamar tiene evidencia manual previa de T012. [Resultados de T012](tasks.md#comprobaciones-de-t012). |
| AC-04 · Desarrollo | La sesión local funciona con los datos del piloto desde loopback en `Development`. La ruta no está disponible en `Production`, fuera de loopback o con el acceso real habilitado. [Acceso común](../../tests/Tajamar.IntegrationTests/AccesoTests.cs) · [Acceso real](../../tests/Tajamar.IntegrationTests/AccesoRealTests.cs). | |
| AC-05 · Acceso real | Con Tajamar simulado, se verificaron el vínculo estable, HTTPS y CSRF, rechazos sin crear sesión, sustitución al volver a iniciar, caducidad SQL y rechazo tras salir en HTTP y SignalR. [Acceso real](../../tests/Tajamar.IntegrationTests/AccesoRealTests.cs). | La comprobación previa con cuenta autorizada está en T005. El proveedor real queda fuera de esta ejecución. [Resultados de T005](tasks.md#comprobaciones-de-t005). |
| AC-06 · Inicio y salida en pantalla | Chrome comprobó el inicio por teclado, el mensaje común para credenciales incorrectas y cuenta inactiva, el error de servicio, la apertura de la portada y la salida desde su cabecera. La ruta protegida pasó de `401` a `200` al entrar y volvió a `401` al salir. | En esa base la especificación aún mencionaba Angular. La interfaz comprobada usaba HTML, CSS y JavaScript nativos, según el acuerdo vigente. La evidencia de este recorrido queda asociada a esa ejecución. [Resultados previos de T006](tasks.md#comprobaciones-de-t006). |
| AC-07 · Baja y conexiones | Se revocan las sesiones y se cierran las conexiones afectadas. Las peticiones y la reconexión quedan denegadas. Se comprueban la carrera con un inicio, la reversión y el cierre aunque falle el aviso. [Desactivación](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.cs). | La cobertura de corte de conexiones corresponde a una instancia. [Resultados de T007](tasks.md#comprobaciones-de-t007). |
| AC-08 · Viajes y plazas | Se ocultan las ofertas del conductor inactivo y se impiden nuevas solicitudes. Se verifican las transiciones y el aforo antes de la salida, la conservación de solicitudes desde la hora de salida, el aviso privado y su variante genérica. [Baja del conductor](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Desactivacion.cs) · [Baja del viajero](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.BajaDeCuenta.cs) · [Nombre en el aviso](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.cs). | |
| AC-09 · Chats y baja | Se excluye a la cuenta inactiva de nuevas entregas durante el cierre, y se comprueba la denegación de lectura y escritura. D03 retira solo al viajero del grupo afectado, mantiene el privado en solo lectura para el conductor y conserva mensajes, membresías ajenas y los demás chats. Reactivar la cuenta no restituye su entrada en ese grupo. [Pruebas de conversaciones ante la baja](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.Conversaciones.cs). | Un evento encolado antes de confirmar la baja puede seguir en tránsito. [Verificación previa de T009](verificacion-t009.md). |
| AC-10 · Denuncias | Se denuncia un mensaje ajeno de una conversación autorizada, incluso en solo lectura. Se validan categoría, comentario y CSRF. Dos envíos concurrentes de la misma denuncia producen `201` y `409` con una sola fila pendiente. Se verifican privacidad y conservación del historial. [Pruebas de denuncias](../../tests/Tajamar.IntegrationTests/ModeracionTests.cs) · [Migración de denuncias](../../tests/Tajamar.IntegrationTests/ModeracionMigracionTests.cs). | La ejecución integrada confirmó en el chat la denuncia de un mensaje ajeno en solo lectura y el rechazo de la repetición. [Resultados de T010](tasks.md#comprobaciones-de-t010) · [Ejecución integrada](#verificación-integrada-tras-t013). |
| AC-11 · Bloqueos | Se comprueban la idempotencia, restricciones a interacciones directas, conservación de permisos del historial, ocultación unilateral, confirmación y decisión del conductor. El aviso de incorporación solo sale tras aceptar y se limita a sus destinatarios; la prueba con transporte Push simulado conserva la plaza aunque falle la entrega. [Bloqueos](../../tests/Tajamar.IntegrationTests/BloqueosTests.cs) · [Push de bloqueos](../../tests/Tajamar.IntegrationTests/BloqueosTests.Push.cs). | El recorrido previo del chat y la evidencia de Push con Chrome se registraron en T011. [Resultados de T011](tasks.md#comprobaciones-de-t011) · [Ampliación de avisos](tasks.md#ampliación-de-avisos-de-t011). |
| AC-12 · Administración | Se volvió a probar la API de T012. Los roles sin permiso no consultan ni cambian denuncias; los administradores activos paginan pendientes, ven solo el mensaje denunciado y resuelven con CSRF. Reconsultar el detalle devuelve el estado persistido, incluso tras dos resoluciones simultáneas. [Pruebas administrativas](../../tests/Tajamar.IntegrationTests/AdminDenunciasTests.cs) · [Contrato de T012](administracion-t012.md#contrato-de-administración). | La ejecución integrada verificó acceso por rol, resolución desde el panel, recarga y revocación del acceso tras salir. Las acciones de usuarios y eventos requieren acuerdo en D05. [Ejecución integrada](#verificación-integrada-tras-t013). |

### Pantalla de acceso en Chrome

Se arrancó la aplicación ASP.NET de esta base por HTTPS local, con un perfil desechable de Chrome, el transporte de Tajamar sustituido por un proveedor ficticio y una segunda instancia LocalDB separada. A 360 píxeles se recorrieron los controles con Tab, comprobando el foco visible, y se activó Entrar con Enter. Credenciales incorrectas y cuenta inactiva respondieron `401` con el mismo mensaje. Una caída del proveedor devolvió `503` y mostró el aviso de servicio. Un inicio válido devolvió `204` y abrió la portada, que cargó sus datos con la sesión iniciada.

A 1280 píxeles se activó con Enter el enlace Salir de la portada. El cierre devolvió `204`, volvió al login, bloqueó la consulta protegida y redirigió de nuevo al login al intentar abrir la portada sin sesión. Se comprobó que `localStorage` y `sessionStorage` seguían vacíos. Se eliminaron la base, la instancia y el perfil temporales. [Formulario de acceso](../../src/Tajamar.Web/wwwroot/login.html) · [Cierre de sesión en la cabecera](../../src/Tajamar.Web/wwwroot/js/sesion.js).

## Regresión de la 001

La suite incluye los 32 casos de `SolicitudesSqlServerTests`, los 5 de `ConversacionesTests` y los 2 de `TrayectosSqlServerTests`. Estas clases reúnen los recorridos del piloto y las ampliaciones de reservas y baja. Se verificó la creación de la solicitud y el privado, el doble envío, el aforo y grupo comunes, el rechazo y la retirada, la carrera por la última plaza, los avisos, la visibilidad de un trayecto lleno, la liberación de plaza y la solicitud nueva con historial independiente. [Revisión humana de la 001](../001-reserva-plaza/checklists/revision-humana.md) · [Concurrencia y aforo](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Aforo.cs) · [Nueva solicitud](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.Baja.cs).

## Verificación integrada tras T013

T013 se fusionó en `dev` en `8f6f6ee3be49bd2fd491cd13ba07fb7bc35b7f74`. La comprobación se hizo sobre `220b7896ed141bf697e840d66df855bb7c32a94d`, que también contiene la actualización del chat y del acceso real a coche compartido. Se comprobó que la fusión de T013 es ancestro de la base probada. [PR #40](https://github.com/Gabriel6966/TajamarProyect/pull/40) · [PR #41](https://github.com/Gabriel6966/TajamarProyect/pull/41).

Se repitieron los [comandos de compilación, EF y suite](#comandos-de-compilación-ef-y-suite) con otra instancia LocalDB aislada. La compilación terminó con **0 avisos y 0 errores**. EF Core `10.0.15` confirmó que el modelo coincide con el snapshot. Pasaron **225 de 225 pruebas** en serie, con 0 fallos y 0 omitidas. La corrida incluye las regresiones de la 001. Al terminar se verificó que quedaban cero bases de la suite y se eliminó su instancia.

### Recorrido integrado en Chrome

Se ejecutó Chrome `158.0.8127.109` en un perfil temporal por HTTPS de loopback, con Kestrel, una segunda instancia LocalDB nueva y Tajamar simulado en el servidor. El navegador se limitó a loopback. Este recorrido verifica lectura y denuncia del chat por HTTP. La suite cubre SignalR. El arnés temporal inició el servidor con el código de la base indicada y migró la base aislada antes de preparar el chat de solo lectura y los dos mensajes de prueba.

| Paso | Resultado comprobado |
| --- | --- |
| Alumno entra y denuncia en el chat | Inicio de sesión `204` y apertura del chat `200`. El alumno vio su mensaje y uno ajeno en el chat de solo lectura. El botón Denunciar estaba disponible en el ajeno. La denuncia con categoría Otro y comentario devolvió `201` y la vista confirmó **Pendiente**. Repetirla devolvió `409` y el aviso de duplicado. |
| Acceso directo sin permiso | Invitado recibió `401` y alumno `403` al abrir el panel, consultar lista y detalle e intentar resolver la denuncia. Las respuestas de API llegaron sin contenido administrativo. |
| Administrador revisa y resuelve | La navegación desde Inicio abrió el panel `200` y mostró la denuncia pendiente. Su detalle devolvió `200` y presentó como texto el mensaje y el comentario. Resolver devolvió `200` con **Resuelta**. |
| Recarga y persistencia | Al recargar, la consulta del detalle por ID devolvió `200` con **Resuelta**. SQL confirmó una sola denuncia con el mensaje, denunciante, categoría y comentario esperados, además de los dos mensajes originales intactos. |
| Cierre y revocación | Otro contexto temporal usó una copia de la misma sesión ficticia y obtuvo `200` antes de salir. Salir devolvió `204`. El panel, la lista, el detalle y la resolución devolvieron `401` con esa sesión anterior y desde el navegador que salió. SQL confirmó que se eliminó la sesión administrativa. |

Para la ejecución de Chrome se compiló un arnés desechable con la referencia al proyecto de TajaCar y los paquetes en caché. Los siguientes son los comandos usados con las rutas del arnés, Node y Chrome en la terminal de prueba.

```powershell
dotnet build "$arnesT014/ArnesT014.csproj" --nologo --no-dependencies "-p:RestoreSources=$paquetesT014" -p:NuGetAudit=false
node --check "$arnesT014/recorrido.mjs"
dotnet "$arnesT014/bin/Debug/net10.0/ArnesT014.dll" "$PWD/src/Tajamar.Web" "$arnesT014/recorrido.mjs" $nodeT014 $chromeT014
```

El arnés usó una conexión integrada a `master` de la instancia temporal de Chrome. Aplicó las migraciones a su base nueva y comprobó los estados mediante la interfaz, las respuestas HTTP y una consulta a SQL. Se verificaron cero bases de Chrome residuales y se eliminaron la instancia, el arnés y el perfil temporal.

## Regresión de la navegación Admin y las denuncias

Comprobación del 15 de diciembre de 2026 sobre `a94fc0ab5e04dfc3e35544f5b39e41d0fce59cad`, la base de `dev` que integra los PR #47 y #48. Se exportó el árbol exacto del commit con `git archive` a una copia limpia, separada de los cambios en Markdown de `docs/002-cierre`. [PR #47](https://github.com/Gabriel6966/TajamarProyect/pull/47) · [PR #48](https://github.com/Gabriel6966/TajamarProyect/pull/48).

Se repitieron los [comandos de compilación, EF y suite](#comandos-de-compilación-ef-y-suite) en esa copia. La compilación terminó con **0 avisos y 0 errores** y EF Core confirmó la concordancia del modelo con el snapshot. Pasaron **228 de 228 pruebas** en serie con LocalDB temporal, sin fallos ni casos omitidos. El arnés de navegador aplicó las **18 migraciones** a una segunda base nueva y comprobó que quedaban cero pendientes.

| Paso en Chrome | Resultado comprobado |
| --- | --- |
| Alumno inicia sesión y abre el chat | Inicio `204`. El botón Denunciar estaba disponible en el mensaje ajeno del chat de solo lectura y el alta devolvió `201`. La vista confirmó el estado **Pendiente**. |
| Alumno intenta usar Admin | El enlace estuvo oculto a 1280 y 390 píxeles. Acceder por URL directa a `/admin.html` y consultar la cola de la API devolvieron `403`. La consulta denegada no devolvió datos de administración. |
| Administrador abre Admin desde el menú | Inicio `204`. Admin estuvo visible en escritorio y en el menú móvil. Al tocar el enlace del menú a 390 píxeles, `/admin.html` devolvió `200`. |
| Administrador consulta y resuelve | La consulta mostró el mensaje denunciado como texto y su comentario. La resolución devolvió `200` y la denuncia pasó a **Resuelta**. Tras recargar, el detalle por ID devolvió `200` y confirmó **Resuelta**. SQL confirmó una sola denuncia resuelta y el historial de mensajes conservado. |
| Administrador sale y se reutiliza la sesión anterior | Salir devolvió `204`. La misma sesión rechazó después la consulta de la cola y la apertura del panel con `401`. SQL confirmó que se eliminó la sesión administrativa. |

Se usó Chrome `158.0.8127.109`, HTTPS local con Kestrel y Tajamar simulado, con datos ficticios. El modo móvil emuló un área de 390 píxeles y la interacción táctil. Un dispositivo físico queda fuera de esta evidencia. El chat se comprobó por HTTP con el navegador limitado a loopback. La suite contiene las pruebas de SignalR. Se eliminaron la copia de prueba, el arnés y las dos instancias LocalDB. La ejecución histórica de 225 pruebas de T014 conserva su propia base en la sección anterior.

## Cierre técnico y acuerdos pendientes

El PR #42 recibió aprobación y se fusionó en `dev` en `467ccae524e6d99b7137911ae11d5b0a388d000d`. Esa revisión cierra T014 para el alcance técnico comprobado en `220b789` con Tajamar simulado. Los ensayos posteriores se identifican con su propio SHA. [PR #42](https://github.com/Gabriel6966/TajamarProyect/pull/42).

El enlace Admin se integró después mediante el PR #47, que incorporó el #48. La navegación se describe en el acuerdo de frontend. Para cualquier prueba, distinguir el ancho móvil en Chrome de un dispositivo físico. [Acuerdo de frontend](../../docs/acuerdos/frontend.md#páginas-y-sesión) · [PR #47](https://github.com/Gabriel6966/TajamarProyect/pull/47) · [PR #48](https://github.com/Gabriel6966/TajamarProyect/pull/48).

El alcance del panel comprende la cola, el detalle y la resolución de denuncias de mensajes. Las acciones administrativas sobre usuarios y eventos y el listado global de resueltas requieren un acuerdo. El cierre documental del bloque sigue sujeto a revisión. Una nueva prueba con cuenta real requiere acordar aparte el entorno autorizado y registrar solo estados y resultados. [Decisión D05](spec.md#decisiones-de-diseño).
