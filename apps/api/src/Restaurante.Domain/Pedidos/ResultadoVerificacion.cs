namespace Restaurante.Domain.Pedidos;

public enum TipoResultadoVerificacion
{
    Correcto,
    Incorrecto,
    Agotado,
    Vencido,
}

/// <summary>Resultado de verificar un código; <see cref="IntentosRestantes"/> aplica a Incorrecto.</summary>
public readonly record struct ResultadoVerificacion(TipoResultadoVerificacion Tipo, int IntentosRestantes = 0)
{
    public static ResultadoVerificacion Correcto { get; } = new(TipoResultadoVerificacion.Correcto);
    public static ResultadoVerificacion Agotado { get; } = new(TipoResultadoVerificacion.Agotado);
    public static ResultadoVerificacion Vencido { get; } = new(TipoResultadoVerificacion.Vencido);

    public static ResultadoVerificacion Incorrecto(int intentosRestantes) =>
        new(TipoResultadoVerificacion.Incorrecto, intentosRestantes);
}
