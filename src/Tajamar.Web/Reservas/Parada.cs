namespace Tajamar.Web.Reservas;

public enum EstadoParada : byte
{
    Propuesta = 0,
    Aceptada = 1,
    Rechazada = 2
}

public sealed class Parada
{
    public int Id { get; set; }
    public int TrayectoId { get; set; }
    public int SolicitudId { get; set; }
    public decimal Latitud { get; set; }
    public decimal Longitud { get; set; }
    public required string ZonaAproximada { get; set; }
    public int? Orden { get; set; }
    public EstadoParada Estado { get; set; } = EstadoParada.Propuesta;
    public DateTimeOffset CreadaEn { get; set; }
}
