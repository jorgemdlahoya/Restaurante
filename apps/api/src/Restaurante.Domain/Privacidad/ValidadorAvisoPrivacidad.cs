using System.Globalization;

namespace Restaurante.Domain.Privacidad;

/// <summary>Única fuente de las reglas de un aviso de privacidad publicable (014/RF-02).</summary>
public static class ValidadorAvisoPrivacidad
{
    private const string FormatoFecha = "yyyy-MM-dd";

    /// <summary>Errores con formato "campo: motivo"; vacío si el aviso es válido.</summary>
    public static IReadOnlyList<string> Errores(AvisoPrivacidad? aviso)
    {
        if (aviso is null)
        {
            return ["aviso: es obligatorio"];
        }

        var errores = new List<string>();

        Obligatorio(errores, "version", aviso.Version);

        if (EsBlanco(aviso.FechaActualizacion))
        {
            errores.Add("fechaActualizacion: es obligatorio");
        }
        else if (!DateOnly.TryParseExact(aviso.FechaActualizacion!.Trim(), FormatoFecha, CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out _))
        {
            errores.Add($"fechaActualizacion: debe ser una fecha válida con formato {FormatoFecha}");
        }

        Obligatorio(errores, "titulo", aviso.Titulo);

        if (aviso.Responsable is null)
        {
            errores.Add("responsable: es obligatorio");
        }
        else
        {
            Obligatorio(errores, "responsable.razonSocial", aviso.Responsable.RazonSocial);
            Obligatorio(errores, "responsable.domicilio", aviso.Responsable.Domicilio);
            Obligatorio(errores, "responsable.correoContacto", aviso.Responsable.CorreoContacto);
        }

        if (aviso.Secciones is not { Count: > 0 })
        {
            errores.Add("secciones: debe haber al menos una");
        }
        else
        {
            for (var i = 0; i < aviso.Secciones.Count; i++)
            {
                ErroresSeccion(errores, i, aviso.Secciones[i]);
            }
        }

        Obligatorio(errores, "textoConsentimiento", aviso.TextoConsentimiento);
        Obligatorio(errores, "textoBienvenidaWhatsApp", aviso.TextoBienvenidaWhatsApp);

        return errores;
    }

    private static void ErroresSeccion(List<string> errores, int indice, SeccionAviso? seccion)
    {
        var campo = $"secciones[{indice}]";
        if (seccion is null)
        {
            errores.Add($"{campo}: es obligatoria");
            return;
        }

        Obligatorio(errores, $"{campo}.titulo", seccion.Titulo);

        if (seccion.Parrafos is null || !seccion.Parrafos.Any(p => !EsBlanco(p)))
        {
            errores.Add($"{campo}.parrafos: debe haber al menos un párrafo con texto");
        }
    }

    private static void Obligatorio(List<string> errores, string campo, string? valor)
    {
        if (EsBlanco(valor))
        {
            errores.Add($"{campo}: es obligatorio");
        }
    }

    private static bool EsBlanco(string? valor) => string.IsNullOrWhiteSpace(valor);
}
