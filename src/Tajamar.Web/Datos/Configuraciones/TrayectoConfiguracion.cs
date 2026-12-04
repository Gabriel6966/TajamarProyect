using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class TrayectoConfiguracion : IEntityTypeConfiguration<Trayecto>
{
    public void Configure(EntityTypeBuilder<Trayecto> builder)
    {
        builder.ToTable("Trayectos", tabla =>
            tabla.HasCheckConstraint("CK_Trayectos_Capacidad", "[Capacidad] > 0"));
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(t => t.ConductorId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
