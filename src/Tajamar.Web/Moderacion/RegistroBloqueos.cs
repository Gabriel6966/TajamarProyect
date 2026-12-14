using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Moderacion;

internal readonly record struct BloqueoUsuario(int Id, int BloqueadorId, int BloqueadoId);

// Las escrituras comparten las transacciones y los bloqueos de cuentas de sus llamadores.
internal sealed class RegistroBloqueos(TajamarDbContext db)
{
    internal async Task GuardarAsync(int bloqueadorId, int bloqueadoId, CancellationToken cancellationToken)
    {
        if (await db.BloqueosUsuarios.AnyAsync(b => b.BloqueadorId == bloqueadorId && b.BloqueadoId == bloqueadoId,
                cancellationToken))
        {
            return;
        }

        db.BloqueosUsuarios.Add(new Bloqueo
        {
            BloqueadorId = bloqueadorId, BloqueadoId = bloqueadoId, CreadoEn = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    internal Task QuitarAsync(int bloqueadorId, int bloqueadoId, CancellationToken cancellationToken) =>
        db.BloqueosUsuarios.Where(b => b.BloqueadorId == bloqueadorId && b.BloqueadoId == bloqueadoId)
            .ExecuteDeleteAsync(cancellationToken);

    internal Task<int[]> ListarPropiosAsync(int usuarioId, CancellationToken cancellationToken) =>
        db.BloqueosUsuarios.Where(b => b.BloqueadorId == usuarioId).Select(b => b.BloqueadoId)
            .ToArrayAsync(cancellationToken);

    internal Task<BloqueoUsuario[]> EntreAsync(int usuarioId, int[] otrosUsuarios, CancellationToken cancellationToken) =>
        db.BloqueosUsuarios.Where(b =>
                (b.BloqueadorId == usuarioId && otrosUsuarios.Contains(b.BloqueadoId)) ||
                (b.BloqueadoId == usuarioId && otrosUsuarios.Contains(b.BloqueadorId)))
            .Select(b => new BloqueoUsuario(b.Id, b.BloqueadorId, b.BloqueadoId))
            .ToArrayAsync(cancellationToken);

    internal async Task OcultarAsync(int usuarioId, int conversacionId, CancellationToken cancellationToken)
    {
        if (await db.ConversacionesOcultas.AnyAsync(c => c.UsuarioId == usuarioId && c.ConversacionId == conversacionId,
                cancellationToken))
        {
            return;
        }

        db.ConversacionesOcultas.Add(new ConversacionOculta
        {
            UsuarioId = usuarioId, ConversacionId = conversacionId, CreadaEn = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    internal Task<int[]> OcultasAsync(int usuarioId, CancellationToken cancellationToken) =>
        db.ConversacionesOcultas.Where(c => c.UsuarioId == usuarioId).Select(c => c.ConversacionId)
            .ToArrayAsync(cancellationToken);

    internal Task<int[]> ConsentidosAsync(int trayectoId, int[] bloqueoIds, CancellationToken cancellationToken) =>
        db.ConsentimientosBloqueoTrayecto.Where(c => c.TrayectoId == trayectoId && bloqueoIds.Contains(c.BloqueoId))
            .Select(c => c.BloqueoId).ToArrayAsync(cancellationToken);

    internal async Task ConsentirAsync(int trayectoId, int[] bloqueoIds, CancellationToken cancellationToken)
    {
        var consentidos = await ConsentidosAsync(trayectoId, bloqueoIds, cancellationToken);
        var concedidoEn = DateTimeOffset.UtcNow;
        foreach (var bloqueoId in bloqueoIds.Except(consentidos))
        {
            db.ConsentimientosBloqueoTrayecto.Add(new ConsentimientoBloqueoTrayecto
            {
                BloqueoId = bloqueoId, TrayectoId = trayectoId, ConcedidoEn = concedidoEn
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
