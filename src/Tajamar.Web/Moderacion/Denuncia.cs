namespace Tajamar.Web.Moderacion;

public enum CategoriaDenuncia : byte
{
    AcosoOInsultos = 1,
    Spam = 2,
    Otro = 3
}

public enum EstadoDenuncia : byte
{
    Pendiente = 0,
    Resuelta = 1
}

public sealed class Denuncia
{
    internal const int MaximoComentario = 500;

    public int Id { get; set; }
    public int MensajeId { get; set; }
    public int DenuncianteId { get; set; }
    public CategoriaDenuncia Categoria { get; set; }
    public string? Comentario { get; set; }
    public DateTimeOffset CreadaEn { get; set; }
    public EstadoDenuncia Estado { get; set; }
}
