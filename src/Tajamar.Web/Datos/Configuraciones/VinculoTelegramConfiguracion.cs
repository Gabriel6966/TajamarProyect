using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class VinculoTelegramConfiguracion : IEntityTypeConfiguration<VinculoTelegram>
{
    public void Configure(EntityTypeBuilder<VinculoTelegram> builder)
    {
        builder.ToTable("VinculosTelegram");
        builder.HasKey(v => v.UsuarioId);
        builder.Property(v => v.UsuarioId).ValueGeneratedNever();
        builder.Property(v => v.Codigo).HasMaxLength(32);
        builder.HasIndex(v => v.Codigo).IsUnique();
        builder.HasIndex(v => v.ChatId).IsUnique();
        builder.HasOne<UsuarioPrueba>().WithOne().HasForeignKey<VinculoTelegram>(v => v.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
