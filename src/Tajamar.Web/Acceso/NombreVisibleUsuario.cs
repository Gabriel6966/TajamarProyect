using System.Text;

namespace Tajamar.Web.Acceso;

internal static class NombreVisibleUsuario
{
    internal const string Marcador = "Usuario de Tajamar";

    internal static string? Normalizar(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return null;
        }

        var visible = string.Join(' ', nombre.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return visible.Equals(Marcador, StringComparison.OrdinalIgnoreCase) ||
            visible.Contains('@') || visible.Contains('＠') ||
            visible.Any(char.IsControl) || !visible.EnumerateRunes().Any(Rune.IsLetter)
            ? null
            : visible;
    }
}
