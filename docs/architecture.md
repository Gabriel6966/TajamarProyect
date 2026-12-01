# Arquitectura de Tajamar

Esta propuesta acompaña al PR de diseño del piloto. El [README](../README.md) recoge el alcance del producto y la [especificación de la reserva](../specs/001-reserva-plaza/spec.md) define los resultados que debe observar una persona.

## Una aplicación y una base de datos

Proponemos un monolito modular de ASP.NET Core sobre .NET 10, con EF Core y SQL Server. Un único despliegue permite al equipo entregar un recorrido completo. Las reglas se reparten por funcionalidad. Acceso identifica al usuario activo, eventos y hackatones gestionan la asistencia y los equipos, movilidad decide las plazas y comunicaciones entrega mensajes y avisos.

## Quién decide sobre la última plaza

Movilidad comprueba la identidad del conductor, vuelve a leer la disponibilidad y confirma la aceptación en SQL Server. La misma transacción protege la plaza, el estado de las solicitudes y el acceso al chat que dependa de esa reserva. Al agotarse las plazas, las conversaciones privadas de las solicitudes cerradas conservan su historial y pasan a solo lectura. El grupo del viaje sigue reuniendo al conductor y los ocupantes.

La aplicación consulta el estado confirmado para autorizar lecturas y envíos, también en conexiones abiertas. SignalR comunica los cambios después del commit. Al reconectar, el cliente recupera desde el servidor las plazas, el estado y los permisos vigentes. El [plan de la funcionalidad](../specs/001-reserva-plaza/plan.md) describe cómo probarlo con dos conexiones reales a SQL Server.

## Datos de Tajamar e integraciones

Las cuatro tablas heredadas de roles, cursos, usuarios y matrículas mantienen sus identificadores manuales. Las entidades nuevas tienen claves `IDENTITY`. Para el piloto usaremos identidades ficticias y una base de desarrollo. Corresponde a Tajamar explicar la validación de credenciales antes de diseñar cambios en las cuentas reales.

Leaflet y OpenStreetMap mostrarán rutas y puntos de recogida autorizados. OpenRouteService calculará los recorridos. PWA y push, Telegram y el asistente de Claude pertenecen a los flujos que los necesitan. El primer ejercicio puede demostrar la reserva, los permisos y el aviso de cierre con datos locales.
