using System.Data;
using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Acceso;

internal sealed class ConexionesAcceso(IHubContext<ReservasHub> hub, ILogger<ConexionesAcceso> logger)
{
    private static readonly TimeSpan PlazoAviso = TimeSpan.FromSeconds(2);
    private readonly Lock acceso = new();
    private readonly Dictionary<int, Dictionary<string, Action>> porUsuario = new();

    internal void Registrar(int usuarioId, string conexionId, Action cerrar)
    {
        lock (acceso)
        {
            if (!porUsuario.TryGetValue(usuarioId, out var conexiones))
            {
                conexiones = new(StringComparer.Ordinal);
                porUsuario.Add(usuarioId, conexiones);
            }

            conexiones.TryAdd(conexionId, cerrar);
        }
    }

    internal void Retirar(int usuarioId, string conexionId)
    {
        lock (acceso)
        {
            if (porUsuario.TryGetValue(usuarioId, out var conexiones) &&
                conexiones.Remove(conexionId) && conexiones.Count == 0)
            {
                porUsuario.Remove(usuarioId);
            }
        }
    }

    internal async Task AvisarYCerrarAsync(int usuarioId, string? motivoPublico)
    {
        Dictionary<string, Action>? conexiones;
        lock (acceso)
        {
            porUsuario.Remove(usuarioId, out conexiones);
        }

        if (conexiones is null)
        {
            return;
        }

        try
        {
            using var plazo = new CancellationTokenSource(PlazoAviso);
            var aviso = new AvisoCuentaDesactivada("Tu cuenta se ha desactivado",
                string.IsNullOrWhiteSpace(motivoPublico) ? null : motivoPublico.Trim());
            // Entregar al transporte no confirma que la página haya recibido el aviso.
            var entregas = conexiones.Keys.Select(async conexionId =>
                await hub.Clients.Client(conexionId).InvokeAsync<bool>("CuentaDesactivada", aviso, plazo.Token));
            await Task.WhenAll(entregas).WaitAsync(plazo.Token);
        }
        catch (Exception)
        {
            logger.LogWarning("No se pudo completar el aviso de cuenta desactivada antes de cerrar las conexiones.");
        }
        finally
        {
            foreach (var cerrar in conexiones.Values)
            {
                try
                {
                    cerrar();
                }
                catch (Exception)
                {
                    logger.LogWarning("No se pudo cerrar una conexión de la cuenta desactivada.");
                }
            }
        }
    }

    internal async Task AvisarConductoresDeReservasAsync(TajamarDbContext db, IReadOnlyList<AvisoCierre> avisos)
    {
        if (avisos.Count == 0)
        {
            return;
        }

        try
        {
            using var plazo = new CancellationTokenSource(PlazoAviso);
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, plazo.Token);
            var destinatarios = avisos.ToDictionary(a => a.Id, a => a.DestinatarioId);
            var ids = destinatarios.Keys.ToArray();
            var entregables = db.AvisosCierre.Where(a => ids.Contains(a.Id) &&
                db.UsuariosPrueba.Any(u => u.Id == a.DestinatarioId && u.Activo));
            var consultas = await AvisosEndpoints.Proyectar(db, entregables).ToListAsync(plazo.Token);
            await Task.WhenAll(consultas.Select(aviso => hub.Clients.User(
                destinatarios[aviso.Id].ToString(CultureInfo.InvariantCulture))
                .SendAsync("ReservaAfectadaPorDesactivacion", aviso, plazo.Token)));
        }
        catch (Exception)
        {
            logger.LogWarning("No se pudo enviar en tiempo real el aviso de baja al conductor.");
        }
    }

    private sealed record AvisoCuentaDesactivada(string Mensaje,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MotivoPublico);
}
