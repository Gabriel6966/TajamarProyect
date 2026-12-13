using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class EquipoHabilidadConfiguracion : IEntityTypeConfiguration<EquipoHabilidad>
{
    public void Configure(EntityTypeBuilder<EquipoHabilidad> builder)
    {
        builder.ToTable("EquipoHabilidades");
        builder.Property(h => h.Habilidad).HasMaxLength(60);
        // Una habilidad no se repite en el mismo equipo.
        builder.HasIndex(h => new { h.EquipoId, h.Habilidad }).IsUnique();
        builder.HasOne<Equipo>().WithMany().HasForeignKey(h => h.EquipoId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
