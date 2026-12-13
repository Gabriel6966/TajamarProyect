using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class ResultadoHackatonConfiguracion : IEntityTypeConfiguration<ResultadoHackaton>
{
    public void Configure(EntityTypeBuilder<ResultadoHackaton> builder)
    {
        builder.ToTable("ResultadosHackaton", tabla =>
            tabla.HasCheckConstraint("CK_ResultadosHackaton_Posicion", "[Posicion] > 0"));
        builder.Property(r => r.Puntuacion).HasPrecision(9, 2);
        builder.Property(r => r.Mencion).HasMaxLength(300);
        // Una única posición por hackatón.
        builder.HasIndex(r => new { r.HackatonId, r.Posicion }).IsUnique();
        builder.HasOne<Hackaton>().WithMany().HasForeignKey(r => r.HackatonId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Equipo>().WithMany().HasForeignKey(r => r.EquipoId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
