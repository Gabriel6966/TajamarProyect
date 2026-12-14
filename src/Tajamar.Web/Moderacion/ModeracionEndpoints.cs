using System.Security.Claims;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Conversaciones;
using Tajamar.Web.Datos;
using Tajamar.Web.Datos.Configuraciones;

namespace Tajamar.Web.Moderacion;

internal static class ModeracionEndpoints
{
    private const int MinimoComentario = 10;

    internal static void MapearDenuncias(RouteGroupBuilder api, bool accesoReal)
    {
        AdminDenunciasEndpoints.Mapear(api, accesoReal);
        var alta = api.MapPost("/denuncias", CrearDenunciaAsync);
        if (accesoReal)
        {
            alta.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
        }
    }

    private static async Task<IResult> CrearDenunciaAsync(SolicitudDenuncia solicitud, ClaimsPrincipal principal,
        HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (Usuario.DesdeSesion(principal) is not { } actor)
        {
            return Results.Unauthorized();
        }

        if (solicitud.MensajeId <= 0)
        {
            return Results.BadRequest(new { Mensaje = "El mensaje no es válido." });
        }

        CategoriaDenuncia? categoria = solicitud.Categoria switch
        {
            "acoso-o-insultos" => CategoriaDenuncia.AcosoOInsultos,
            "spam" => CategoriaDenuncia.Spam,
            "otro" => CategoriaDenuncia.Otro,
            _ => null
        };
        if (categoria is null)
        {
            return Results.BadRequest(new { Mensaje = "Selecciona una categoría válida." });
        }

        var comentario = solicitud.Comentario?.Trim();
        if (categoria == CategoriaDenuncia.Otro)
        {
            if (comentario is null || comentario.Length is < MinimoComentario or > Denuncia.MaximoComentario)
            {
                return Results.BadRequest(new { Mensaje = "El comentario debe tener entre 10 y 500 caracteres." });
            }
        }
        else if (!string.IsNullOrEmpty(comentario))
        {
            return Results.BadRequest(new { Mensaje = "El comentario solo se admite para Otro." });
        }

        var accesibles =
            from mensaje in db.Mensajes
            join chat in ConversacionesEndpoints.DelParticipante(db, actor.Id) on mensaje.ConversacionId equals chat.Id
            where mensaje.Id == solicitud.MensajeId
            select new { mensaje.AutorId, TrayectoId = chat.TrayectoId ?? (int?)chat.Solicitud!.TrayectoId };
        var objetivo = await accesibles.SingleOrDefaultAsync(cancellationToken);
        if (objetivo?.TrayectoId is not { } trayectoId)
        {
            return Results.NotFound();
        }

        if (objetivo.AutorId == actor.Id)
        {
            return Results.Forbid();
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        // La baja y los cambios de membresía toman este bloqueo antes de cambiar el permiso de lectura.
        if (await db.BloquearTrayectoAsync(trayectoId, cancellationToken) is null ||
            !await accesibles.AnyAsync(cancellationToken))
        {
            return Results.NotFound();
        }

        if (!await Permisos.BloquearCuentaActivaAsync(db, actor.Id, cancellationToken))
        {
            return Results.Forbid();
        }

        var pendiente = await db.Denuncias.AnyAsync(d => d.DenuncianteId == actor.Id &&
            d.MensajeId == solicitud.MensajeId && d.Estado == EstadoDenuncia.Pendiente, cancellationToken);
        if (pendiente)
        {
            return DenunciaDuplicada();
        }

        var denuncia = new Denuncia
        {
            MensajeId = solicitud.MensajeId,
            DenuncianteId = actor.Id,
            Categoria = categoria.Value,
            Comentario = categoria == CategoriaDenuncia.Otro ? comentario : null,
            CreadaEn = DateTimeOffset.UtcNow,
            Estado = EstadoDenuncia.Pendiente
        };
        db.Denuncias.Add(denuncia);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 } sql &&
            sql.Message.Contains(DenunciaConfiguracion.IndicePendiente, StringComparison.Ordinal))
        {
            return DenunciaDuplicada();
        }

        await transaccion.CommitAsync(cancellationToken);
        return Results.Json(new { denuncia.Id, Estado = nameof(EstadoDenuncia.Pendiente) },
            statusCode: StatusCodes.Status201Created);
    }

    private static IResult DenunciaDuplicada() =>
        Results.Conflict(new { Mensaje = "Ya has denunciado este mensaje" });

    private sealed record SolicitudDenuncia(int MensajeId, string? Categoria, string? Comentario);
}
