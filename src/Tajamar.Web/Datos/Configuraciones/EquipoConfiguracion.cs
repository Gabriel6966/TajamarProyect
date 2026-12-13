using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class EquipoConfiguracion : IEntityTypeConfiguration<Equipo>
{
    public void Configure(EntityTypeBuilder<Equipo> builder)
    {
        builder.ToTable("Equipos", tabla =>
        {
            tabla.HasCheckConstraint("CK_Equipos_Capacidad", "[CapacidadMaxima] > 0");
            tabla.HasCheckConstraint("CK_Equipos_Estado", "[Estado] BETWEEN 0 AND 2");
        });
        builder.Property(e => e.Nombre).HasMaxLength(120);
        builder.Property(e => e.Descripcion).HasMaxLength(2000);
        builder.Property(e => e.RepositorioUrl).HasMaxLength(500);
        builder.Property(e => e.DemoUrl).HasMaxLength(500);
        builder.HasIndex(e => new { e.HackatonId, e.Nombre }).IsUnique();
        builder.HasOne<Hackaton>().WithMany().HasForeignKey(e => e.HackatonId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
