using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Eventos;

public static class RecordatoriosEvento
{
    public static readonly TimeSpan Antelacion = TimeSpan.FromHours(24);

    // Un recordatorio por persona para los eventos que empiezan en las próximas 24 horas.
    public static async Task CrearAsync(
        TajamarDbContext db, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var limite = ahora + Antelacion;
        var eventos = await db.Eventos.AsNoTracking()
            .Where(e => !e.Cancelado && !e.Finalizado && e.FechaHora > ahora && e.FechaHora <= limite)
            .Select(e => new { e.Id, e.FechaHora })
            .ToListAsync(cancellationToken);

        foreach (var evento in eventos)
        {
            // Solo cuentan los recordatorios de esta fecha: si el evento se aplaza, se vuelve a avisar.
            var desde = evento.FechaHora - Antelacion;
            var destinatarios = await db.Asistencias
                .Where(a => a.EventoId == evento.Id && !db.AvisosEvento.Any(v =>
                    v.EventoId == a.EventoId && v.DestinatarioId == a.UsuarioId &&
                    v.Tipo == TipoAvisoEvento.Recordatorio && v.CreadoEn >= desde))
                .Select(a => a.UsuarioId)
                .ToListAsync(cancellationToken);

            db.AvisosEvento.AddRange(destinatarios.Select(id => new AvisoEvento
            {
                EventoId = evento.Id,
                DestinatarioId = id,
                Tipo = TipoAvisoEvento.Recordatorio,
                CreadoEn = ahora
            }));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
