namespace Tajamar.Web.Hackatones;

// Equipo público de un hackatón. Las plazas libres se calculan restando a la
// capacidad máxima el número de miembros activos.
public sealed class Equipo
{
    public int Id { get; set; }
    public int HackatonId { get; set; }
    public required string Nombre { get; set; }
    public string? Descripcion { get; set; }
    public int CapacidadMaxima { get; set; }
    public EstadoEquipo Estado { get; set; } = EstadoEquipo.Abierto;
    public string? RepositorioUrl { get; set; }
    public string? DemoUrl { get; set; }
}

public enum EstadoEquipo : byte
{
    Abierto = 0,
    Completo = 1,
    Disuelto = 2
}

// Pertenencia de un usuario a un equipo. El índice único filtrado sobre
// (HackatonId, UsuarioId) con Estado = Activo impide dos equipos activos por hackatón.
public sealed class MiembroEquipo
{
    public int Id { get; set; }
    public int EquipoId { get; set; }
    public int HackatonId { get; set; }
    public int UsuarioId { get; set; }
    public RolMiembroEquipo Rol { get; set; } = RolMiembroEquipo.Miembro;
    public EstadoMiembroEquipo Estado { get; set; } = EstadoMiembroEquipo.Activo;
    public DateTimeOffset FechaAlta { get; set; } = DateTimeOffset.UtcNow;
}

public enum RolMiembroEquipo : byte
{
    Capitan = 0,
    Miembro = 1
}

public enum EstadoMiembroEquipo : byte
{
    Activo = 0,
    Baja = 1
}

// Petición de unión a un equipo. El índice único filtrado sobre (EquipoId, UsuarioId)
// con Estado = Pendiente evita solicitudes duplicadas concurrentes al mismo equipo.
public sealed class SolicitudEquipo
{
    public int Id { get; set; }
    public int EquipoId { get; set; }
    public int UsuarioId { get; set; }
    public EstadoSolicitudEquipo Estado { get; set; } = EstadoSolicitudEquipo.Pendiente;
    public DateTimeOffset CreadaEn { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResueltaEn { get; set; }
}

public enum EstadoSolicitudEquipo : byte
{
    Pendiente = 0,
    Aceptada = 1,
    Rechazada = 2,
    Retirada = 3,
    Cerrada = 4
}

// Habilidad requerida por un equipo. La clave única evita etiquetas repetidas.
public sealed class EquipoHabilidad
{
    public int Id { get; set; }
    public int EquipoId { get; set; }
    public required string Habilidad { get; set; }
}

// Aviso persistido para el candidato afectado por un cierre automático.
// La clave única (SolicitudId, DestinatarioId) evita duplicados.
public sealed class AvisoEquipo
{
    public int Id { get; set; }
    public int SolicitudId { get; set; }
    public int DestinatarioId { get; set; }
    public DateTimeOffset CreadoEn { get; set; } = DateTimeOffset.UtcNow;
}
