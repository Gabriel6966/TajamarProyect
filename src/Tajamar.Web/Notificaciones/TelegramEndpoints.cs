using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Notificaciones;

internal static class TelegramEndpoints
{
    internal static void AddTelegram(this IServiceCollection servicios, IConfiguration configuracion)
    {
        var opciones = new TelegramOpciones(configuracion["Telegram:Token"], configuracion["Telegram:Bot"]);
        servicios.AddSingleton(opciones);
        // Sin registros de HttpClient, para que el token no aparezca en la consola.
        servicios.AddHttpClient<TelegramServicio>().RemoveAllLoggers();
        servicios.AddPush(configuracion);
        // Los recordatorios salen en «Mi agenda» aunque no haya bot.
        servicios.AddHostedService<RecordatoriosTrabajo>();
        if (opciones.Configurado)
        {
            servicios.AddHostedService<TelegramTrabajo>();
        }
    }

    internal static void MapTelegram(this IEndpointRouteBuilder app)
    {
        var telegram = app.MapGroup("/api/telegram").RequireAuthorization(Permisos.UsuarioActivo);
        telegram.MapGet("", EstadoAsync);
        telegram.MapPost("/codigo", CrearCodigoAsync);
        telegram.MapDelete("", DesconectarAsync);
    }

    private static async Task<IResult> EstadoAsync(
        TelegramOpciones opciones, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var conectado = await db.VinculosTelegram.AnyAsync(
            v => v.UsuarioId == usuarioId && v.ChatId != null, cancellationToken);
        return Results.Ok(new { Disponible = opciones.Configurado, Conectado = conectado });
    }

    // Devuelve un enlace al bot con un código de un solo uso que caduca en 10 minutos.
    private static async Task<IResult> CrearCodigoAsync(
        TelegramOpciones opciones, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        if (!opciones.Configurado)
        {
            return Results.Conflict(new { Mensaje = "Telegram no está configurado." });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var vinculo = await db.VinculosTelegram.SingleOrDefaultAsync(
            v => v.UsuarioId == usuarioId, cancellationToken);
        if (vinculo is null)
        {
            vinculo = new VinculoTelegram { UsuarioId = usuarioId };
            db.VinculosTelegram.Add(vinculo);
        }

        vinculo.Codigo = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        vinculo.CodigoCaduca = DateTimeOffset.UtcNow.AddMinutes(10);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(new { Enlace = $"https://t.me/{opciones.Bot}?start={vinculo.Codigo}" });
    }

    private static async Task<IResult> DesconectarAsync(
        HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        await db.VinculosTelegram.Where(v => v.UsuarioId == usuarioId).ExecuteDeleteAsync(cancellationToken);
        return Results.NoContent();
    }
}
