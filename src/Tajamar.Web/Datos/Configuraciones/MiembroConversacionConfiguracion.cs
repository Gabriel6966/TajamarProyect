using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class MiembroConversacionConfiguracion : IEntityTypeConfiguration<MiembroConversacion>
{
    public void Configure(EntityTypeBuilder<MiembroConversacion> builder)
    {
        builder.HasIndex(m => new { m.ConversacionId, m.UsuarioId }).IsUnique();
        builder.HasOne<Conversacion>().WithMany(c => c.Miembros).HasForeignKey(m => m.ConversacionId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(m => m.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
