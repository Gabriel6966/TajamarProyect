using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class BloqueoConfiguracion : IEntityTypeConfiguration<Bloqueo>
{
    public void Configure(EntityTypeBuilder<Bloqueo> builder)
    {
        builder.ToTable("BloqueosUsuarios", tabla =>
            tabla.HasCheckConstraint("CK_BloqueosUsuarios_UsuariosDistintos", "[BloqueadorId] <> [BloqueadoId]"));
        builder.HasIndex(b => new { b.BloqueadorId, b.BloqueadoId }).IsUnique();
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(b => b.BloqueadorId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(b => b.BloqueadoId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ConversacionOcultaConfiguracion : IEntityTypeConfiguration<ConversacionOculta>
{
    public void Configure(EntityTypeBuilder<ConversacionOculta> builder)
    {
        builder.HasIndex(c => new { c.UsuarioId, c.ConversacionId }).IsUnique();
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Conversacion>().WithMany().HasForeignKey(c => c.ConversacionId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ConsentimientoBloqueoTrayectoConfiguracion : IEntityTypeConfiguration<ConsentimientoBloqueoTrayecto>
{
    public void Configure(EntityTypeBuilder<ConsentimientoBloqueoTrayecto> builder)
    {
        builder.HasIndex(c => new { c.BloqueoId, c.TrayectoId }).IsUnique();
        builder.HasOne<Bloqueo>().WithMany().HasForeignKey(c => c.BloqueoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Trayecto>().WithMany().HasForeignKey(c => c.TrayectoId).OnDelete(DeleteBehavior.NoAction);
    }
}
