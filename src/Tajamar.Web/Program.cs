using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Conversaciones;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tajamar")
    ?? throw new InvalidOperationException("Configura la conexión SQL Server en ConnectionStrings__Tajamar.");

builder.Services.AddDbContext<TajamarDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks();

if (builder.Environment.IsDevelopment())
{
    AccesoDesarrollo.Registrar(builder.Services);
    builder.Services.AddSignalR();
    builder.Services.AddScoped<ActualizacionesReservas>();
    RutasServicio.Registrar(builder.Services, builder.Configuration);
}

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/hubs/reservas") &&
            !context.Request.Headers.ContainsKey("Authorization") &&
            context.Request.Query.TryGetValue("access_token", out var tokens) &&
            tokens.Count == 1 &&
            !string.IsNullOrWhiteSpace(tokens[0]))
        {
            context.Request.Headers["Authorization"] = $"Bearer {tokens[0]}";
        }

        await next(context);
    });
    app.UseAuthentication();
    app.UseAuthorization();
}

app.MapHealthChecks("/health");

if (app.Environment.IsDevelopment())
{
    var api = app.MapGroup("/api");
    api.MapPost("/desarrollo/sesion", AccesoDesarrollo.IniciarSesionAsync);

    var piloto = api.MapGroup("").RequireAuthorization(AccesoDesarrollo.PoliticaUsuarioActivo);
    piloto.MapGet("/acceso/sesion", AccesoDesarrollo.ConsultarSesionActualAsync);
    piloto.MapGet("/trayectos", TrayectosEndpoints.BuscarAsync);
    piloto.MapGet("/trayectos/{trayectoId:int}", TrayectosEndpoints.ConsultarAsync);
    piloto.MapPost("/trayectos", PublicacionEndpoints.CrearAsync);
    piloto.MapPost("/trayectos/{trayectoId:int}/cancelar", PublicacionEndpoints.CancelarAsync);
    piloto.MapGet("/avisos/cierres", AvisosEndpoints.ConsultarCierresAsync);
    piloto.MapPost("/trayectos/{trayectoId:int}/solicitudes", SolicitudesEndpoints.CrearAsync);
    piloto.MapPost(
        "/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}/paradas",
        ParadasEndpoints.ProponerAsync);
    piloto.MapPost(
        "/trayectos/{trayectoId:int}/paradas/{paradaId:int}/aceptar",
        ParadasEndpoints.AceptarAsync);
    piloto.MapPost(
        "/trayectos/{trayectoId:int}/paradas/{paradaId:int}/rechazar",
        ParadasEndpoints.RechazarAsync);

    var solicitud = piloto.MapGroup("/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}");
    solicitud.MapGet("", SolicitudesEndpoints.ConsultarAsync);
    solicitud.MapPost("/aceptar", SolicitudesEndpoints.AceptarAsync);
    solicitud.MapPost("/rechazar", SolicitudesEndpoints.RechazarAsync);
    solicitud.MapPost("/retirar", SolicitudesEndpoints.RetirarAsync);
    solicitud.MapPost("/cancelar", SolicitudesEndpoints.CancelarAsync);

    var conversacion = piloto.MapGroup("/conversaciones/{conversacionId:int}");
    conversacion.MapGet("", ConversacionesEndpoints.ConsultarAsync);
    conversacion.MapPost("/mensajes", ConversacionesEndpoints.EnviarAsync);

    app.MapHub<ReservasHub>("/hubs/reservas", opciones => opciones.CloseOnAuthenticationExpiration = true)
        .RequireAuthorization(AccesoDesarrollo.PoliticaUsuarioActivo);
}

app.Run();

public partial class Program { }
