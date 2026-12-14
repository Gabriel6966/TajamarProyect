namespace Tajamar.Web.Reservas;

internal sealed class AvisoIncorporacionTrayecto
{
    public int Id { get; set; }
    public int SolicitudId { get; init; }
    public int DestinatarioId { get; init; }
    public DateTimeOffset CreadoEn { get; init; }
    public DateTimeOffset? LeidoEn { get; set; }
}
