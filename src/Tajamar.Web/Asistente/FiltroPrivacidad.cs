using System.Text.RegularExpressions;

namespace Tajamar.Web.Asistente;

// Oculta datos personales antes de que un texto salga hacia la IA. Cifrarlos no serviría: el modelo
// tiene que poder leer el texto. No detecta nombres propios; para eso se envía menos texto libre.
public static partial class FiltroPrivacidad
{
    private const RegexOptions Opciones = RegexOptions.CultureInvariant;
    private const int TiempoMaximoMs = 200;

    public static string Enmascarar(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        try
        {
            // El orden importa: lo más largo y específico primero.
            texto = Iban().Replace(texto, "[iban]");
            texto = Correo().Replace(texto, "[correo]");
            texto = Nie().Replace(texto, "[documento]");
            texto = Dni().Replace(texto, "[documento]");
            texto = TelefonoInternacional().Replace(texto, "[teléfono]");
            return TelefonoEspanol().Replace(texto, "[teléfono]");
        }
        catch (RegexMatchTimeoutException)
        {
            // Ante la duda no sale nada.
            return "[texto oculto]";
        }
    }

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?:[ -]?[A-Z\d]{4}){3,7}(?:[ -]?[A-Z\d]{1,3})?\b", Opciones, TiempoMaximoMs)]
    private static partial Regex Iban();

    [GeneratedRegex(@"[\p{L}\d._%+\-]+@[\p{L}\d.\-]+\.\p{L}{2,}", Opciones, TiempoMaximoMs)]
    private static partial Regex Correo();

    [GeneratedRegex(@"\b[XYZxyz][ -]?\d{7}[ -]?[A-Za-z]\b", Opciones, TiempoMaximoMs)]
    private static partial Regex Nie();

    [GeneratedRegex(@"\b\d{8}[ -]?[A-Za-z]\b", Opciones, TiempoMaximoMs)]
    private static partial Regex Dni();

    [GeneratedRegex(@"(?<![\w/=])(?:\+|00)(?!34\b)\d{1,3}[ .-]?\d(?:[ .-]?\d){7,11}(?![\w/])", Opciones, TiempoMaximoMs)]
    private static partial Regex TelefonoInternacional();

    [GeneratedRegex(@"(?<![\w/=])(?:(?:\+|00)\s?34[ .-]?)?[6-9](?:[ .-]?\d){8}(?![\w/])", Opciones, TiempoMaximoMs)]
    private static partial Regex TelefonoEspanol();
}
