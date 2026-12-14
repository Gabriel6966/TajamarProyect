namespace Tajamar.Web.Moderacion;

internal sealed class Bloqueo
{
    public int Id { get; set; }
    public int BloqueadorId { get; set; }
    public int BloqueadoId { get; set; }
    public DateTimeOffset CreadoEn { get; set; }
}

internal sealed class ConversacionOculta
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public int ConversacionId { get; set; }
    public DateTimeOffset CreadaEn { get; set; }
}

internal sealed class ConsentimientoBloqueoTrayecto
{
    public int Id { get; set; }
    public int BloqueoId { get; set; }
    public int TrayectoId { get; set; }
    public DateTimeOffset ConcedidoEn { get; set; }
}
