namespace Tajamar.Web.Eventos;

// Modelo común (docs/acuerdos/evento.md). Solo P2 lo modifica; el resto usa EventoId.
public sealed class Evento
{
    public int Id { get; set; }
    public int CreadorId { get; set; }
    public required string Nombre { get; set; }
    public required string Direccion { get; set; }
    public DateTimeOffset FechaHora { get; set; }
    public string? Web { get; set; }
    public bool EsHackaton { get; set; }
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
    public bool Finalizado { get; set; }
    public bool Cancelado { get; set; }
}
