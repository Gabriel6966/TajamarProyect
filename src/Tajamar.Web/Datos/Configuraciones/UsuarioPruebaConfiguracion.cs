using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Datos.Configuraciones;

internal sealed class UsuarioPruebaConfiguracion : IEntityTypeConfiguration<UsuarioPrueba>
{
    public void Configure(EntityTypeBuilder<UsuarioPrueba> builder)
    {
        builder.HasIndex(usuario => usuario.IdUsuarioTajamar)
            .IsUnique()
            .HasFilter("[IdUsuarioTajamar] IS NOT NULL");
    }
}
