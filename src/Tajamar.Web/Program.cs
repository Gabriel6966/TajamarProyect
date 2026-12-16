using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Asistente;
using Tajamar.Web.Conversaciones;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Notificaciones;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tajamar")
    ?? throw new InvalidOperationException("Configura la conexión SQL Server en ConnectionStrings__Tajamar.");

builder.Services.AddDbContext<TajamarDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks();
builder.Services.AddTelegram(builder.Configuration);

const string rutaHubReservas = "/hubs/reservas";
const string rutaHubHackatones = "/hubs/hackatones";

var accesoReal = AccesoReal.RegistrarSiConfigurado(builder.Services, builder.Configuration);
var pilotoLocal = !accesoReal && builder.Environment.IsDevelopment();

if (pilotoLocal)
{
    AccesoDesarrollo.Registrar(builder.Services);
}

if (accesoReal || pilotoLocal)
{
    RutasServicio.Registrar(builder.Services, builder.Configuration);
    AsistenteEndpoints.Registrar(builder.Services, builder.Configuration);
    builder.Services.AddDataProtection();
    builder.Services.AddScoped<RegistroBloqueos>();
    builder.Services.AddSingleton<ConexionesAcceso>();
    builder.Services.AddScoped<ActualizacionesReservas>();
    builder.Services.AddHostedService<CaducidadSolicitudesTrabajo>();
    builder.Services.AddScoped<ActualizacionesHackatones>();
    builder.Services.AddSignalR()
        .AddHubOptions<ReservasHub>(opciones => opciones.AddFilter<CuentaActivaHub>())
        .AddHubOptions<HackatonesHub>(opciones => opciones.AddFilter<CuentaActivaHub>());
}

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = contexto =>
    {
        var extension = Path.GetExtension(contexto.File.Name);
        if (extension.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".css", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".js", StringComparison.OrdinalIgnoreCase))
        {
            contexto.Context.Response.Headers.CacheControl = "no-cache, must-revalidate";
        }
    }
});

if (pilotoLocal)
{
    app.Use(async (context, next) =>
    {
        if ((context.Request.Path.StartsWithSegments(rutaHubReservas) ||
             context.Request.Path.StartsWithSegments(rutaHubHackatones)) &&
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
else if (accesoReal)
{
    app.Use(async (context, next) =>
    {
        if ((context.Request.Path.StartsWithSegments(rutaHubReservas) ||
             context.Request.Path.StartsWithSegments(rutaHubHackatones)) &&
            context.Request.Headers.TryGetValue("Origin", out var origen))
        {
            // El navegador envía Origin al abrir un WebSocket con la cookie.
            var servidor = $"{context.Request.Scheme}://{context.Request.Host}";
            if (origen.Count != 1 || !Uri.TryCreate(origen[0], UriKind.Absolute, out var origenCliente) ||
                !Uri.TryCreate(servidor, UriKind.Absolute, out var origenServidor) || origenCliente != origenServidor)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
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
    PanelModeracionEndpoints.Mapear(app);
}

if (pilotoLocal)
{
    var api = app.MapGroup("/api");
    api.MapPost("/desarrollo/sesion", AccesoDesarrollo.IniciarSesionAsync);
    api.MapGet("/conversaciones", (HttpContext http) =>
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { Modo = "piloto" });
    });

    var piloto = api.MapGroup("").RequireAuthorization(AccesoDesarrollo.PoliticaUsuarioActivo);
    TrayectosRutas.Mapear(piloto);

    var conversacion = piloto.MapGroup("/conversaciones/{conversacionId:int}");
    conversacion.MapPost("/mensajes", ConversacionesEndpoints.EnviarAsync);
}

if (accesoReal || pilotoLocal)
{
    var consultas = app.MapGroup("/api").RequireAuthorization(Permisos.UsuarioActivo);
    consultas.MapGet("/avisos/cierres", AvisosEndpoints.ConsultarCierresAsync);
    consultas.MapearIncorporaciones(accesoReal);
    ModeracionEndpoints.MapearDenuncias(consultas, accesoReal);
    BloqueosEndpoints.MapearBloqueos(consultas, accesoReal);
    consultas.MapGet("/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}", SolicitudesEndpoints.ConsultarAsync);
    var chat = consultas.MapGroup("/conversaciones");
    chat.MapGet("/{conversacionId:int}", ConversacionesEndpoints.ConsultarAsync);
    if (accesoReal)
    {
        chat.AddEndpointFilter((contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return siguiente(contexto);
        });
        chat.MapGet("", ConversacionesEndpoints.ListarAsync);
        chat.MapPost("/{conversacionId:int}/mensajes", ConversacionesEndpoints.EnviarAsync)
            .AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);

        // Coche compartido con la cuenta de Tajamar: la cookie exige CSRF en cada cambio.
        var trayectos = consultas.MapGroup("");
        trayectos.AddEndpointFilter((contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return HttpMethods.IsGet(contexto.HttpContext.Request.Method)
                ? siguiente(contexto)
                : AccesoEndpoints.ExigirCsrfAsync(contexto, siguiente);
        });
        TrayectosRutas.Mapear(trayectos);
    }

    app.MapEventos();
    app.MapHackatones();
    app.MapAsistente();

    app.MapHub<ReservasHub>(rutaHubReservas, opciones => opciones.CloseOnAuthenticationExpiration = true)
        .RequireAuthorization(Permisos.UsuarioActivo);
    app.MapHub<HackatonesHub>(rutaHubHackatones, opciones => opciones.CloseOnAuthenticationExpiration = true)
        .RequireAuthorization(Permisos.UsuarioActivo);
}

app.Run();

public partial class Program { }
