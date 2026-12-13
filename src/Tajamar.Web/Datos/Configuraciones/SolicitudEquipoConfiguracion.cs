using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class SolicitudEquipoConfiguracion : IEntityTypeConfiguration<SolicitudEquipo>
{
    public void Configure(EntityTypeBuilder<SolicitudEquipo> builder)
    {
        builder.ToTable("SolicitudesEquipo", tabla =>
            tabla.HasCheckConstraint("CK_SolicitudesEquipo_Estado", "[Estado] BETWEEN 0 AND 4"));
        builder.Property(s => s.CreadaEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");
        // Una sola solicitud pendiente por usuario y equipo, incluso en envíos concurrentes.
        builder.HasIndex(s => new { s.EquipoId, s.UsuarioId }).IsUnique()
            .HasFilter($"[Estado] = {(byte)EstadoSolicitudEquipo.Pendiente}");
        builder.HasOne<Equipo>().WithMany().HasForeignKey(s => s.EquipoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(s => s.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
