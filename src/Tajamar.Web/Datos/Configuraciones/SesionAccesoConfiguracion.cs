using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Acceso;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class SesionAccesoConfiguracion : IEntityTypeConfiguration<SesionAcceso>
{
    public void Configure(EntityTypeBuilder<SesionAcceso> builder)
    {
        builder.ToTable("SesionesAcceso");
        builder.Property(sesion => sesion.Id).ValueGeneratedNever();
        builder.Property(sesion => sesion.RolAutorizado).HasConversion<byte>().HasDefaultValue(RolUsuario.Alumno);
        builder.HasOne<UsuarioPrueba>().WithMany().HasForeignKey(sesion => sesion.UsuarioId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
