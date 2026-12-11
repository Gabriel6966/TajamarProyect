# Revisión humana: Interfaz y flujos de la plataforma Tajamar (006)

El revisor debe ser otra persona distinta del autor del PR. No marcar una casilla por una prueba prevista; registrar el comando o recorrido ejecutado y su resultado real.

## Primera revisión · Especificación y plan

- [ ] Las once pantallas Stitch están trazadas a una página y los requisitos de 006 son comprobables.
- [ ] Se revisaron las decisiones de movilidad incorporadas en `research.md` y `specs/005-coche-compartido/spec.md`.
- [ ] Los contratos faltantes de 003/004 quedan como prerrequisito de implementación y no se inventan transiciones de estado.
- [ ] El alcance de administración se limita a denuncias; la autenticación real de Tajamar queda aplazada.
- [ ] Plan, tareas y checkpoints cubren todos los requisitos sin tareas huérfanas ni APIs prematuras.
- [ ] Se aprueba el uso de recursos locales/fallbacks para sustituir dependencias CDN de las exportaciones.

## Segunda revisión · Implementación y evidencia

- [ ] `dotnet build` y las pruebas de integración pasan contra SQL Server; se mantienen AC-01 a AC-09.
- [ ] Se prueban login/autorización, publicación y asistencia a eventos, equipos y denuncias con más de una identidad.
- [ ] Se prueban Aceptar/Rechazar/Retirar y el vencimiento individual de 24 horas; un mensaje grupal no modifica reservas ajenas.
- [ ] La API y las pantallas no exponen direcciones particulares ni historiales a terceros.
- [ ] Las once páginas y todos sus enlaces funcionan; se revisan estados de carga, vacío y error.
- [ ] Se revisan teclado, foco, etiquetas y ventanas de 360 px y 1280 px.
- [ ] No se incluyen credenciales de muestra, secretos, éxitos simulados ni autorización basada en roles de cliente.
- [ ] `tasks.md` y esta lista distinguen lo ejecutado de lo pendiente; el PR propone integrar en `dev`.
