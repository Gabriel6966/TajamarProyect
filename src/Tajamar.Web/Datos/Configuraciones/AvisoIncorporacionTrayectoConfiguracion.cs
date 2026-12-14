using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class AvisoIncorporacionTrayectoConfiguracion : IEntityTypeConfiguration<AvisoIncorporacionTrayecto>
{
    public void Configure(EntityTypeBuilder<AvisoIncorporacionTrayecto> builder)
    {
        builder.HasIndex(aviso => new { aviso.SolicitudId, aviso.DestinatarioId }).IsUnique();
        builder.HasIndex(aviso => new { aviso.DestinatarioId, aviso.Id });
        builder.HasOne<Solicitud>().WithMany().HasForeignKey(aviso => aviso.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(aviso => aviso.DestinatarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
