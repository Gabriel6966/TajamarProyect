using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Moderacion;

internal static class ReglasBloqueo
{
    internal static async Task<bool> BloquearCuentasAsync(TajamarDbContext db, int actorId, IEnumerable<int> otrosUsuarios,
        CancellationToken cancellationToken)
    {
        // La baja también toma las cuentas en orden de ID después del trayecto.
        var actorActivo = false;
        foreach (var id in otrosUsuarios.Append(actorId).Distinct().Order())
        {
            var activo = await Permisos.BloquearCuentaActivaAsync(db, id, cancellationToken);
            if (id == actorId)
            {
                actorActivo = activo;
            }
        }

        return actorActivo;
    }

    internal static async Task<bool> HayBloqueoAsync(RegistroBloqueos registro, int usuarioId, int otroId,
        CancellationToken cancellationToken) =>
        (await registro.EntreAsync(usuarioId, [otroId], cancellationToken)).Length > 0;

    internal static async Task<IResult?> ComprobarParadaPendienteAsync(RegistroBloqueos registro, TajamarDbContext db,
        int actorId, int otroId, CancellationToken cancellationToken)
    {
        if (!await BloquearCuentasAsync(db, actorId, [otroId], cancellationToken))
        {
            return Results.Forbid();
        }

        return await HayBloqueoAsync(registro, actorId, otroId, cancellationToken)
            ? InteraccionNoDisponible()
            : null;
    }

    internal static async Task<int[]> BloquearCuentasDelTrayectoAsync(TajamarDbContext db, Trayecto trayecto,
        int viajeroId, CancellationToken cancellationToken)
    {
        var ocupantes = await db.ReservasConfirmadas.Where(s => s.TrayectoId == trayecto.Id && s.ViajeroId != viajeroId)
            .Select(s => s.ViajeroId).ToArrayAsync(cancellationToken);
        await BloquearCuentasAsync(db, viajeroId, ocupantes.Append(trayecto.ConductorId), cancellationToken);
        return ocupantes;
    }

    internal static async Task<bool> ComprobarSolicitudAsync(HttpContext http, RegistroBloqueos registro,
        Trayecto trayecto, int viajeroId, int[] ocupantes, string? aviso, CancellationToken cancellationToken)
    {
        var bloqueos = await registro.EntreAsync(viajeroId, [.. ocupantes, trayecto.ConductorId], cancellationToken);
        if (HayBloqueoConConductor(bloqueos, trayecto.ConductorId))
        {
            return false;
        }

        var propios = bloqueos.Where(b => b.BloqueadorId == viajeroId).ToArray();
        return propios.Length == 0 || await ConfirmarAvisoAsync(http, registro, viajeroId, trayecto.Id,
            propios, aviso, cancellationToken);
    }

    internal static async Task<int[]?> PrepararAceptacionAsync(RegistroBloqueos registro, Trayecto trayecto,
        int viajeroId, int[] ocupantes, CancellationToken cancellationToken)
    {
        var bloqueos = await registro.EntreAsync(viajeroId, [.. ocupantes, trayecto.ConductorId], cancellationToken);
        if (HayBloqueoConConductor(bloqueos, trayecto.ConductorId))
        {
            return null;
        }

        var propios = bloqueos.Where(b => b.BloqueadorId == viajeroId).Select(b => b.Id).ToArray();
        if (propios.Length > 0 &&
            (await registro.ConsentidosAsync(trayecto.Id, propios, cancellationToken)).Length != propios.Length)
        {
            return null;
        }

        return bloqueos.Where(b => b.BloqueadoId == viajeroId).Select(b => b.BloqueadorId).Distinct().ToArray();
    }

    private static bool HayBloqueoConConductor(BloqueoUsuario[] bloqueos, int conductorId) =>
        bloqueos.Any(b => b.BloqueadorId == conductorId || b.BloqueadoId == conductorId);

    internal static async Task<BloqueoUsuario[]> CoincidenciasPropiasAsync(RegistroBloqueos registro,
        TajamarDbContext db, int usuarioId, int trayectoId, bool solicitudPendiente, CancellationToken cancellationToken)
    {
        var ocupantes = await db.ReservasConfirmadas.Where(s => s.TrayectoId == trayectoId && s.ViajeroId != usuarioId)
            .Select(s => s.ViajeroId).ToArrayAsync(cancellationToken);
        if (ocupantes.Length == 0)
        {
            return [];
        }

        var bloqueos = await registro.EntreAsync(usuarioId, ocupantes, cancellationToken);
        var propios = bloqueos.Where(b => b.BloqueadorId == usuarioId).ToArray();
        if (!solicitudPendiente || propios.Length == 0)
        {
            return propios;
        }

        var consentidos = await registro.ConsentidosAsync(trayectoId, propios.Select(b => b.Id).ToArray(), cancellationToken);
        return propios.Where(b => !consentidos.Contains(b.Id)).ToArray();
    }

    internal static string EmitirAviso(HttpContext http, int usuarioId, int trayectoId, BloqueoUsuario[] coincidencias) =>
        Protector(http).Protect(ContenidoAviso(usuarioId, trayectoId, coincidencias));

    internal static async Task<bool> ConfirmarAvisoAsync(HttpContext http, RegistroBloqueos registro,
        int usuarioId, int trayectoId, BloqueoUsuario[] coincidencias, string? aviso, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(aviso))
        {
            return false;
        }

        try
        {
            if (Protector(http).Unprotect(aviso) != ContenidoAviso(usuarioId, trayectoId, coincidencias))
            {
                return false;
            }
        }
        catch (CryptographicException)
        {
            return false;
        }

        await registro.ConsentirAsync(trayectoId, coincidencias.Select(b => b.Id).ToArray(), cancellationToken);
        return true;
    }

    private static IDataProtector Protector(HttpContext http) =>
        http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector("Tajamar.AvisoBloqueosTrayecto.v1");

    private static string ContenidoAviso(int usuarioId, int trayectoId, BloqueoUsuario[] coincidencias) =>
        $"{usuarioId}:{trayectoId}:{string.Join(',', coincidencias.Select(b => b.Id).Order())}";

    internal static IResult InteraccionNoDisponible() =>
        Results.Conflict(new { Mensaje = "Esta interacción no está disponible." });
}
