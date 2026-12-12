using System.Text.RegularExpressions;
using Restaurante.Domain.Comun;

namespace Restaurante.Domain.WhatsApp;

/// <summary>Normaliza el <c>wa_id</c> de WhatsApp (023/RF-06) al formato E.164 mexicano.</summary>
public static partial class TelefonoWhatsApp
{
    [GeneratedRegex(@"^52(1)?[0-9]{10}\z")]
    private static partial Regex PatronWaId();

    /// <summary>
    /// <c>521</c> + 10 dígitos o <c>52</c> + 10 dígitos pasan a <c>+52</c> + 10 dígitos;
    /// cualquier otra cosa da <c>null</c>.
    /// </summary>
    public static string? Normalizar(string? waId)
    {
        if (waId is null)
        {
            return null;
        }

        var coincidencia = PatronWaId().Match(waId);
        if (!coincidencia.Success)
        {
            return null;
        }

        var diez = waId[^10..];
        return TelefonoMexico.Normalizar("+52" + diez);
    }

    internal static void ExigirE164(string telefono)
    {
        if (TelefonoMexico.Normalizar(telefono) != telefono)
        {
            throw new ArgumentException("El teléfono debe venir normalizado (E.164).", nameof(telefono));
        }
    }
}
