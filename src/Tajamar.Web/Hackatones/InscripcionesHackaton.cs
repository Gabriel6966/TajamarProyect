using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Hackatones;

// Reglas compartidas de inscripción de un hackatón: estado abierto, plazo de inscripción vigente,
// evento vinculado ni finalizado ni cancelado y aforo global de participantes. Las usan la creación
// de equipos y las solicitudes de unión para que las mismas condiciones no se puedan eludir.
internal static class InscripcionesHackaton
{
    // El hackatón admite inscripciones ahora mismo.
    internal static Task<bool> EstanAbiertasAsync(
        TajamarDbContext db, int hackatonId, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        return db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => h.Estado == EstadoHackaton.Abierto &&
                h.FechaLimiteInscripcion > ahora &&
                db.Eventos.Any(e => e.Id == h.EventoId && !e.Finalizado && !e.Cancelado))
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Quedan plazas globales en el aforo del hackatón; cierto si no define aforo total.
    internal static async Task<bool> HayAforoDisponibleAsync(
        TajamarDbContext db, int hackatonId, CancellationToken cancellationToken)
    {
        var aforo = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => h.AforoTotalParticipantes)
            .SingleAsync(cancellationToken);
        if (aforo is not { } limite)
        {
            return true;
        }

        var ocupadas = await db.MiembrosEquipo.CountAsync(
            m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
        return ocupadas < limite;
    }
}
