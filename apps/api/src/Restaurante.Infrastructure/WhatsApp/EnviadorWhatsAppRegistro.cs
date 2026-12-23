using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Avisos;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Enviador simulado que se usa cuando no hay <c>WHATSAPP_ACCESS_TOKEN</c> (031/RF-10): deja en el log sólo la sucursal,
/// el teléfono enmascarado y la longitud del texto, y lo da por enviado (016/RF-01; 019, Art. 1.5). Nunca registra el
/// teléfono completo ni el texto.
/// </summary>
public sealed class EnviadorWhatsAppRegistro(ILogger<EnviadorWhatsAppRegistro> logger) : IEnviadorWhatsApp
{
    private const string Prefijo = "•••";

    public Task<bool> EnviarAsync(OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso, CancellationToken ct)
    {
        logger.LogInformation(
            "WhatsApp desde {NumeroSucursal} a {TelefonoEnmascarado} ({Longitud} caracteres)",
            origen.NumeroVisible, EnmascararTelefono(telefonoCliente), aviso.TextoSimulado().Length);
        return Task.FromResult(true);
    }

    /// <summary>"•••" + los 4 últimos dígitos; con 4 dígitos o menos (o nulo), sólo "•••" (019/RF-03, RF-04).</summary>
    public static string EnmascararTelefono(string? telefono)
    {
        var digitos = (telefono ?? "").Where(char.IsAsciiDigit).ToArray();
        return digitos.Length > 4 ? Prefijo + new string(digitos[^4..]) : Prefijo;
    }
}
