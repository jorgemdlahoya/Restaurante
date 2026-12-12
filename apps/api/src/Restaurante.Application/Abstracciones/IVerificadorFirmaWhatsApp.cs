namespace Restaurante.Application.Abstracciones;

/// <summary>Verifica la firma <c>X-Hub-Signature-256</c> con que Meta firma cada notificación del webhook (023/RF-02).</summary>
public interface IVerificadorFirmaWhatsApp
{
    /// <summary>
    /// <c>true</c> si <paramref name="encabezado"/> es <c>sha256=</c> + el HMAC-SHA256 en hexadecimal minúsculas de los
    /// bytes exactos de <paramref name="cuerpo"/> con el secreto de la app. Nulo o mal formado → <c>false</c>.
    /// </summary>
    bool EsValida(ReadOnlySpan<byte> cuerpo, string? encabezado);
}
