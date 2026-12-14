using Microsoft.AspNetCore.DataProtection;

namespace Tajamar.Web.Notificaciones;

internal static class ProteccionPush
{
    internal static readonly TimeSpan DuracionTrayecto = TimeSpan.FromMinutes(10);

    internal static ITimeLimitedDataProtector EntregaTrayecto(IDataProtectionProvider proteccion) =>
        proteccion.CreateProtector("Tajamar.Push.Trayectos.Entrega.v1").ToTimeLimitedDataProtector();

    internal static IDataProtector MaterialNavegador(IDataProtectionProvider proteccion) =>
        proteccion.CreateProtector("Tajamar.Push.MaterialNavegador.v1");
}
