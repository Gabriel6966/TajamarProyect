using Microsoft.AspNetCore.SignalR;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Acceso;

internal sealed class CuentaActivaHub(ConexionesAcceso conexiones) : IHubFilter
{
    public async Task OnConnectedAsync(HubLifetimeContext contexto, Func<HubLifetimeContext, Task> continuar)
    {
        var conexion = contexto.Context;
        if (UsuarioDe(conexion) is not { } usuario)
        {
            conexion.Abort();
            return;
        }

        // Si la baja se adelantó al registro, la consulta posterior detecta el estado inactivo.
        conexiones.Registrar(usuario.Id, conexion.ConnectionId, conexion.Abort);
        var admitida = false;
        try
        {
            if (!await EstaActivaAsync(contexto.ServiceProvider, conexion, usuario.Id))
            {
                conexion.Abort();
                return;
            }

            await continuar(contexto);
            admitida = true;
        }
        catch (OperationCanceledException) when (conexion.ConnectionAborted.IsCancellationRequested)
        {
        }
        finally
        {
            if (!admitida)
            {
                conexiones.Retirar(usuario.Id, conexion.ConnectionId);
            }
        }
    }

    public Task OnDisconnectedAsync(HubLifetimeContext contexto, Exception? error,
        Func<HubLifetimeContext, Exception?, Task> continuar)
    {
        if (UsuarioDe(contexto.Context) is { } usuario)
        {
            conexiones.Retirar(usuario.Id, contexto.Context.ConnectionId);
        }

        return continuar(contexto, error);
    }

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext contexto,
        Func<HubInvocationContext, ValueTask<object?>> continuar)
    {
        var conexion = contexto.Context;
        if (UsuarioDe(conexion) is not { } usuario ||
            !await EstaActivaAsync(contexto.ServiceProvider, conexion, usuario.Id))
        {
            conexion.Abort();
            throw new HubException("La cuenta ya no puede usar esta conexión.");
        }

        return await continuar(contexto);
    }

    private static Usuario? UsuarioDe(HubCallerContext conexion) =>
        conexion.User is { } principal ? Usuario.DesdeSesion(principal) : null;

    private static Task<bool> EstaActivaAsync(IServiceProvider servicios, HubCallerContext conexion, int usuarioId) =>
        Permisos.EstaActivoAsync(servicios.GetRequiredService<TajamarDbContext>(), usuarioId, conexion.ConnectionAborted);
}
