namespace Tajamar.Web.Notificaciones;

// Une una cuenta de la aplicación con su chat de Telegram.
public sealed class VinculoTelegram
{
    public int UsuarioId { get; set; }
    public long? ChatId { get; set; }
    public string? Codigo { get; set; }
    public DateTimeOffset? CodigoCaduca { get; set; }
    public DateTimeOffset? VinculadoEn { get; set; }
}
