-- Datos de ejemplo para la demostración. Son eventos inventados.
-- Se puede ejecutar varias veces: no duplica y vuelve a poner las fechas a partir de hoy.
--   sqlcmd -S "(localdb)\MSSQLLocalDB" -d TajamarDesarrollo -I -b -f 65001 -i scripts\datos-demo.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @hoy date = CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'Romance Standard Time' AS date);
DECLARE @creador int = (SELECT TOP (1) Id FROM UsuariosPrueba WHERE Nombre = N'Organización (demo)');

-- Cuenta inactiva: solo sirve para figurar como creadora de los ejemplos.
IF @creador IS NULL
BEGIN
    INSERT INTO UsuariosPrueba (Nombre, Activo) VALUES (N'Organización (demo)', 0);
    SET @creador = SCOPE_IDENTITY();
END;

DECLARE @demo TABLE (
    Dias int, Minutos int, Nombre nvarchar(200), Direccion nvarchar(300), Web nvarchar(500), EsHackaton bit);

INSERT INTO @demo VALUES
    (-7, 1080, N'Charla: primeros pasos con Git', N'Centro Tajamar, Madrid', N'https://example.com/charla-git', 0),
    (1, 1080, N'Charla: accesibilidad web en la práctica', N'Centro Tajamar, Madrid', N'https://example.com/accesibilidad', 0),
    (4, 1110, N'Taller de APIs con .NET', N'Centro Tajamar, Madrid', N'https://example.com/taller-apis', 0),
    (6, 600, N'Hackatón Tajamar: movilidad sostenible', N'Centro Tajamar, Madrid', NULL, 1),
    (12, 1140, N'Meetup externo: datos en la sanidad', N'Centro de Madrid', N'https://example.com/datos-sanidad', 0),
    (20, 570, N'Jornada externa de empleo tecnológico', N'Centro de Madrid', N'https://example.com/empleo-tech', 0),
    (27, 540, N'Hackatón externo: IA con impacto social', N'Centro de Madrid', N'https://example.com/hackaton-ia', 1);

MERGE Eventos AS e
USING (
    SELECT Nombre, Direccion, Web, EsHackaton,
        DATEADD(minute, Minutos, CAST(DATEADD(day, Dias, @hoy) AS datetime2))
            AT TIME ZONE 'Romance Standard Time' AS FechaHora
    FROM @demo
) AS d
ON e.CreadorId = @creador AND e.Nombre = d.Nombre
WHEN MATCHED THEN
    UPDATE SET FechaHora = d.FechaHora, Cancelado = 0, Finalizado = 0
WHEN NOT MATCHED THEN
    INSERT (CreadorId, Nombre, Direccion, FechaHora, Web, EsHackaton, Finalizado, Cancelado)
    VALUES (@creador, d.Nombre, d.Direccion, d.FechaHora, d.Web, d.EsHackaton, 0, 0);

MERGE Hackatones AS h
USING (
    SELECT e.Id AS EventoId,
        DATEADD(day, -1, e.FechaHora) AS FechaLimiteInscripcion,
        CASE e.Nombre
            WHEN N'Hackatón Tajamar: movilidad sostenible'
                THEN N'Reto por equipos para mejorar la movilidad al campus y el coche compartido.'
            ELSE N'Edición abierta enfocada en soluciones de IA con impacto social.'
        END AS Descripcion
    FROM Eventos AS e
    WHERE e.CreadorId = @creador AND e.EsHackaton = 1
) AS d
ON h.EventoId = d.EventoId
WHEN MATCHED THEN
    UPDATE SET FechaLimiteInscripcion = d.FechaLimiteInscripcion, Estado = 1
WHEN NOT MATCHED THEN
    INSERT (EventoId, OrganizadorId, Descripcion, MinMiembrosEquipo, MaxMiembrosEquipo,
            AforoTotalParticipantes, FechaLimiteInscripcion, Estado)
    VALUES (d.EventoId, @creador, d.Descripcion, 2, 5, 40, d.FechaLimiteInscripcion, 1);

COMMIT;
PRINT N'Datos de ejemplo cargados.';
