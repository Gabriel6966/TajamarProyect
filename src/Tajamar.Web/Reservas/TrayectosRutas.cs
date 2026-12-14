namespace Tajamar.Web.Reservas;

// Rutas de coche compartido, comunes al acceso de desarrollo y al de Tajamar.
internal static class TrayectosRutas
{
    internal static void Mapear(RouteGroupBuilder api)
    {
        api.MapGet("/trayectos", TrayectosEndpoints.BuscarAsync);
        api.MapGet("/trayectos/{trayectoId:int}", TrayectosEndpoints.ConsultarAsync);
        api.MapPost("/trayectos", PublicacionEndpoints.CrearAsync);
        api.MapPost("/trayectos/{trayectoId:int}/cancelar", PublicacionEndpoints.CancelarAsync);
        api.MapPost("/trayectos/{trayectoId:int}/solicitudes", SolicitudesEndpoints.CrearAsync);
        api.MapPost(
            "/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}/paradas",
            ParadasEndpoints.ProponerAsync);
        api.MapPost("/trayectos/{trayectoId:int}/paradas/{paradaId:int}/aceptar", ParadasEndpoints.AceptarAsync);
        api.MapPost("/trayectos/{trayectoId:int}/paradas/{paradaId:int}/rechazar", ParadasEndpoints.RechazarAsync);

        var solicitud = api.MapGroup("/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}");
        solicitud.MapPost("/aceptar", SolicitudesEndpoints.AceptarAsync);
        solicitud.MapPost("/rechazar", SolicitudesEndpoints.RechazarAsync);
        solicitud.MapPost("/retirar", SolicitudesEndpoints.RetirarAsync);
        solicitud.MapPost("/cancelar", SolicitudesEndpoints.CancelarAsync);
    }
}
