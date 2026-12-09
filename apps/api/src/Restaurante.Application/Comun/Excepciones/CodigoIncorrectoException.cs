namespace Restaurante.Application.Comun.Excepciones;

/// <summary>
/// El código de confirmación no coincide (016/RF-07); el intento ya quedó guardado. Se traduce a 400 en <c>codigo</c>
/// con la extensión <c>intentosRestantes</c>.
/// </summary>
public sealed class CodigoIncorrectoException(string mensaje, int intentosRestantes) : Exception(mensaje)
{
    public const string Campo = "Codigo";

    public int IntentosRestantes { get; } = intentosRestantes;
}
