using Restaurante.Domain.Privacidad;

namespace Restaurante.Domain.Tests.Privacidad;

public class ValidadorAvisoPrivacidadTests
{
    private static AvisoPrivacidad Valido() => new(
        "1.0",
        "2026-11-10",
        "Aviso de Privacidad",
        new ResponsableAviso("Taquería El Sol, S.A. de C.V.", "El Sol", "Calle 1 #2, Ciudad de México", "privacidad@elsol.mx", "5555555555"),
        [new SeccionAviso("Datos personales que recabamos", ["Nombre y número de WhatsApp."])],
        "Acepto el Aviso de Privacidad y autorizo recibir por WhatsApp mensajes relacionados con mi pedido.",
        "Consulta nuestro Aviso de Privacidad en {url}");

    public static TheoryData<string, AvisoPrivacidad?, string?> Casos()
    {
        var v = Valido();
        var r = v.Responsable!;
        return new TheoryData<string, AvisoPrivacidad?, string?>
        {
            { "ejemplo válido", v, null },
            { "opcionales vacíos", v with { Responsable = r with { NombreComercial = "", TelefonoContacto = "   " } }, null },
            { "opcionales nulos", v with { Responsable = r with { NombreComercial = null, TelefonoContacto = null } }, null },
            { "version nula", v with { Version = null }, "version" },
            { "version en blanco", v with { Version = "  " }, "version" },
            { "fecha nula", v with { FechaActualizacion = null }, "fechaActualizacion" },
            { "fecha en blanco", v with { FechaActualizacion = " " }, "fechaActualizacion" },
            { "fecha dd/mm/aaaa", v with { FechaActualizacion = "10/11/2026" }, "fechaActualizacion" },
            { "fecha inexistente", v with { FechaActualizacion = "2026-02-30" }, "fechaActualizacion" },
            { "titulo nulo", v with { Titulo = null }, "titulo" },
            { "titulo en blanco", v with { Titulo = "" }, "titulo" },
            { "responsable nulo", v with { Responsable = null }, "responsable" },
            { "razonSocial nula", v with { Responsable = r with { RazonSocial = null } }, "responsable.razonSocial" },
            { "razonSocial en blanco", v with { Responsable = r with { RazonSocial = " " } }, "responsable.razonSocial" },
            { "domicilio nulo", v with { Responsable = r with { Domicilio = null } }, "responsable.domicilio" },
            { "domicilio en blanco", v with { Responsable = r with { Domicilio = "" } }, "responsable.domicilio" },
            { "correoContacto nulo", v with { Responsable = r with { CorreoContacto = null } }, "responsable.correoContacto" },
            { "correoContacto en blanco", v with { Responsable = r with { CorreoContacto = " " } }, "responsable.correoContacto" },
            { "secciones nulas", v with { Secciones = null }, "secciones" },
            { "sin secciones", v with { Secciones = [] }, "secciones" },
            { "seccion nula", v with { Secciones = [null] }, "secciones[0]" },
            { "seccion sin titulo", v with { Secciones = [new SeccionAviso(" ", ["Texto"])] }, "secciones[0].titulo" },
            { "seccion con parrafos nulos", v with { Secciones = [new SeccionAviso("T", null)] }, "secciones[0].parrafos" },
            { "seccion sin parrafos", v with { Secciones = [new SeccionAviso("T", [])] }, "secciones[0].parrafos" },
            { "seccion con parrafos en blanco", v with { Secciones = [new SeccionAviso("T", ["", null, "  "])] }, "secciones[0].parrafos" },
            { "segunda seccion invalida", v with { Secciones = [v.Secciones![0]!, new SeccionAviso("T", [])] }, "secciones[1].parrafos" },
            { "textoConsentimiento nulo", v with { TextoConsentimiento = null }, "textoConsentimiento" },
            { "textoConsentimiento en blanco", v with { TextoConsentimiento = " " }, "textoConsentimiento" },
            { "textoBienvenidaWhatsApp nulo", v with { TextoBienvenidaWhatsApp = null }, "textoBienvenidaWhatsApp" },
            { "textoBienvenidaWhatsApp en blanco", v with { TextoBienvenidaWhatsApp = "" }, "textoBienvenidaWhatsApp" },
            { "aviso nulo", null, "aviso" },
        };
    }

    [Theory(DisplayName = "014/RF-02: valida los campos obligatorios del aviso")]
    [MemberData(nameof(Casos))]
    public void Errores_SegunCampos(string caso, AvisoPrivacidad? aviso, string? campoConError)
    {
        var errores = ValidadorAvisoPrivacidad.Errores(aviso);

        if (campoConError is null)
        {
            Assert.True(errores.Count == 0, $"{caso}: {string.Join("; ", errores)}");
            return;
        }

        var error = Assert.Single(errores);
        Assert.StartsWith(campoConError + ": ", error);
    }
}
