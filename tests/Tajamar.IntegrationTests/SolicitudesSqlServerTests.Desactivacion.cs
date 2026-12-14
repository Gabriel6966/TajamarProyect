using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests
{
    [Fact]
    public async Task UnConductorInactivoDejaDeOfrecerPlazasYConservaLasSolicitudesExistentes()
    {
        const int eventoId = 19;
        int trayectoDeControlId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var trayecto = await db.Trayectos.SingleAsync();
            trayecto.Capacidad = 2;
            trayecto.EventoId = eventoId;
            var control = new Trayecto
            {
                ConductorId = terceroId,
                Capacidad = 1,
                Publicado = true,
                Salida = trayecto.Salida,
                EventoId = eventoId
            };
            db.Trayectos.Add(control);
            await db.SaveChangesAsync();
            trayectoDeControlId = control.Id;
        }

        var observadorId = await CrearViajeroActivoAsync("Observador de prueba");
        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var ocupante = await ClienteConSesionAsync(aplicacion, viajeroId);
        using var solicitante = await ClienteConSesionAsync(aplicacion, terceroId);
        using var observador = await ClienteConSesionAsync(aplicacion, observadorId);

        var aceptada = await SolicitarPlazaAsync(ocupante);
        var pendiente = await SolicitarPlazaAsync(solicitante);
        using var aceptar = await DecidirAsync(conductor, aceptada.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptar.StatusCode);
        var grupoId = Assert.IsType<int>((await LeerResolucionAsync(aceptar)).GrupoId);
        Assert.Contains(await BuscarTrayectosAsync(observador), t => t.Id == trayectoId && t.PlazasLibres == 1);

        await DesactivarConductorDePruebaAsync();

        foreach (var ruta in new[] { "/api/trayectos", $"/api/trayectos?eventoId={eventoId}" })
        {
            var buscados = await observador.GetFromJsonAsync<DetalleTrayecto[]>(ruta);
            Assert.Equal(trayectoDeControlId, Assert.Single(Assert.IsType<DetalleTrayecto[]>(buscados)).Id);
        }

        var rutaTrayecto = $"/api/trayectos/{trayectoId}";
        using var detallePublico = await observador.GetAsync(rutaTrayecto);
        using var nuevaSolicitud = await observador.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.NotFound, detallePublico.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, nuevaSolicitud.StatusCode);

        var detalleOcupante = Assert.IsType<DetalleTrayecto>(await ocupante.GetFromJsonAsync<DetalleTrayecto>(rutaTrayecto));
        Assert.Equal(new DetalleTrayecto(trayectoId, 1, grupoId), detalleOcupante);
        using var consultaPendiente = await solicitante.GetAsync($"{RutaSolicitudes}/{pendiente.SolicitudId}");
        Assert.Equal(HttpStatusCode.OK, consultaPendiente.StatusCode);
        Assert.Equal(nameof(EstadoSolicitud.Pendiente), (await LeerResolucionAsync(consultaPendiente)).Estado);

        await using var comprobacion = baseTemporal.AbrirContexto();
        var guardado = await comprobacion.Trayectos.SingleAsync(t => t.Id == trayectoId);
        Assert.True(guardado.Publicado);
        Assert.False(guardado.Cancelado);
        Assert.Equal(2, guardado.Capacidad);
        var solicitudes = await comprobacion.Solicitudes.Where(s => s.TrayectoId == trayectoId)
            .ToDictionaryAsync(s => s.Id, s => s.Estado);
        Assert.Equal(2, solicitudes.Count);
        Assert.Equal(EstadoSolicitud.Aceptada, solicitudes[aceptada.SolicitudId]);
        Assert.Equal(EstadoSolicitud.Pendiente, solicitudes[pendiente.SolicitudId]);
        var privados = await comprobacion.Conversaciones.Where(c => c.Solicitud != null && c.Solicitud.TrayectoId == trayectoId)
            .Select(c => c.Id).OrderBy(id => id).ToArrayAsync();
        Assert.Equal(new[] { aceptada.ConversacionId, pendiente.ConversacionId }.Order(), privados);
    }

    [Fact]
    public async Task LaBajaDelConductorSeOrdenaConUnaSolicitudQueYaComproboSuActividad()
    {
        var pausa = new PausaAntesDeConsultarSolicitudes();
        await using var aplicacion = CrearAplicacion(pausa);
        using var viajero = await ClienteConSesionAsync(aplicacion, viajeroId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var enCurso = viajero.PostAsync(RutaSolicitudes, content: null, cancellationToken: limite.Token);
        try
        {
            await pausa.AntesDeConsultar.WaitAsync(limite.Token);
            await using var db = baseTemporal.AbrirContexto();

            // La segunda conexión comprueba el bloqueo sin esperar ni alterar la base fuera de la prueba.
            var bloqueo = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                SET LOCK_TIMEOUT 0;
                UPDATE [UsuariosPrueba] SET [Activo] = 0 WHERE [Id] = {conductorId};
                """, limite.Token));
            Assert.Equal(1222, bloqueo.Number);
        }
        finally
        {
            pausa.Reanudar();
        }

        using var primera = await enCurso;
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);

        await DesactivarConductorDePruebaAsync();
        using var posterior = await tercero.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.NotFound, posterior.StatusCode);
        await using var comprobacion = baseTemporal.AbrirContexto();
        var guardada = await comprobacion.Solicitudes.SingleAsync();
        Assert.Equal(viajeroId, guardada.ViajeroId);
        Assert.Equal(EstadoSolicitud.Pendiente, guardada.Estado);
    }

    private async Task DesactivarConductorDePruebaAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var filas = await db.UsuariosPrueba.Where(u => u.Id == conductorId)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(u => u.Activo, false));
        Assert.Equal(1, filas);
    }

    private sealed class PausaAntesDeConsultarSolicitudes : DbCommandInterceptor
    {
        private readonly TaskCompletionSource alConsultar = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource continuar = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task AntesDeConsultar => alConsultar.Task;

        internal void Reanudar() => continuar.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            // Pausa en la comprobación de una solicitud activa, tras bloquear las cuentas del trayecto.
            if (command.Transaction is not null &&
                command.CommandText.Contains("EXISTS (", StringComparison.Ordinal) &&
                command.CommandText.Contains("FROM [Solicitudes]", StringComparison.Ordinal))
            {
                alConsultar.TrySetResult();
                await continuar.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }
}
