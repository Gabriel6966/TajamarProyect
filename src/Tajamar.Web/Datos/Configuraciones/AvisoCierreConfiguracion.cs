using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class AvisoCierreConfiguracion : IEntityTypeConfiguration<AvisoCierre>
{
    public void Configure(EntityTypeBuilder<AvisoCierre> builder)
    {
        builder.HasOne<Solicitud>().WithOne().HasForeignKey<AvisoCierre>(a => a.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(a => a.DestinatarioId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.Property(a => a.CreadoEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");
    }
}
