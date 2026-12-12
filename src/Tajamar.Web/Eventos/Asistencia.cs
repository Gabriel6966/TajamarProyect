namespace Tajamar.Web.Eventos;

public sealed class Asistencia
{
    public int EventoId { get; set; }
    public int UsuarioId { get; set; }
    public DateTimeOffset CreadaEn { get; set; } = DateTimeOffset.UtcNow;
}
