using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Eventos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class HackatonConfiguracion : IEntityTypeConfiguration<Hackaton>
{
    public void Configure(EntityTypeBuilder<Hackaton> builder)
    {
        builder.ToTable("Hackatones", tabla =>
        {
            tabla.HasCheckConstraint("CK_Hackatones_MiembrosEquipo",
                "[MaxMiembrosEquipo] > 0 AND [MinMiembrosEquipo] > 0 AND [MinMiembrosEquipo] <= [MaxMiembrosEquipo]");
            tabla.HasCheckConstraint("CK_Hackatones_Aforo",
                "[AforoTotalParticipantes] IS NULL OR [AforoTotalParticipantes] > 0");
            tabla.HasCheckConstraint("CK_Hackatones_Estado", "[Estado] BETWEEN 0 AND 3");
        });
        builder.Property(h => h.Descripcion).HasMaxLength(2000);
        builder.Property(h => h.Resultados).HasMaxLength(4000);
        // Una ficha de hackatón se vincula a un único evento base.
        builder.HasIndex(h => h.EventoId).IsUnique();
        builder.HasOne<Evento>().WithMany().HasForeignKey(h => h.EventoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(h => h.OrganizadorId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
