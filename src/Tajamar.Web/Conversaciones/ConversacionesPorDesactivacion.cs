using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Conversaciones;

internal static class ConversacionesPorDesactivacion
{
    // Quien cancela conserva los bloqueos de los trayectos y pasa solo las reservas cambiadas en esa operación.
    internal static async Task AplicarCancelacionesAsync(TajamarDbContext db, int viajeroId,
        IReadOnlyCollection<int> solicitudesCanceladasPorBaja, CancellationToken cancellationToken)
    {
        if (solicitudesCanceladasPorBaja.Count == 0)
        {
            return;
        }

        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Los cambios de chat requieren la transacción de la desactivación.");
        }

        var canceladas = db.Solicitudes.Where(s => s.ViajeroId == viajeroId && s.Estado == EstadoSolicitud.Cancelada &&
            solicitudesCanceladasPorBaja.Contains(s.Id));
        var gruposAfectados = db.Conversaciones.Where(c =>
            canceladas.Any(s => s.TrayectoId == c.TrayectoId));
        await db.MiembrosConversacion
            .Where(m => m.UsuarioId == viajeroId && gruposAfectados.Any(c => c.Id == m.ConversacionId))
            .ExecuteDeleteAsync(cancellationToken);
        await db.Conversaciones
            .Where(c => !c.EscrituraCerrada && canceladas.Any(s => s.Id == c.SolicitudId))
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(c => c.EscrituraCerrada, true), cancellationToken);
    }
}
