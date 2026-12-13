using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Hackatones;

// Descripción, resultados, galería y enlaces.
internal static class HackatonesEndpoints
{
    internal static void MapHackatones(this IEndpointRouteBuilder app)
    {
        var hackatones = app.MapGroup("/api/hackatones").RequireAuthorization(Permisos.UsuarioActivo);
        hackatones.MapGet("/{hackatonId:int}", ConsultarAsync);
        hackatones.MapGet("/{hackatonId:int}/equipos", EquiposEndpoints.ListarAsync);
        hackatones.MapPost("/{hackatonId:int}/equipos", EquiposEndpoints.CrearAsync);
        hackatones.MapPost("/{hackatonId:int}/equipos/{equipoId:int}/baja", EquiposEndpoints.AbandonarAsync);
        hackatones.MapGet("/{hackatonId:int}/resultados", ResultadosEndpoints.ConsultarAsync);
        hackatones.MapPost("/{hackatonId:int}/resultados", ResultadosEndpoints.PublicarAsync);

        var solicitudes = hackatones.MapGroup("/{hackatonId:int}/equipos/{equipoId:int}/solicitudes");
        solicitudes.MapPost("", SolicitudesEquipoEndpoints.CrearAsync);
        solicitudes.MapPost("/{solicitudId:int}/aceptar", SolicitudesEquipoEndpoints.AceptarAsync);
        solicitudes.MapPost("/{solicitudId:int}/rechazar", SolicitudesEquipoEndpoints.RechazarAsync);
        solicitudes.MapPost("/{solicitudId:int}/retirar", SolicitudesEquipoEndpoints.RetirarAsync);
    }

    // Devuelve el hackatón con su ficha de evento vinculada, sus reglas, las plazas
    // globales libres y la lista de equipos con sus vacantes y habilidades buscadas.
    private static async Task<IResult> ConsultarAsync(
        int hackatonId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var hackaton = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => new
            {
                h.Id,
                h.EventoId,
                h.OrganizadorId,
                h.Descripcion,
                h.MinMiembrosEquipo,
                h.MaxMiembrosEquipo,
                h.AforoTotalParticipantes,
                h.FechaLimiteInscripcion,
                h.Estado
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        var ficha = await db.Eventos
            .Where(e => e.Id == hackaton.EventoId)
            .Select(e => new FichaVinculada(e.Id, e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton))
            .SingleAsync(cancellationToken);

        var ocupadas = await db.MiembrosEquipo.CountAsync(
            m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
        var equipos = await EquiposEndpoints.ProyectarAsync(
            db, db.Equipos.Where(e => e.HackatonId == hackatonId), cancellationToken);
        var resultados = await ResultadosEndpoints.ProyectarAsync(db, hackatonId, cancellationToken);

        return Results.Ok(new HackatonDetalle(
            hackaton.Id, hackaton.EventoId, hackaton.OrganizadorId, hackaton.Descripcion,
            hackaton.MinMiembrosEquipo, hackaton.MaxMiembrosEquipo, hackaton.AforoTotalParticipantes,
            hackaton.AforoTotalParticipantes is { } aforo ? aforo - ocupadas : null,
            hackaton.FechaLimiteInscripcion, hackaton.Estado.ToString(), ficha, equipos, resultados));
    }
}

// Ficha de evento vinculada al hackatón: la fecha y el lugar viven en el evento base.
internal sealed record FichaVinculada(
    int Id, string Nombre, string Direccion, DateTimeOffset FechaHora, string? Web, bool EsHackaton);

// Detalle consultable del hackatón: reglas, plazas globales libres, equipos, ficha vinculada y
// la clasificación final una vez publicada.
internal sealed record HackatonDetalle(
    int Id, int EventoId, int OrganizadorId, string? Descripcion, int MinMiembrosEquipo, int MaxMiembrosEquipo,
    int? AforoTotalParticipantes, int? PlazasLibres, DateTimeOffset FechaLimiteInscripcion, string Estado,
    FichaVinculada Ficha, IReadOnlyList<EquipoVista> Equipos, IReadOnlyList<ResultadoVista> Resultados);
