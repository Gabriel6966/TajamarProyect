namespace Tajamar.Web.Hackatones;

// Ficha vinculada a un único evento. La fecha y el lugar viven en el evento base.
public sealed class Hackaton
{
    public int Id { get; set; }
    public int EventoId { get; set; }
    public int OrganizadorId { get; set; }
    public string? Descripcion { get; set; }
    public int MinMiembrosEquipo { get; set; } = 1;
    public int MaxMiembrosEquipo { get; set; }
    public int? AforoTotalParticipantes { get; set; }
    public DateTimeOffset FechaLimiteInscripcion { get; set; }
    public EstadoHackaton Estado { get; set; } = EstadoHackaton.Borrador;
    public string? Resultados { get; set; }
}

public enum EstadoHackaton : byte
{
    Borrador = 0,
    Abierto = 1,
    EnCurso = 2,
    Finalizado = 3
}

// Clasificación final de un equipo participante, visible una vez finalizado el hackatón.
public sealed class ResultadoHackaton
{
    public int Id { get; set; }
    public int HackatonId { get; set; }
    public int EquipoId { get; set; }
    public int Posicion { get; set; }
    public decimal? Puntuacion { get; set; }
    public string? Mencion { get; set; }
}

// Elemento de la galería del hackatón: URL (externa o de archivo alojado) y autor.
public sealed class FotoHackaton
{
    public int Id { get; set; }
    public int HackatonId { get; set; }
    public int AutorId { get; set; }
    public required string Url { get; set; }
    public string? Pie { get; set; }
    public DateTimeOffset SubidaEn { get; set; } = DateTimeOffset.UtcNow;
}

// Contenido binario opcional cuando una foto de la galería se sube desde archivo local.
internal sealed class FotoHackatonArchivo
{
    public int Id { get; set; }
    public int FotoId { get; set; }
    public required string TipoContenido { get; set; }
    public required byte[] Datos { get; set; }
}
