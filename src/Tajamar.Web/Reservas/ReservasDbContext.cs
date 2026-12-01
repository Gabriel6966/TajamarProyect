using Microsoft.EntityFrameworkCore;

namespace Tajamar.Web.Reservas;

public sealed class ReservasDbContext(DbContextOptions<ReservasDbContext> options) : DbContext(options)
{
    public DbSet<UsuarioPrueba> UsuariosPrueba => Set<UsuarioPrueba>();
    public DbSet<Trayecto> Trayectos => Set<Trayecto>();
    public DbSet<Solicitud> Solicitudes => Set<Solicitud>();
    public DbSet<Conversacion> Conversaciones => Set<Conversacion>();
    public DbSet<MiembroConversacion> MiembrosConversacion => Set<MiembroConversacion>();
    public DbSet<Mensaje> Mensajes => Set<Mensaje>();
    public DbSet<AvisoCierre> AvisosCierre => Set<AvisoCierre>();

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

    internal IQueryable<Solicitud> ReservasConfirmadas =>
        Solicitudes.Where(s => s.Estado == EstadoSolicitud.Aceptada);

    internal Task<int> ContarPlazasOcupadasAsync(int trayectoId, CancellationToken cancellationToken) =>
        ReservasConfirmadas.CountAsync(s => s.TrayectoId == trayectoId, cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseIdentityColumns();

        var trayectos = modelBuilder.Entity<Trayecto>();
        trayectos.ToTable("Trayectos", tabla =>
            tabla.HasCheckConstraint("CK_Trayectos_Capacidad", "[Capacidad] > 0"));
        trayectos.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(t => t.ConductorId)
            .OnDelete(DeleteBehavior.NoAction);

        var solicitudes = modelBuilder.Entity<Solicitud>();
        solicitudes.ToTable("Solicitudes", tabla =>
            tabla.HasCheckConstraint("CK_Solicitudes_Estado", "[Estado] BETWEEN 0 AND 5"));
        solicitudes.HasOne<Trayecto>().WithMany().HasForeignKey(s => s.TrayectoId)
            .OnDelete(DeleteBehavior.NoAction);
        solicitudes.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(s => s.ViajeroId)
            .OnDelete(DeleteBehavior.NoAction);
        solicitudes.HasIndex(s => new { s.TrayectoId, s.ViajeroId }).IsUnique()
            .HasFilter($"[Estado] IN ({(byte)EstadoSolicitud.Pendiente}, {(byte)EstadoSolicitud.Aceptada})");

        var conversaciones = modelBuilder.Entity<Conversacion>();
        conversaciones.ToTable("Conversaciones", tabla =>
            tabla.HasCheckConstraint("CK_Conversaciones_Origen",
                "([SolicitudId] IS NOT NULL AND [TrayectoId] IS NULL) OR " +
                "([SolicitudId] IS NULL AND [TrayectoId] IS NOT NULL)"));
        conversaciones.HasOne(c => c.Solicitud).WithOne().HasForeignKey<Conversacion>(c => c.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        conversaciones.HasOne<Trayecto>().WithOne().HasForeignKey<Conversacion>(c => c.TrayectoId)
            .OnDelete(DeleteBehavior.NoAction);

        var miembros = modelBuilder.Entity<MiembroConversacion>();
        miembros.HasIndex(m => new { m.ConversacionId, m.UsuarioId }).IsUnique();
        miembros.HasOne<Conversacion>().WithMany(c => c.Miembros).HasForeignKey(m => m.ConversacionId)
            .OnDelete(DeleteBehavior.NoAction);
        miembros.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(m => m.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);

        var mensajes = modelBuilder.Entity<Mensaje>();
        mensajes.HasOne<Conversacion>().WithMany().HasForeignKey(m => m.ConversacionId)
            .OnDelete(DeleteBehavior.NoAction);
        mensajes.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(m => m.AutorId)
            .OnDelete(DeleteBehavior.NoAction);
        mensajes.Property(m => m.EnviadoEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");

        var avisos = modelBuilder.Entity<AvisoCierre>();
        avisos.HasOne<Solicitud>().WithOne().HasForeignKey<AvisoCierre>(a => a.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        avisos.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(a => a.DestinatarioId)
            .OnDelete(DeleteBehavior.NoAction);
        avisos.Property(a => a.CreadoEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");
    }
}
