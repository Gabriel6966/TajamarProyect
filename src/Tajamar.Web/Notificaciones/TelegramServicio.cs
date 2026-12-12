// Bot de Telegram.
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Notificaciones;

// El token y el nombre del bot llegan por configuración; nunca van en el repositorio.
public sealed record TelegramOpciones(string? Token, string? Bot)
{
    public bool Configurado => !string.IsNullOrWhiteSpace(Token) && !string.IsNullOrWhiteSpace(Bot);
}

public sealed record MensajeTelegram(long ActualizacionId, long? ChatId, string? Texto);

public sealed class TelegramServicio(HttpClient http, TelegramOpciones opciones)
{
    private string Ruta(string metodo) => $"https://api.telegram.org/bot{opciones.Token}/{metodo}";

    public async Task<HttpStatusCode> EnviarAsync(long chatId, string texto, CancellationToken cancellationToken)
    {
        using var respuesta = await http.PostAsJsonAsync(
            Ruta("sendMessage"), new { chat_id = chatId, text = texto }, cancellationToken);
        return respuesta.StatusCode;
    }

    public async Task<IReadOnlyList<MensajeTelegram>> RecibirAsync(long desde, CancellationToken cancellationToken)
    {
        var cuerpo = await http.GetFromJsonAsync<JsonElement>(
            Ruta($"getUpdates?offset={desde.ToString(CultureInfo.InvariantCulture)}"), cancellationToken);

        var mensajes = new List<MensajeTelegram>();
        foreach (var actualizacion in cuerpo.GetProperty("result").EnumerateArray())
        {
            long? chatId = null;
            string? texto = null;
            // Solo se atienden chats privados: en un grupo los avisos los vería más gente.
            if (actualizacion.TryGetProperty("message", out var mensaje) &&
                mensaje.GetProperty("chat").GetProperty("type").GetString() == "private")
            {
                chatId = mensaje.GetProperty("chat").GetProperty("id").GetInt64();
                texto = mensaje.TryGetProperty("text", out var t) ? t.GetString() : null;
            }

            mensajes.Add(new(actualizacion.GetProperty("update_id").GetInt64(), chatId, texto));
        }

        return mensajes;
    }

    // "/start CODIGO" conecta la cuenta; "/parar" deja de enviar.
    public async Task ProcesarAsync(
        TajamarDbContext db, long chatId, string texto, CancellationToken cancellationToken)
    {
        var partes = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var orden = partes.Length > 0 ? partes[0] : "";

        if (orden == "/parar")
        {
            await db.VinculosTelegram.Where(v => v.ChatId == chatId).ExecuteDeleteAsync(cancellationToken);
            await EnviarAsync(chatId, "Hecho. No recibirás más avisos.", cancellationToken);
            return;
        }

        if (orden == "/start" && partes.Length == 2)
        {
            var codigo = partes[1];
            var ahora = DateTimeOffset.UtcNow;
            var vinculo = await db.VinculosTelegram.SingleOrDefaultAsync(
                v => v.Codigo == codigo && v.CodigoCaduca > ahora, cancellationToken);
            if (vinculo is not null)
            {
                // Un chat pertenece a una sola cuenta.
                await db.VinculosTelegram.Where(v => v.ChatId == chatId && v.UsuarioId != vinculo.UsuarioId)
                    .ExecuteDeleteAsync(cancellationToken);
                vinculo.ChatId = chatId;
                vinculo.VinculadoEn = ahora;
                vinculo.Codigo = null;
                vinculo.CodigoCaduca = null;
                await db.SaveChangesAsync(cancellationToken);
                await EnviarAsync(chatId,
                    "Conectado. Te avisaré si cambia la hora o se cancela un evento al que vas, y te lo recordaré 24 horas antes. Escribe /parar para dejarlo.",
                    cancellationToken);
                return;
            }
        }

        await EnviarAsync(chatId,
            "Para recibir avisos, entra en Mi agenda y pulsa «Conectar Telegram».", cancellationToken);
    }

    // Envía los avisos creados desde que cada persona se conectó y que aún no han salido.
    public async Task EnviarPendientesAsync(TajamarDbContext db, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        var pendientes = await (
            from aviso in db.AvisosEvento
            join vinculo in db.VinculosTelegram on aviso.DestinatarioId equals vinculo.UsuarioId
            join evento in db.Eventos on aviso.EventoId equals evento.Id
            where aviso.TelegramEnviadoEn == null && vinculo.ChatId != null && aviso.CreadoEn >= vinculo.VinculadoEn
                // Un recordatorio atrasado o de un evento cancelado ya no sirve.
                && (aviso.Tipo != TipoAvisoEvento.Recordatorio || (!evento.Cancelado && evento.FechaHora > ahora))
            orderby aviso.Id
            select new { Aviso = aviso, vinculo.ChatId, evento.Nombre, evento.FechaHora })
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var pendiente in pendientes)
        {
            var estado = await EnviarAsync(pendiente.ChatId!.Value,
                Texto(pendiente.Aviso.Tipo, pendiente.Nombre, pendiente.FechaHora), cancellationToken);

            if (estado == HttpStatusCode.Forbidden)
            {
                // La persona ha bloqueado el bot.
                await db.VinculosTelegram.Where(v => v.ChatId == pendiente.ChatId)
                    .ExecuteDeleteAsync(cancellationToken);
                continue;
            }

            if (estado == HttpStatusCode.OK)
            {
                pendiente.Aviso.TelegramEnviadoEn = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private static string Texto(TipoAvisoEvento tipo, string nombre, DateTimeOffset fechaHora)
    {
        if (tipo == TipoAvisoEvento.Cancelacion)
        {
            return $"Se ha cancelado «{nombre}».";
        }

        var madrid = TimeZoneInfo.ConvertTime(fechaHora, TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"));
        var cuando = madrid.ToString("d 'de' MMMM 'a las' HH:mm", CultureInfo.GetCultureInfo("es-ES"));
        return tipo == TipoAvisoEvento.Recordatorio
            ? $"Recordatorio: «{nombre}» es el {cuando}."
            : $"«{nombre}» ha cambiado de hora: ahora es el {cuando}.";
    }
}
