using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class AvisoEquipoConfiguracion : IEntityTypeConfiguration<AvisoEquipo>
{
    public void Configure(EntityTypeBuilder<AvisoEquipo> builder)
    {
        builder.ToTable("AvisosEquipo");
        builder.Property(a => a.CreadoEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");
        // Un único aviso por solicitud cerrada y destinatario evita duplicados.
        builder.HasIndex(a => new { a.SolicitudId, a.DestinatarioId }).IsUnique();
        builder.HasOne<SolicitudEquipo>().WithMany().HasForeignKey(a => a.SolicitudId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(a => a.DestinatarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
