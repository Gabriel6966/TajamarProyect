# Revisión humana de hackatones y equipos (004)

El revisor del diseño contrasta la primera sección con [`spec.md`](../spec.md) y [`plan.md`](../plan.md). Quien revise la implementación comprueba la segunda sección con evidencia real ejecutada en el PR hacia `dev`.

## Primera sección · Acuerdo sobre el comportamiento

- [ ] **Decisiones D-01 a D-06.** Confirmar entrada por solicitud y aceptación del capitán (`D-01`), rango propio por hackatón (`D-02`), unicidad de equipo activo por usuario y hackatón con cierre automático de otras solicitudes al ser aceptado (`D-03`), habilidades libres normalizadas (`D-04`), publicación exclusiva del organizador (`D-05`) y transferencia de capitanía al miembro activo más antiguo o disolución si queda vacío (`D-06`).
- [ ] **AC-01 y AC-02.** ¿Queda claro cómo se vincula el hackatón a un único evento base (`EsHackaton = 1`), quién puede crear su ficha, cómo se crea un equipo con capitán (1 plaza ocupada) y el rechazo a usuarios inactivos, ya inscritos, fuera de plazo, sin aforo o con evento cancelado/finalizado?
- [ ] **AC-03 a AC-05.** ¿Se distingue el envío idempotente de solicitudes de la aceptación/rechazo por el capitán y la retirada por el solicitante sin consumir plazas antes de aceptar?
- [ ] **AC-06.** Con 1 última plaza libre y 3 solicitudes pendientes, al aceptar dos a la vez en SQL Server (`UPDLOCK`), ¿solo una prospera, el equipo pasa a `Completo`, las demás solicitudes pendientes del equipo y del ganador en el hackatón pasan a `Cerrada`, se persisten avisos únicos y se notifica por SignalR tras el commit?
- [ ] **AC-07 y AC-08.** ¿La baja libera 1 plaza, devuelve el equipo a `Abierto` para que reaparezca en el filtro por habilidades y conserva el historial? ¿El filtro excluye equipos completos o de hackatones/eventos cerrados?
- [ ] **AC-09.** ¿Solo el organizador publica la clasificación final, el hackatón pasa a `Finalizado` y toda modificación posterior recibe `409`?

## Segunda sección · Comprobación del resultado

- Comprobar que `dotnet restore`, `dotnet build --no-restore` y `dotnet test --no-build` pasan al 100 % contra SQL Server (incluidas todas las pruebas de `HackatonesTests` y la reproducción individual de concurrencia `AC-06`).
- Verificar que `dotnet ef migrations has-pending-model-changes --project src/Tajamar.Web --context TajamarDbContext` no detecta cambios pendientes en el modelo.
- Confirmar en `evento.html` y `hackaton.html` el flujo completo: crear un evento `EsHackaton`, abrir la ficha de hackatón (`POST /api/eventos/{id}/hackaton`), crear equipo, solicitar unión, aceptar/rechazar como capitán, retirar/abandonar, filtrar por habilidad y publicar resultados como organizador.
- Comprobar en `scripts/datos-demo.sql` que los hackatones de ejemplo se cargan de forma idempotente y son navegables desde el calendario y `/hackaton.html`.
