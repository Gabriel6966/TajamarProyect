using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Conversaciones;
using Tajamar.Web.Reservas;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tajamar")
    ?? throw new InvalidOperationException("Configura la conexión SQL Server en ConnectionStrings__Tajamar.");

builder.Services.AddDbContext<ReservasDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks();

if (builder.Environment.IsDevelopment())
{
    AccesoDesarrollo.Registrar(builder.Services);
}

var app = builder.Build();
app.MapHealthChecks("/health");

if (app.Environment.IsDevelopment())
{
    var api = app.MapGroup("/api");
    api.MapPost("/desarrollo/sesion", AccesoDesarrollo.IniciarSesionAsync);

    var piloto = api.MapGroup("").RequireAuthorization(AccesoDesarrollo.PoliticaUsuarioActivo);
    piloto.MapPost("/trayectos/{trayectoId:int}/solicitudes", SolicitudesEndpoints.CrearAsync);

    var solicitud = piloto.MapGroup("/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}");
    solicitud.MapPost("/aceptar", SolicitudesEndpoints.AceptarAsync);
    solicitud.MapPost("/rechazar", SolicitudesEndpoints.RechazarAsync);
    solicitud.MapPost("/retirar", SolicitudesEndpoints.RetirarAsync);

    var conversacion = piloto.MapGroup("/conversaciones/{conversacionId:int}");
    conversacion.MapGet("", ConversacionesEndpoints.ConsultarAsync);
    conversacion.MapPost("/mensajes", ConversacionesEndpoints.EnviarPrivadoAsync);
}

app.Run();

public partial class Program { }
