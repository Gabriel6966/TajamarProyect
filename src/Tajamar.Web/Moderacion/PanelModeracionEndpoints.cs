using Tajamar.Web.Acceso;

namespace Tajamar.Web.Moderacion;

internal static class PanelModeracionEndpoints
{
    internal static void Mapear(WebApplication app)
    {
        app.MapMethods("/admin.html", [HttpMethods.Get, HttpMethods.Head], Mostrar)
            .RequireAuthorization(Permisos.Administrador);
    }

    private static IResult Mostrar(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        var vista = typeof(PanelModeracionEndpoints).Assembly
            .GetManifestResourceStream("Tajamar.Web.Moderacion.admin.html")
            ?? throw new InvalidOperationException("Falta la vista de administración.");
        return Results.File(vista, "text/html; charset=utf-8");
    }
}
