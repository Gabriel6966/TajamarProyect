using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class ParadaConfiguracion : IEntityTypeConfiguration<Parada>
{
    public void Configure(EntityTypeBuilder<Parada> builder)
    {
        builder.ToTable("Paradas", tabla =>
            tabla.HasCheckConstraint("CK_Paradas_Estado", "[Estado] BETWEEN 0 AND 2"));
        builder.Property(p => p.Latitud).HasPrecision(9, 6);
        builder.Property(p => p.Longitud).HasPrecision(9, 6);
        builder.Property(p => p.ZonaAproximada).HasMaxLength(120).IsRequired();
        builder.HasOne<Trayecto>().WithMany().HasForeignKey(p => p.TrayectoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Solicitud>().WithMany().HasForeignKey(p => p.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(p => new { p.TrayectoId, p.Estado });
        builder.HasIndex(p => p.SolicitudId);
    }
}
