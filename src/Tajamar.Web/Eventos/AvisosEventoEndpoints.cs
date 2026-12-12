using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Eventos;

internal static class AvisosEventoEndpoints
{
    // Deja un aviso a cada asistente y a cada conductor que lleva gente al evento, salvo a quien lo creó. No guarda: lo hace quien llama,
    // para que el cambio y sus avisos se graben juntos.
    internal static async Task AvisarAsync(
        TajamarDbContext db, Evento evento, TipoAvisoEvento tipo, CancellationToken cancellationToken)
    {
        var asistentes = await db.Asistencias
            .Where(a => a.EventoId == evento.Id)
            .Select(a => a.UsuarioId)
            .ToListAsync(cancellationToken);
        var conductores = await db.Trayectos
            .Where(t => t.EventoId == evento.Id && t.Publicado && !t.Cancelado)
            .Select(t => t.ConductorId)
            .ToListAsync(cancellationToken);

        // Quien asiste y además conduce recibe un solo aviso.
        var destinatarios = asistentes.Union(conductores).Where(id => id != evento.CreadorId);

        db.AvisosEvento.AddRange(destinatarios.Select(id =>
            new AvisoEvento { EventoId = evento.Id, DestinatarioId = id, Tipo = tipo }));
    }

    // Los últimos avisos de la persona que pregunta.
    internal static async Task<IResult> ListarAsync(
        HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var avisos = await (
            from aviso in db.AvisosEvento.AsNoTracking()
            join evento in db.Eventos on aviso.EventoId equals evento.Id
            where aviso.DestinatarioId == usuarioId
            orderby aviso.Id descending
            select new { aviso.Id, aviso.EventoId, evento.Nombre, evento.FechaHora, aviso.Tipo, aviso.CreadoEn })
            .Take(20)
            .ToListAsync(cancellationToken);

        return Results.Ok(avisos.Select(a => new ConsultaAviso(
            a.Id, a.EventoId, a.Nombre, a.FechaHora, a.Tipo.ToString(), a.CreadoEn)));
    }

    private sealed record ConsultaAviso(
        int Id, int EventoId, string Nombre, DateTimeOffset FechaHora, string Tipo, DateTimeOffset CreadoEn);
}
