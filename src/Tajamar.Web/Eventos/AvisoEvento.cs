namespace Tajamar.Web.Eventos;

public enum TipoAvisoEvento
{
    CambioHora,
    Cancelacion,
    Recordatorio
}

public sealed class AvisoEvento
{
    public int Id { get; set; }
    public int EventoId { get; set; }
    public int DestinatarioId { get; set; }
    public TipoAvisoEvento Tipo { get; set; }
    public DateTimeOffset CreadoEn { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? TelegramEnviadoEn { get; set; }
    public DateTimeOffset? PushEnviadoEn { get; set; }
}
