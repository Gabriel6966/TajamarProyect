using System.Data;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Hackatones;

// Galería de fotos del hackatón: enlaces externos, subida de imágenes y consulta/borrado.
internal static class GaleriaEndpoints
{
    internal const int TamanoMaximoArchivo = 5 * 1024 * 1024;
    private const int LongitudMaximaUrl = 1000;
    private const int LongitudMaximaPie = 300;
    private static readonly byte[] FirmaPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    internal static void MapGaleria(RouteGroupBuilder hackatones)
    {
        hackatones.MapGet("/{hackatonId:int}/galeria", ConsultarAsync);
        hackatones.MapPost("/{hackatonId:int}/galeria", AgregarUrlAsync);
        hackatones.MapPost("/{hackatonId:int}/galeria/archivo", SubirArchivoAsync);
        hackatones.MapGet("/{hackatonId:int}/galeria/{fotoId:int}/archivo", DescargarArchivoAsync);
        hackatones.MapDelete("/{hackatonId:int}/galeria/{fotoId:int}", EliminarAsync);
    }

    internal static async Task<IReadOnlyList<FotoHackatonVista>> ProyectarAsync(
        TajamarDbContext db, int hackatonId, CancellationToken cancellationToken)
    {
        var filas = await db.FotosHackaton
            .AsNoTracking()
            .Where(f => f.HackatonId == hackatonId)
            .OrderByDescending(f => f.SubidaEn)
            .ThenByDescending(f => f.Id)
            .Select(f => new { f.Id, f.HackatonId, f.AutorId, f.Url, f.Pie, f.SubidaEn })
            .ToListAsync(cancellationToken);
        if (filas.Count == 0)
        {
            return [];
        }

        var autorIds = filas.Select(f => f.AutorId).Distinct().ToArray();
        var autores = await db.UsuariosPrueba
            .AsNoTracking()
            .Where(u => autorIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Nombre })
            .ToDictionaryAsync(u => u.Id, u => u.Nombre, cancellationToken);

        return filas.Select(f => new FotoHackatonVista(
            f.Id,
            f.HackatonId,
            f.AutorId,
            autores.GetValueOrDefault(f.AutorId, string.Empty),
            f.Url,
            f.Pie,
            f.SubidaEn)).ToArray();
    }

    internal static string? NormalizarUrl(string? url, int? hackatonIdPermitido = null)
    {
        var limpia = url?.Trim();
        if (string.IsNullOrEmpty(limpia) || limpia.Length > LongitudMaximaUrl)
        {
            return null;
        }

        if (hackatonIdPermitido is { } id &&
            limpia.StartsWith($"/api/hackatones/{id}/galeria/", StringComparison.Ordinal) &&
            limpia.EndsWith("/archivo", StringComparison.Ordinal))
        {
            return limpia;
        }

        return Uri.TryCreate(limpia, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? limpia
            : null;
    }

    internal static string? NormalizarPie(string? pie)
    {
        if (string.IsNullOrWhiteSpace(pie))
        {
            return null;
        }

        var limpio = pie.Trim();
        return limpio.Length > LongitudMaximaPie ? null : limpio;
    }

    internal static bool PieExcedeLongitud(string? pie) =>
        !string.IsNullOrWhiteSpace(pie) && pie.Trim().Length > LongitudMaximaPie;

    private static async Task<IResult> ConsultarAsync(
        int hackatonId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Hackatones.AnyAsync(h => h.Id == hackatonId, cancellationToken))
        {
            return Results.NotFound();
        }

        return Results.Ok(await ProyectarAsync(db, hackatonId, cancellationToken));
    }

    private static async Task<IResult> AgregarUrlAsync(
        int hackatonId, NuevaFotoGaleria peticion, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var url = NormalizarUrl(peticion.Url);
        if (url is null)
        {
            return Results.BadRequest(new { Mensaje = "La URL de la foto debe empezar por http o https y no superar los 1000 caracteres." });
        }

        if (PieExcedeLongitud(peticion.Pie))
        {
            return Results.BadRequest(new { Mensaje = "El pie de foto no puede superar los 300 caracteres." });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        if (await ComprobarPermisoSubidaAsync(db, hackatonId, usuarioId, cancellationToken) is { } rechazo)
        {
            return rechazo;
        }

        var foto = new FotoHackaton
        {
            HackatonId = hackatonId,
            AutorId = usuarioId,
            Url = url,
            Pie = NormalizarPie(peticion.Pie)
        };
        db.FotosHackaton.Add(foto);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created(
            $"/api/hackatones/{hackatonId}/galeria/{foto.Id}",
            await ConstruirVistaAsync(db, foto, cancellationToken));
    }

    private static async Task<IResult> SubirArchivoAsync(
        int hackatonId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        if (!http.Request.HasFormContentType)
        {
            return Results.BadRequest(new { Mensaje = "Envía la imagen como formulario multipart/form-data." });
        }

        var formulario = await http.Request.ReadFormAsync(cancellationToken);
        var archivo = formulario.Files.GetFile("archivo") ?? formulario.Files.FirstOrDefault();
        if (archivo is null || archivo.Length == 0)
        {
            return Results.BadRequest(new { Mensaje = "Debes seleccionar una imagen." });
        }

        if (archivo.Length > TamanoMaximoArchivo)
        {
            return Results.BadRequest(new { Mensaje = "La imagen no puede superar los 5 MB." });
        }

        var pieBruto = formulario["pie"].FirstOrDefault();
        if (PieExcedeLongitud(pieBruto))
        {
            return Results.BadRequest(new { Mensaje = "El pie de foto no puede superar los 300 caracteres." });
        }

        await using var flujo = archivo.OpenReadStream();
        using var memoria = new MemoryStream((int)archivo.Length);
        await flujo.CopyToAsync(memoria, cancellationToken);
        var datos = memoria.ToArray();

        // Validamos la firma binaria real para no aceptar SVG ni ficheros falsificados.
        var tipoContenido = DetectarTipoImagen(datos);
        if (tipoContenido is null)
        {
            return Results.BadRequest(new { Mensaje = "Formato de imagen no admitido. Usa PNG, JPEG o WebP." });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        if (await ComprobarPermisoSubidaAsync(db, hackatonId, usuarioId, cancellationToken) is { } rechazo)
        {
            return rechazo;
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var foto = new FotoHackaton
        {
            HackatonId = hackatonId,
            AutorId = usuarioId,
            Url = "pendiente",
            Pie = NormalizarPie(pieBruto)
        };
        db.FotosHackaton.Add(foto);
        await db.SaveChangesAsync(cancellationToken);

        foto.Url = $"/api/hackatones/{hackatonId}/galeria/{foto.Id}/archivo";
        db.FotosHackatonArchivo.Add(new FotoHackatonArchivo
        {
            FotoId = foto.Id,
            TipoContenido = tipoContenido,
            Datos = datos
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Created(
            foto.Url,
            await ConstruirVistaAsync(db, foto, cancellationToken));
    }

    private static async Task<IResult> DescargarArchivoAsync(
        int hackatonId, int fotoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var archivo = await (
            from f in db.FotosHackaton.AsNoTracking()
            join a in db.FotosHackatonArchivo.AsNoTracking() on f.Id equals a.FotoId
            where f.Id == fotoId && f.HackatonId == hackatonId
            select new { a.Datos, a.TipoContenido })
            .SingleOrDefaultAsync(cancellationToken);
        if (archivo is null)
        {
            return Results.NotFound();
        }

        http.Response.Headers.CacheControl = "private, max-age=3600";
        return Results.File(archivo.Datos, archivo.TipoContenido);
    }

    private static async Task<IResult> EliminarAsync(
        int hackatonId, int fotoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var hackaton = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => new { h.Id, h.OrganizadorId })
            .SingleOrDefaultAsync(cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        var foto = await db.FotosHackaton
            .SingleOrDefaultAsync(f => f.Id == fotoId && f.HackatonId == hackatonId, cancellationToken);
        if (foto is null)
        {
            return Results.NotFound();
        }

        if (foto.AutorId != usuarioId && hackaton.OrganizadorId != usuarioId)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        db.FotosHackaton.Remove(foto);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult?> ComprobarPermisoSubidaAsync(
        TajamarDbContext db, int hackatonId, int usuarioId, CancellationToken cancellationToken)
    {
        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var hackaton = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => new { h.Id, h.EventoId, h.OrganizadorId, h.Estado })
            .SingleOrDefaultAsync(cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        var cancelado = await db.Eventos
            .Where(e => e.Id == hackaton.EventoId)
            .Select(e => e.Cancelado)
            .SingleAsync(cancellationToken);
        if (cancelado)
        {
            return Results.Conflict(new { Mensaje = "No se pueden añadir fotos a un hackatón cuyo evento está cancelado." });
        }

        var esOrganizador = hackaton.OrganizadorId == usuarioId;
        if (hackaton.Estado == EstadoHackaton.Borrador && !esOrganizador)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!esOrganizador)
        {
            var participa = await db.MiembrosEquipo.AnyAsync(
                m => m.HackatonId == hackatonId && m.UsuarioId == usuarioId && m.Estado == EstadoMiembroEquipo.Activo,
                cancellationToken);
            if (!participa)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }
        }

        return null;
    }

    private static async Task<FotoHackatonVista> ConstruirVistaAsync(
        TajamarDbContext db, FotoHackaton foto, CancellationToken cancellationToken)
    {
        var autor = await db.UsuariosPrueba
            .Where(u => u.Id == foto.AutorId)
            .Select(u => u.Nombre)
            .SingleOrDefaultAsync(cancellationToken) ?? string.Empty;
        return new FotoHackatonVista(
            foto.Id, foto.HackatonId, foto.AutorId, autor, foto.Url, foto.Pie, foto.SubidaEn);
    }

    private static string? DetectarTipoImagen(ReadOnlySpan<byte> datos)
    {
        if (datos.Length >= FirmaPng.Length && datos[..FirmaPng.Length].SequenceEqual(FirmaPng))
        {
            return "image/png";
        }

        if (datos.Length >= 3 && datos[0] == 0xFF && datos[1] == 0xD8 && datos[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (datos.Length >= 12 &&
            datos[0] == (byte)'R' && datos[1] == (byte)'I' && datos[2] == (byte)'F' && datos[3] == (byte)'F' &&
            datos[8] == (byte)'W' && datos[9] == (byte)'E' && datos[10] == (byte)'B' && datos[11] == (byte)'P')
        {
            return "image/webp";
        }

        return null;
    }
}

internal sealed record NuevaFotoGaleria(string? Url, string? Pie);

internal sealed record FotoHackatonVista(
    int Id, int HackatonId, int AutorId, string AutorNombre, string Url, string? Pie, DateTimeOffset SubidaEn);
