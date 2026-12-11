namespace Tajamar.Web.Acceso;

internal sealed class SesionAcceso
{
    public Guid Id { get; init; }
    public int UsuarioId { get; init; }
    public DateTimeOffset ExpiraEn { get; init; }
}
