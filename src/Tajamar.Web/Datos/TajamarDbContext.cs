using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Eventos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos;

public sealed class TajamarDbContext(DbContextOptions<TajamarDbContext> options) : DbContext(options)
{
    public DbSet<UsuarioPrueba> UsuariosPrueba => Set<UsuarioPrueba>();
    internal DbSet<SesionAcceso> SesionesAcceso => Set<SesionAcceso>();
    public DbSet<Evento> Eventos => Set<Evento>();
    public DbSet<Asistencia> Asistencias => Set<Asistencia>();
    public DbSet<AvisoEvento> AvisosEvento => Set<AvisoEvento>();
    public DbSet<VinculoTelegram> VinculosTelegram => Set<VinculoTelegram>();
    public DbSet<SuscripcionPush> SuscripcionesPush => Set<SuscripcionPush>();
    public DbSet<Trayecto> Trayectos => Set<Trayecto>();
    public DbSet<Solicitud> Solicitudes => Set<Solicitud>();
    public DbSet<Parada> Paradas => Set<Parada>();
    public DbSet<Conversacion> Conversaciones => Set<Conversacion>();
    public DbSet<MiembroConversacion> MiembrosConversacion => Set<MiembroConversacion>();
    public DbSet<Mensaje> Mensajes => Set<Mensaje>();
    public DbSet<Denuncia> Denuncias => Set<Denuncia>();
    internal DbSet<Bloqueo> BloqueosUsuarios => Set<Bloqueo>();
    internal DbSet<ConversacionOculta> ConversacionesOcultas => Set<ConversacionOculta>();
    internal DbSet<ConsentimientoBloqueoTrayecto> ConsentimientosBloqueoTrayecto => Set<ConsentimientoBloqueoTrayecto>();
    public DbSet<AvisoCierre> AvisosCierre => Set<AvisoCierre>();
    internal DbSet<AvisoIncorporacionTrayecto> AvisosIncorporacionTrayecto => Set<AvisoIncorporacionTrayecto>();
    public DbSet<Hackaton> Hackatones => Set<Hackaton>();
    public DbSet<Equipo> Equipos => Set<Equipo>();
    public DbSet<MiembroEquipo> MiembrosEquipo => Set<MiembroEquipo>();
    public DbSet<SolicitudEquipo> SolicitudesEquipo => Set<SolicitudEquipo>();
    public DbSet<EquipoHabilidad> EquipoHabilidades => Set<EquipoHabilidad>();
    public DbSet<ResultadoHackaton> ResultadosHackaton => Set<ResultadoHackaton>();
    public DbSet<AvisoEquipo> AvisosEquipo => Set<AvisoEquipo>();
    public DbSet<FotoHackaton> FotosHackaton => Set<FotoHackaton>();
    internal DbSet<FotoHackatonArchivo> FotosHackatonArchivo => Set<FotoHackatonArchivo>();

    // Las operaciones que cambian solicitudes o plazas toman este bloqueo antes de leerlas.
    internal Task<Trayecto?> BloquearTrayectoAsync(int trayectoId, CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("El bloqueo del trayecto requiere una transacción.");
        }

        return Trayectos
            .FromSql($"SELECT * FROM [Trayectos] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {trayectoId}")
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Protege el aforo global: las altas de participantes de un mismo hackatón esperan su turno.
    // Se toma siempre antes que el bloqueo del equipo.
    internal Task<Hackaton?> BloquearHackatonAsync(int hackatonId, CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("El bloqueo del hackatón requiere una transacción.");
        }

        return Hackatones
            .FromSql($"SELECT * FROM [Hackatones] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {hackatonId}")
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Serializa las aceptaciones sobre la última plaza de un equipo hasta el commit.
    internal Task<Equipo?> BloquearEquipoAsync(int equipoId, CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("El bloqueo del equipo requiere una transacción.");
        }

        return Equipos
            .FromSql($"SELECT * FROM [Equipos] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {equipoId}")
            .SingleOrDefaultAsync(cancellationToken);
    }

    internal IQueryable<Solicitud> ReservasConfirmadas =>
        Solicitudes.Where(s => s.Estado == EstadoSolicitud.Aceptada);

    internal Task<int> ContarPlazasOcupadasAsync(int trayectoId, CancellationToken cancellationToken) =>
        ReservasConfirmadas.CountAsync(s => s.TrayectoId == trayectoId, cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseIdentityColumns();
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TajamarDbContext).Assembly);
    }
}
