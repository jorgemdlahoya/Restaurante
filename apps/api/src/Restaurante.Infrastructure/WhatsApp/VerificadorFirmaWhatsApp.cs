using System.Security.Cryptography;
using System.Text;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Recepcion;

namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>HMAC-SHA256 del cuerpo exacto con <c>WHATSAPP_APP_SECRET</c>, comparado en tiempo constante (023/RF-02).</summary>
public sealed class VerificadorFirmaWhatsApp(OpcionesWebhookWhatsApp opciones) : IVerificadorFirmaWhatsApp
{
    private const string Prefijo = "sha256=";

    public bool EsValida(ReadOnlySpan<byte> cuerpo, string? encabezado)
    {
        if (string.IsNullOrWhiteSpace(opciones.SecretoApp)
            || encabezado is null
            || !encabezado.StartsWith(Prefijo, StringComparison.Ordinal))
        {
            return false;
        }

        var recibida = encabezado.AsSpan(Prefijo.Length);
        if (recibida.Length != SHA256.HashSizeInBytes * 2)
        {
            return false;
        }

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(opciones.SecretoApp), cuerpo, hash);

        // Hexadecimal en minúsculas y comparación de tiempo constante sobre los caracteres.
        Span<char> esperada = stackalloc char[SHA256.HashSizeInBytes * 2];
        for (var i = 0; i < hash.Length; i++)
        {
            esperada[2 * i] = Hex(hash[i] >> 4);
            esperada[(2 * i) + 1] = Hex(hash[i] & 0xF);
        }

        return CryptographicOperations.FixedTimeEquals(
            MemoryMarshalComoBytes(esperada), MemoryMarshalComoBytes(recibida));
    }

    private static char Hex(int valor) => (char)(valor < 10 ? '0' + valor : 'a' + (valor - 10));

    private static ReadOnlySpan<byte> MemoryMarshalComoBytes(ReadOnlySpan<char> texto) =>
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(texto);
}
