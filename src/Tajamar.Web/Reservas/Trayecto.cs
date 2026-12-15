namespace Tajamar.Web.Reservas;

public sealed class UsuarioPrueba
{
    public int Id { get; set; }
    public int? IdUsuarioTajamar { get; set; }
    public required string Nombre { get; set; }
    public bool Activo { get; set; }
}

public sealed class Trayecto
{
    public int Id { get; set; }
    public int ConductorId { get; set; }
    public int Capacidad { get; set; }
    public DateTimeOffset Salida { get; set; }
    public bool Publicado { get; set; }
    public SentidoTrayecto Sentido { get; set; } = SentidoTrayecto.Ida;
    public int? EventoId { get; set; }
    public bool AdmiteParadas { get; set; }
    public bool Cancelado { get; set; }
    public string? OrigenZona { get; set; }
    public decimal? OrigenLatitud { get; set; }
    public decimal? OrigenLongitud { get; set; }
    public decimal? DestinoLatitud { get; set; }
    public decimal? DestinoLongitud { get; set; }
    public string? RutaGeoJson { get; set; }
    public int? DuracionEstimadaMinutos { get; set; }
}

public enum SentidoTrayecto : byte
{
    Ida = 0,
    Vuelta = 1,
    IdaYVuelta = 2
}

public enum EstadoSolicitud : byte
{
    Pendiente = 0,
    Aceptada = 1,
    Rechazada = 2,
    Retirada = 3,
    Cancelada = 4,
    Cerrada = 5
}

public sealed class Solicitud
{
    public int Id { get; set; }
    public int TrayectoId { get; set; }
    public int ViajeroId { get; set; }
    public EstadoSolicitud Estado { get; set; }
    // El plazo de 24 horas para responder se cuenta desde este instante.
    public DateTimeOffset CreadaEn { get; set; }
}
