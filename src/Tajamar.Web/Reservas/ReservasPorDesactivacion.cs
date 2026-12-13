using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

internal static class ReservasPorDesactivacion
{
    internal static IQueryable<ReservaAfectada> Elegibles(TajamarDbContext db, int viajeroId, DateTimeOffset ahora) =>
        from solicitud in db.Solicitudes
        join trayecto in db.Trayectos on solicitud.TrayectoId equals trayecto.Id
        where solicitud.ViajeroId == viajeroId && trayecto.Salida > ahora && !trayecto.Cancelado &&
            (solicitud.Estado == EstadoSolicitud.Pendiente || solicitud.Estado == EstadoSolicitud.Aceptada)
        select new ReservaAfectada(solicitud.Id, trayecto.Id, trayecto.ConductorId, solicitud.Estado);

    internal static async Task<CambiosReservas> AplicarAsync(TajamarDbContext db,
        IReadOnlyCollection<ReservaAfectada> reservas, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        if (reservas.Count == 0)
        {
            return new CambiosReservas([], []);
        }

        var retiradas = reservas.Where(s => s.Estado == EstadoSolicitud.Pendiente).Select(s => s.SolicitudId).ToArray();
        var canceladas = reservas.Where(s => s.Estado == EstadoSolicitud.Aceptada).Select(s => s.SolicitudId).ToArray();
        if (retiradas.Length > 0)
        {
            await db.Solicitudes.Where(s => retiradas.Contains(s.Id))
                .ExecuteUpdateAsync(c => c.SetProperty(s => s.Estado, EstadoSolicitud.Retirada), cancellationToken);
        }
        if (canceladas.Length > 0)
        {
            await db.Solicitudes.Where(s => canceladas.Contains(s.Id))
                .ExecuteUpdateAsync(c => c.SetProperty(s => s.Estado, EstadoSolicitud.Cancelada), cancellationToken);
        }

        var avisos = reservas.Select(reserva => new AvisoCierre
        {
            SolicitudId = reserva.SolicitudId,
            DestinatarioId = reserva.ConductorId,
            CreadoEn = ahora
        }).ToArray();
        db.AvisosCierre.AddRange(avisos);
        await db.SaveChangesAsync(cancellationToken);
        return new CambiosReservas(avisos, canceladas);
    }

    internal sealed record CambiosReservas(IReadOnlyList<AvisoCierre> Avisos, IReadOnlyList<int> SolicitudesCanceladas);
    internal sealed record ReservaAfectada(int SolicitudId, int TrayectoId, int ConductorId, EstadoSolicitud Estado);
}
