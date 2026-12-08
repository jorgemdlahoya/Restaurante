namespace Restaurante.Domain.Pedidos;

/// <summary>Normaliza un teléfono mexicano de 10 dígitos a E.164 (015/RF-03).</summary>
public static class TelefonoMexico
{
    public const string Mensaje = "El teléfono debe tener 10 dígitos";

    /// <summary>Quita espacios, guiones y paréntesis; devuelve <c>+52</c> + 10 dígitos, o <c>null</c> si no son exactamente 10 dígitos.</summary>
    public static string? Normalizar(string? telefono)
    {
        if (telefono is null)
        {
            return null;
        }

        var limpio = new string(telefono.Where(c => c is not (' ' or '-' or '(' or ')')).ToArray());
        if (limpio.Length != 10 || !limpio.All(c => c is >= '0' and <= '9'))
        {
            return null;
        }

        return "+52" + limpio;
    }
}
