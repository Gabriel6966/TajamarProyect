using System.Data;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

// Una solicitud pendiente vence a las 24 horas de enviarse. Aceptarla o rechazarla detiene su plazo.
public static class CaducidadSolicitudes
{
    public static readonly TimeSpan Plazo = TimeSpan.FromHours(24);

    public static bool HaCaducado(Solicitud solicitud, DateTimeOffset ahora) =>
        solicitud.Estado == EstadoSolicitud.Pendiente && solicitud.CreadaEn + Plazo <= ahora;

    // Cierra las pendientes vencidas, bloquea su chat privado y deja un aviso para el viajero.
    public static async Task<IReadOnlyList<AvisoCierre>> CaducarAsync(
        TajamarDbContext db, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var limite = ahora - Plazo;
        var vencidas = await db.Solicitudes
            .Where(s => s.Estado == EstadoSolicitud.Pendiente && s.CreadaEn <= limite)
            .Select(s => new { s.Id, s.TrayectoId })
            .ToListAsync(cancellationToken);

        var avisos = new List<AvisoCierre>();
        foreach (var vencida in vencidas)
        {
            db.ChangeTracker.Clear();
            // Mismo orden de bloqueo que al aceptar o rechazar, para que no se pisen.
            await using var transaccion = await db.Database.BeginTransactionAsync(
                IsolationLevel.RepeatableRead, cancellationToken);
            if (await db.BloquearTrayectoAsync(vencida.TrayectoId, cancellationToken) is null)
            {
                continue;
            }

            var solicitud = await db.Solicitudes.SingleOrDefaultAsync(
                s => s.Id == vencida.Id && s.Estado == EstadoSolicitud.Pendiente && s.CreadaEn <= limite,
                cancellationToken);
            if (solicitud is null)
            {
                continue;
            }

            solicitud.Estado = EstadoSolicitud.Cerrada;
            await db.Conversaciones.Where(c => c.SolicitudId == solicitud.Id).ExecuteUpdateAsync(
                cambios => cambios.SetProperty(c => c.EscrituraCerrada, true), cancellationToken);
            var aviso = new AvisoCierre { SolicitudId = solicitud.Id, DestinatarioId = solicitud.ViajeroId };
            db.AvisosCierre.Add(aviso);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            avisos.Add(aviso);
        }

        return avisos;
    }
}
