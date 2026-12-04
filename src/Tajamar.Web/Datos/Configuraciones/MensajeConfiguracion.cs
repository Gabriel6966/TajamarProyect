using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class MensajeConfiguracion : IEntityTypeConfiguration<Mensaje>
{
    public void Configure(EntityTypeBuilder<Mensaje> builder)
    {
        builder.HasOne<Conversacion>().WithMany().HasForeignKey(m => m.ConversacionId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(m => m.AutorId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.Property(m => m.EnviadoEn).HasDefaultValueSql("SYSDATETIMEOFFSET()");
    }
}
