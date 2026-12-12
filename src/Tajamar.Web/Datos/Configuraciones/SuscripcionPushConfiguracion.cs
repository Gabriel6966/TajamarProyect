using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class SuscripcionPushConfiguracion : IEntityTypeConfiguration<SuscripcionPush>
{
    public void Configure(EntityTypeBuilder<SuscripcionPush> builder)
    {
        builder.ToTable("SuscripcionesPush");
        builder.Property(s => s.Direccion).HasMaxLength(800);
        builder.HasIndex(s => s.Direccion).IsUnique();
        builder.HasIndex(s => s.UsuarioId);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(s => s.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
