using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Conversaciones;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Notificaciones;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tajamar")
    ?? throw new InvalidOperationException("Configura la conexión SQL Server en ConnectionStrings__Tajamar.");

builder.Services.AddDbContext<TajamarDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks();
builder.Services.AddTelegram(builder.Configuration);

var accesoReal = AccesoReal.RegistrarSiConfigurado(builder.Services, builder.Configuration);
var pilotoLocal = !accesoReal && builder.Environment.IsDevelopment();

if (pilotoLocal)
{
    AccesoDesarrollo.Registrar(builder.Services);
    builder.Services.AddScoped<ActualizacionesReservas>();
    RutasServicio.Registrar(builder.Services, builder.Configuration);
}

if (accesoReal || pilotoLocal)
{
    builder.Services.AddSignalR();
}

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

if (pilotoLocal)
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
}

if (accesoReal || pilotoLocal)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

app.MapHealthChecks("/health");

if (accesoReal)
{
    AccesoEndpoints.Mapear(app);
}

if (pilotoLocal)
{
    var api = app.MapGroup("/api");
    api.MapPost("/desarrollo/sesion", AccesoDesarrollo.IniciarSesionAsync);

    var piloto = api.MapGroup("").RequireAuthorization(AccesoDesarrollo.PoliticaUsuarioActivo);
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
    solicitud.MapPost("/aceptar", SolicitudesEndpoints.AceptarAsync);
    solicitud.MapPost("/rechazar", SolicitudesEndpoints.RechazarAsync);
    solicitud.MapPost("/retirar", SolicitudesEndpoints.RetirarAsync);
    solicitud.MapPost("/cancelar", SolicitudesEndpoints.CancelarAsync);

    var conversacion = piloto.MapGroup("/conversaciones/{conversacionId:int}");
    conversacion.MapPost("/mensajes", ConversacionesEndpoints.EnviarAsync);
}

if (accesoReal || pilotoLocal)
{
    var consultas = app.MapGroup("/api").RequireAuthorization(Permisos.UsuarioActivo);
    consultas.MapGet("/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}", SolicitudesEndpoints.ConsultarAsync);
    consultas.MapGet("/conversaciones/{conversacionId:int}", ConversacionesEndpoints.ConsultarAsync);

    app.MapEventos();

    app.MapHub<ReservasHub>("/hubs/reservas", opciones => opciones.CloseOnAuthenticationExpiration = true)
        .RequireAuthorization(Permisos.UsuarioActivo);
}

app.Run();

public partial class Program { }
