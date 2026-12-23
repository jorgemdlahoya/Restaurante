using Restaurante.Application.Features.WhatsApp.Avisos;

namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Envía un aviso de WhatsApp desde el número de una sucursal (016/RF-01, 031). Devuelve <c>false</c> si el envío no se
/// pudo hacer; también puede lanzar, y quien lo usa trata la excepción como un envío fallido.
/// </summary>
public interface IEnviadorWhatsApp
{
    Task<bool> EnviarAsync(OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso, CancellationToken ct);
}
