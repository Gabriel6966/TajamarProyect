using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class DenunciaConfiguracion : IEntityTypeConfiguration<Denuncia>
{
    internal const string IndicePendiente = "IX_Denuncias_DenuncianteId_MensajeId_Pendiente";

    public void Configure(EntityTypeBuilder<Denuncia> builder)
    {
        builder.HasOne<Mensaje>().WithMany().HasForeignKey(d => d.MensajeId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(d => d.DenuncianteId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.Property(d => d.Comentario).HasMaxLength(Denuncia.MaximoComentario);
        builder.HasIndex(d => new { d.DenuncianteId, d.MensajeId }).HasDatabaseName(IndicePendiente)
            .IsUnique().HasFilter($"[Estado] = {(byte)EstadoDenuncia.Pendiente}");
    }
}
