using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class FotoHackatonConfiguracion : IEntityTypeConfiguration<FotoHackaton>
{
    public void Configure(EntityTypeBuilder<FotoHackaton> builder)
    {
        builder.ToTable("FotosHackaton");
        builder.Property(f => f.Url).IsRequired().HasMaxLength(1000);
        builder.Property(f => f.Pie).HasMaxLength(300);
        builder.HasIndex(f => new { f.HackatonId, f.SubidaEn, f.Id });
        builder.HasOne<Hackaton>().WithMany().HasForeignKey(f => f.HackatonId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(f => f.AutorId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class FotoHackatonArchivoConfiguracion : IEntityTypeConfiguration<FotoHackatonArchivo>
{
    public void Configure(EntityTypeBuilder<FotoHackatonArchivo> builder)
    {
        builder.ToTable("FotosHackatonArchivo");
        builder.Property(a => a.TipoContenido).IsRequired().HasMaxLength(50);
        builder.Property(a => a.Datos).IsRequired();
        builder.HasIndex(a => a.FotoId).IsUnique();
        builder.HasOne<FotoHackaton>().WithOne().HasForeignKey<FotoHackatonArchivo>(a => a.FotoId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
