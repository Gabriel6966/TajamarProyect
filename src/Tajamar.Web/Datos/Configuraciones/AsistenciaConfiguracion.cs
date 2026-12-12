using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class AsistenciaConfiguracion : IEntityTypeConfiguration<Asistencia>
{
    public void Configure(EntityTypeBuilder<Asistencia> builder)
    {
        builder.ToTable("Asistencias");
        // La clave compuesta impide apuntarse dos veces al mismo evento.
        builder.HasKey(a => new { a.EventoId, a.UsuarioId });
        builder.HasOne<Evento>().WithMany().HasForeignKey(a => a.EventoId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(a => a.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
