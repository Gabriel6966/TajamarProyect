using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Hackatones;

// Reglas compartidas de inscripción de un hackatón: estado abierto, plazo de inscripción vigente,
// evento vinculado ni finalizado ni cancelado y aforo global de participantes. Las usan la creación
// de equipos y las solicitudes de unión para que las mismas condiciones no se puedan eludir.
internal static class InscripcionesHackaton
{
    // El hackatón admite inscripciones ahora mismo.
    internal static Task<bool> EstanAbiertasAsync(
        TajamarDbContext db, int hackatonId, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        var hoy = EventosEndpoints.InicioDeHoy();
        return db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => h.Estado == EstadoHackaton.Abierto &&
                h.FechaLimiteInscripcion > ahora &&
                db.Eventos.Any(e => e.Id == h.EventoId && !e.Finalizado && !e.Cancelado &&
                    e.FechaHora >= hoy && e.FechaHora > ahora))
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Calcula el estado visible del hackatón a partir del estado guardado, el plazo de
    // inscripción y la fecha/estado del evento vinculado.
    internal static EstadoHackaton CalcularEstadoEfectivo(
        EstadoHackaton estadoGuardado, DateTimeOffset fechaLimiteInscripcion,
        DateTimeOffset fechaEvento, bool eventoFinalizado,
        DateTimeOffset ahora, DateTimeOffset inicioDeHoy)
    {
        if (estadoGuardado == EstadoHackaton.Borrador)
        {
            return EstadoHackaton.Borrador;
        }

        if (estadoGuardado == EstadoHackaton.Finalizado || eventoFinalizado || fechaEvento < inicioDeHoy)
        {
            return EstadoHackaton.Finalizado;
        }

        if (estadoGuardado == EstadoHackaton.EnCurso ||
            ahora >= fechaLimiteInscripcion ||
            ahora >= fechaEvento)
        {
            return EstadoHackaton.EnCurso;
        }

        return EstadoHackaton.Abierto;
    }

    // Devuelve el estado visible al cliente, anteponiendo "Cancelado" si el evento vinculado lo está.
    internal static string CalcularEstadoVisible(
        EstadoHackaton estadoGuardado, DateTimeOffset fechaLimiteInscripcion,
        DateTimeOffset fechaEvento, bool eventoFinalizado, bool eventoCancelado,
        DateTimeOffset ahora, DateTimeOffset inicioDeHoy) =>
        eventoCancelado
            ? "Cancelado"
            : CalcularEstadoEfectivo(
                estadoGuardado, fechaLimiteInscripcion, fechaEvento, eventoFinalizado, ahora, inicioDeHoy).ToString();

    // Quedan plazas globales en el aforo del hackatón; cierto si no define aforo total.
    internal static async Task<bool> HayAforoDisponibleAsync(
        TajamarDbContext db, int hackatonId, CancellationToken cancellationToken)
    {
        var aforo = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => h.AforoTotalParticipantes)
            .SingleAsync(cancellationToken);
        if (aforo is not { } limite)
        {
            return true;
        }

        var ocupadas = await db.MiembrosEquipo.CountAsync(
            m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
        return ocupadas < limite;
    }
}
