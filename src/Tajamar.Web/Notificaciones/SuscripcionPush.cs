namespace Tajamar.Web.Notificaciones;

// Un navegador o móvil en el que una persona ha activado las notificaciones.
public sealed class SuscripcionPush
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public required string Direccion { get; set; }
    public Guid? SesionAccesoId { get; set; }
    public string? MaterialNavegadorProtegido { get; set; }
    public DateTimeOffset CreadaEn { get; set; } = DateTimeOffset.UtcNow;
}
