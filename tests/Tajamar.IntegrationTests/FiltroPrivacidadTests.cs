using Tajamar.Web.Asistente;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class FiltroPrivacidadTests
{
    [Theory]
    [InlineData("Mi correo es ana.lopez@ejemplo.com, escríbeme", "Mi correo es [correo], escríbeme")]
    [InlineData("Llámame al 612 345 678", "Llámame al [teléfono]")]
    [InlineData("Mi móvil: 612345678.", "Mi móvil: [teléfono].")]
    [InlineData("Teléfono +34 612-345-678", "Teléfono [teléfono]")]
    [InlineData("Fijo 91 123 45 67", "Fijo [teléfono]")]
    [InlineData("Desde fuera: +44 7911 123456", "Desde fuera: [teléfono]")]
    [InlineData("Mi DNI es 12345678Z", "Mi DNI es [documento]")]
    [InlineData("NIE X1234567L", "NIE [documento]")]
    [InlineData("IBAN ES91 2100 0418 4502 0005 1332", "IBAN [iban]")]
    public void OcultaLosDatosPersonales(string entrada, string esperado) =>
        Assert.Equal(esperado, FiltroPrivacidad.Enmascarar(entrada));

    [Theory]
    [InlineData("Charla el lunes 21 de diciembre de 2026, 10:00 en el Aula 3")]
    [InlineData("Hay 25 plazas y 123456789 visitas")]
    [InlineData("Más información en https://meetup.test/e/612345678 y https://ejemplo.test/2026-12-15")]
    [InlineData("¿Qué eventos hay próximamente?")]
    public void DejaIntactoLoQueNoEsPersonal(string entrada) =>
        Assert.Equal(entrada, FiltroPrivacidad.Enmascarar(entrada));

    [Fact]
    public void AceptaTextoVacioONulo()
    {
        Assert.Equal(string.Empty, FiltroPrivacidad.Enmascarar(null));
        Assert.Equal(string.Empty, FiltroPrivacidad.Enmascarar(""));
    }
}
