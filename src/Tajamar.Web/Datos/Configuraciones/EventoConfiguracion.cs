using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class EventoConfiguracion : IEntityTypeConfiguration<Evento>
{
    public void Configure(EntityTypeBuilder<Evento> builder)
    {
        // La web es obligatoria en eventos y opcional en hackatones.
        builder.ToTable("Eventos", tabla => tabla.HasCheckConstraint(
            "CK_Eventos_Web", "[EsHackaton] = 1 OR LEN(TRIM(ISNULL([Web], N''))) > 0"));
        builder.Property(e => e.Nombre).HasMaxLength(200);
        builder.Property(e => e.Direccion).HasMaxLength(300);
        builder.Property(e => e.Web).HasMaxLength(500);
        builder.Property(e => e.Latitud).HasPrecision(9, 6);
        builder.Property(e => e.Longitud).HasPrecision(9, 6);
        builder.HasIndex(e => e.FechaHora);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(e => e.CreadorId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
