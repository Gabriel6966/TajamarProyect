using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class ConversacionConfiguracion : IEntityTypeConfiguration<Conversacion>
{
    public void Configure(EntityTypeBuilder<Conversacion> builder)
    {
        builder.ToTable("Conversaciones", tabla =>
            tabla.HasCheckConstraint("CK_Conversaciones_Origen",
                "([SolicitudId] IS NOT NULL AND [TrayectoId] IS NULL AND [EquipoId] IS NULL) OR " +
                "([SolicitudId] IS NULL AND [TrayectoId] IS NOT NULL AND [EquipoId] IS NULL) OR " +
                "([SolicitudId] IS NULL AND [TrayectoId] IS NULL AND [EquipoId] IS NOT NULL)"));
        builder.HasOne(c => c.Solicitud).WithOne().HasForeignKey<Conversacion>(c => c.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Trayecto>().WithOne().HasForeignKey<Conversacion>(c => c.TrayectoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Equipo>().WithOne().HasForeignKey<Conversacion>(c => c.EquipoId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
