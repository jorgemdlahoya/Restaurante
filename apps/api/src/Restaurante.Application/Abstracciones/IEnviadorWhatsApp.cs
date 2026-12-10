namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Envía un mensaje de WhatsApp desde el número de una sucursal (016/RF-01). Devuelve <c>false</c> si el envío no se
/// pudo hacer; también puede lanzar, y quien lo usa trata la excepción como un envío fallido.
/// </summary>
public interface IEnviadorWhatsApp
{
    Task<bool> EnviarAsync(string numeroSucursal, string telefonoCliente, string texto, CancellationToken ct);
}
