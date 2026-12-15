using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class SolicitudConfiguracion : IEntityTypeConfiguration<Solicitud>
{
    public void Configure(EntityTypeBuilder<Solicitud> builder)
    {
        builder.ToTable("Solicitudes", tabla =>
            tabla.HasCheckConstraint("CK_Solicitudes_Estado", "[Estado] BETWEEN 0 AND 5"));
        builder.Property(s => s.CreadaEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");
        builder.HasOne<Trayecto>().WithMany().HasForeignKey(s => s.TrayectoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(s => s.ViajeroId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(s => new { s.TrayectoId, s.ViajeroId }).IsUnique()
            .HasFilter($"[Estado] IN ({(byte)EstadoSolicitud.Pendiente}, {(byte)EstadoSolicitud.Aceptada})");
    }
}
