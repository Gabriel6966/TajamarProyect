namespace Tajamar.Web.Reservas;

public sealed class UsuarioPrueba
{
    public int Id { get; set; }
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
}
