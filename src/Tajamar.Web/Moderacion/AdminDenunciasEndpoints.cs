using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Moderacion;

internal static class AdminDenunciasEndpoints
{
    private const int TamanoPagina = 20;
    private static readonly EventId DenunciaResuelta = new(12012, nameof(DenunciaResuelta));

    internal static void Mapear(RouteGroupBuilder api, bool accesoReal)
    {
        var admin = api.MapGroup("/admin/denuncias").RequireAuthorization(Permisos.Administrador);
        admin.AddEndpointFilter((contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return siguiente(contexto);
        });
        admin.MapGet("", ConsultarPendientesAsync);
        admin.MapGet("/{id:int}", ConsultarAsync);
        var resolver = admin.MapPut("/{id:int}/resolucion", ResolverAsync);
        if (accesoReal)
        {
            resolver.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
        }
    }

    private static async Task<IResult> ConsultarPendientesAsync(int? despuesDeId, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (despuesDeId is <= 0)
        {
            return Results.BadRequest(new { Mensaje = "El cursor no es válido." });
        }

        var cursor = despuesDeId.GetValueOrDefault();
        var pendientes = await db.Denuncias.Where(d => d.Estado == EstadoDenuncia.Pendiente && d.Id > cursor)
            .OrderBy(d => d.Id)
            .Select(d => new { d.Id, d.Categoria, d.CreadaEn })
            .Take(TamanoPagina + 1)
            .ToArrayAsync(cancellationToken);
        var denuncias = pendientes.Take(TamanoPagina).Select(d => new
        {
            d.Id,
            Categoria = IdentificadorCategoria(d.Categoria),
            d.CreadaEn,
            Estado = nameof(EstadoDenuncia.Pendiente)
        });
        int? siguienteCursorId = pendientes.Length > TamanoPagina ? pendientes[TamanoPagina - 1].Id : null;
        return Results.Ok(new { Denuncias = denuncias, SiguienteCursorId = siguienteCursorId });
    }

    private static async Task<IResult> ConsultarAsync(int id, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var detalle = await (
            from denuncia in db.Denuncias
            join mensaje in db.Mensajes on denuncia.MensajeId equals mensaje.Id
            where denuncia.Id == id
            select new
            {
                denuncia.Id,
                denuncia.Categoria,
                denuncia.CreadaEn,
                denuncia.Estado,
                denuncia.Comentario,
                Mensaje = new { mensaje.Id, mensaje.Texto, mensaje.EnviadoEn }
            }).SingleOrDefaultAsync(cancellationToken);
        if (detalle is null)
        {
            return Results.NotFound();
        }

        return Results.Ok(new
        {
            detalle.Id,
            Categoria = IdentificadorCategoria(detalle.Categoria),
            detalle.CreadaEn,
            Estado = detalle.Estado.ToString(),
            detalle.Comentario,
            detalle.Mensaje
        });
    }

    private static async Task<IResult> ResolverAsync(int id, ClaimsPrincipal principal, TajamarDbContext db,
        ILoggerFactory registro, CancellationToken cancellationToken)
    {
        if (Usuario.DesdeSesion(principal) is not { } administrador)
        {
            return Results.Unauthorized();
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await Permisos.BloquearCuentaActivaAsync(db, administrador.Id, cancellationToken))
        {
            return Results.Forbid();
        }

        var denuncia = db.Denuncias.Where(d => d.Id == id);
        var actualizadas = await denuncia.Where(d => d.Estado == EstadoDenuncia.Pendiente)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(d => d.Estado, EstadoDenuncia.Resuelta),
                cancellationToken);
        if (actualizadas == 0)
        {
            return await denuncia.AnyAsync(d => d.Estado == EstadoDenuncia.Resuelta, cancellationToken)
                ? Resuelta(id)
                : Results.NotFound();
        }

        await transaccion.CommitAsync(cancellationToken);
        registro.CreateLogger(typeof(AdminDenunciasEndpoints).FullName!).LogInformation(DenunciaResuelta,
            "Denuncia {DenunciaId} resuelta por el administrador {AdministradorId} en {ResueltaEnUtc}.",
            id, administrador.Id, DateTimeOffset.UtcNow);
        return Resuelta(id);
    }

    private static IResult Resuelta(int id) => Results.Ok(new { Id = id, Estado = nameof(EstadoDenuncia.Resuelta) });

    private static string IdentificadorCategoria(CategoriaDenuncia categoria) => categoria switch
    {
        CategoriaDenuncia.AcosoOInsultos => "acoso-o-insultos",
        CategoriaDenuncia.Spam => "spam",
        CategoriaDenuncia.Otro => "otro",
        _ => throw new InvalidOperationException("La denuncia contiene una categoría desconocida.")
    };
}
