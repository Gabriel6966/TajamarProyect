using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class TrayectoConfiguracion : IEntityTypeConfiguration<Trayecto>
{
    public void Configure(EntityTypeBuilder<Trayecto> builder)
    {
        builder.ToTable("Trayectos", tabla =>
        {
            tabla.HasCheckConstraint("CK_Trayectos_Capacidad", "[Capacidad] > 0");
            tabla.HasCheckConstraint("CK_Trayectos_Sentido", "[Sentido] BETWEEN 0 AND 2");
        });
        builder.Property(t => t.Sentido).HasDefaultValue(SentidoTrayecto.Ida);
        builder.Property(t => t.AdmiteParadas).HasDefaultValue(false);
        builder.Property(t => t.Cancelado).HasDefaultValue(false);
        builder.Property(t => t.OrigenZona).HasMaxLength(120);
        builder.Property(t => t.OrigenLatitud).HasPrecision(9, 6);
        builder.Property(t => t.OrigenLongitud).HasPrecision(9, 6);
        builder.Property(t => t.DestinoLatitud).HasPrecision(9, 6);
        builder.Property(t => t.DestinoLongitud).HasPrecision(9, 6);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(t => t.ConductorId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
