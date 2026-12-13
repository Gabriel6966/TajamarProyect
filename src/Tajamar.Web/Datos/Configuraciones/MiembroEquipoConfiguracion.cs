using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class MiembroEquipoConfiguracion : IEntityTypeConfiguration<MiembroEquipo>
{
    public void Configure(EntityTypeBuilder<MiembroEquipo> builder)
    {
        builder.ToTable("MiembrosEquipo", tabla =>
        {
            tabla.HasCheckConstraint("CK_MiembrosEquipo_Rol", "[Rol] BETWEEN 0 AND 1");
            tabla.HasCheckConstraint("CK_MiembrosEquipo_Estado", "[Estado] BETWEEN 0 AND 1");
        });
        builder.Property(m => m.FechaAlta).HasDefaultValueSql("SYSDATETIMEOFFSET()");
        // Un usuario nunca pertenece a la vez a dos equipos activos del mismo hackatón.
        builder.HasIndex(m => new { m.HackatonId, m.UsuarioId }).IsUnique()
            .HasFilter($"[Estado] = {(byte)EstadoMiembroEquipo.Activo}");
        builder.HasOne<Equipo>().WithMany().HasForeignKey(m => m.EquipoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Hackaton>().WithMany().HasForeignKey(m => m.HackatonId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(m => m.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
