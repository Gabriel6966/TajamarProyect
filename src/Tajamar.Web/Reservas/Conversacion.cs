namespace Tajamar.Web.Reservas;

public sealed class Conversacion
{
    public int Id { get; set; }
    // Un privado pertenece a una solicitud. Un grupo pertenece a un trayecto o a un equipo.
    public int? SolicitudId { get; set; }
    public Solicitud? Solicitud { get; set; }
    public int? TrayectoId { get; set; }
    public int? EquipoId { get; set; }
    public bool EscrituraCerrada { get; set; }
    public ICollection<MiembroConversacion> Miembros { get; } = new List<MiembroConversacion>();
}

public sealed class MiembroConversacion
{
    public int Id { get; set; }
    public int ConversacionId { get; set; }
    public int UsuarioId { get; set; }
}

public sealed class Mensaje
{
    public int Id { get; set; }
    public int ConversacionId { get; set; }
    public int AutorId { get; set; }
    public required string Texto { get; set; }
    public DateTimeOffset EnviadoEn { get; set; }
}

public sealed class AvisoCierre
{
    public int Id { get; set; }
    public int SolicitudId { get; set; }
    public int DestinatarioId { get; set; }
    public DateTimeOffset CreadoEn { get; set; }
}
