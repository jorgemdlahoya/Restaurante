using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Privacidad;
using Restaurante.Application.Features.Privacidad.ObtenerAvisoPrivacidad;
using Restaurante.Domain.Privacidad;

namespace Restaurante.Application.Tests.Features.Privacidad;

public class ObtenerAvisoPrivacidadTests
{
    private sealed class ProveedorFalso(AvisoPrivacidad? aviso) : IProveedorAvisoPrivacidad
    {
        public List<string> Slugs { get; } = [];

        public Task<AvisoPrivacidad?> ObtenerAsync(string slugRestaurante, CancellationToken ct)
        {
            Slugs.Add(slugRestaurante);
            return Task.FromResult(aviso);
        }
    }

    private static AvisoPrivacidad Aviso(string? nombreComercial = "La Esquina", string? telefono = "+525512345678") => new(
        "1.0", "2026-11-10", "Aviso de privacidad",
        new ResponsableAviso("La Esquina SA de CV", nombreComercial, "Calle 1", "privacidad@laesquina.mx", telefono),
        [new SeccionAviso("Datos", ["Uno", "Dos"])],
        "Acepto el aviso", "Hola, bienvenido");

    [Fact(DisplayName = "014/RF-05: devuelve el aviso con los campos del archivo")]
    public async Task Devuelve_el_aviso()
    {
        var proveedor = new ProveedorFalso(Aviso());

        var dto = await new ObtenerAvisoPrivacidadHandler(proveedor)
            .Handle(new ObtenerAvisoPrivacidadQuery("la-esquina"), CancellationToken.None);

        Assert.Equal(["la-esquina"], proveedor.Slugs);
        Assert.Equal("1.0", dto.Version);
        Assert.Equal("2026-11-10", dto.FechaActualizacion);
        Assert.Equal("Aviso de privacidad", dto.Titulo);
        Assert.Equal("La Esquina SA de CV", dto.Responsable.RazonSocial);
        Assert.Equal("La Esquina", dto.Responsable.NombreComercial);
        Assert.Equal("Calle 1", dto.Responsable.Domicilio);
        Assert.Equal("privacidad@laesquina.mx", dto.Responsable.CorreoContacto);
        Assert.Equal("+525512345678", dto.Responsable.TelefonoContacto);
        var seccion = Assert.Single(dto.Secciones);
        Assert.Equal("Datos", seccion.Titulo);
        Assert.Equal(["Uno", "Dos"], seccion.Parrafos);
        Assert.Equal("Acepto el aviso", dto.TextoConsentimiento);
        Assert.Equal("Hola, bienvenido", dto.TextoBienvenidaWhatsApp);
    }

    [Theory(DisplayName = "014/RF-05: los opcionales vacíos o en blanco del responsable salen null")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Opcionales_vacios_son_null(string? vacio)
    {
        var dto = await new ObtenerAvisoPrivacidadHandler(new ProveedorFalso(Aviso(vacio, vacio)))
            .Handle(new ObtenerAvisoPrivacidadQuery("la-esquina"), CancellationToken.None);

        Assert.Null(dto.Responsable.NombreComercial);
        Assert.Null(dto.Responsable.TelefonoContacto);
    }

    [Fact(DisplayName = "014/RF-06: sin aviso publicable lanza no encontrado con el mensaje exacto")]
    public async Task Sin_aviso_lanza_no_encontrado()
    {
        var ex = await Assert.ThrowsAsync<NoEncontradoException>(() =>
            new ObtenerAvisoPrivacidadHandler(new ProveedorFalso(null))
                .Handle(new ObtenerAvisoPrivacidadQuery("la-esquina"), CancellationToken.None));

        Assert.Equal("Aviso de privacidad no disponible", ex.Message);
        Assert.Equal(MensajesPrivacidad.NoDisponible, ex.Message);
    }
}
