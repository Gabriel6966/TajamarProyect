using Tajamar.Web.Asistente;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class BaseConocimientoTests
{
    [Fact]
    public void LosDocumentosEstanIncrustadosYTroceados() =>
        Assert.True(BaseConocimiento.NumeroDeFragmentos >= 30, $"Fragmentos cargados: {BaseConocimiento.NumeroDeFragmentos}");

    [Theory]
    [InlineData("capitán abandona equipo", "Hackatones y equipos", "Abandonar un equipo")]
    [InlineData("¿Puedo apuntarme a dos equipos?", "Hackatones y equipos", "Un solo equipo por hackatón")]
    [InlineData("plazo solicitud coche 24 horas", "Coche compartido", "Plazo de 24 horas")]
    [InlineData("telegram parar avisos", "Eventos y agenda", "Telegram")]
    [InlineData("¿Cómo denuncio un mensaje?", "Cuenta, seguridad y moderación", "Denunciar un mensaje")]
    [InlineData("¿cuándo termina un evento?", "Eventos y agenda", "Cuándo termina un evento")]
    [InlineData("añadir calendario google ics", "Eventos y agenda", "Añadir un evento a otro calendario")]
    [InlineData("paradas conductor ruta", "Coche compartido", "Paradas")]
    [InlineData("dirección particular privacidad", "Coche compartido", "Privacidad de las direcciones")]
    [InlineData("crear evento con TajaBot", "TajaBot y accesibilidad", "Crear o publicar un evento con TajaBot")]
    public void EncuentraElApartadoQueResponde(string consulta, string documento, string apartado)
    {
        var resultados = BaseConocimiento.Buscar(consulta);

        Assert.NotEmpty(resultados);
        Assert.Equal(documento, resultados[0].Documento);
        Assert.Equal(apartado, resultados[0].Apartado);
        Assert.True(resultados.Count <= 3);
    }

    [Theory]
    [InlineData("receta de paella")]
    [InlineData("¿cómo funciona?")]
    [InlineData("")]
    [InlineData("   ")]
    public void SinNadaRelacionadoNoDevuelveFragmentos(string consulta) =>
        Assert.Empty(BaseConocimiento.Buscar(consulta));

    [Fact]
    public void LaBusquedaIgnoraAcentosYMayusculas() =>
        Assert.Equal(
            BaseConocimiento.Buscar("capitan ABANDONA equipo").Select(f => f.Apartado),
            BaseConocimiento.Buscar("capitán abandona equipo").Select(f => f.Apartado));
}
