using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class AvisoEventoConfiguracion : IEntityTypeConfiguration<AvisoEvento>
{
    public void Configure(EntityTypeBuilder<AvisoEvento> builder)
    {
        builder.ToTable("AvisosEvento");
        builder.HasIndex(a => a.DestinatarioId);
        builder.HasOne<Evento>().WithMany().HasForeignKey(a => a.EventoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(a => a.DestinatarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
