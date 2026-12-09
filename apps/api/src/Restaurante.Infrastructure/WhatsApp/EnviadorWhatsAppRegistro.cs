using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Enviador provisional hasta el de la Cloud API (HT-WA): escribe el mensaje en el log con la sucursal, el teléfono y
/// el texto, y lo da por enviado (016/RF-01). Es, por diseño, la vía por la que hoy "llega" el código.
/// </summary>
public sealed class EnviadorWhatsAppRegistro(ILogger<EnviadorWhatsAppRegistro> logger) : IEnviadorWhatsApp
{
    public Task<bool> EnviarAsync(string numeroSucursal, string telefonoCliente, string texto, CancellationToken ct)
    {
        logger.LogInformation(
            "WhatsApp desde {NumeroSucursal} a {TelefonoCliente}: {Texto}", numeroSucursal, telefonoCliente, texto);
        return Task.FromResult(true);
    }
}
