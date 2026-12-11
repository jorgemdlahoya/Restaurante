using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Infrastructure.Seguridad;

public sealed class GeneradorCodigoVinculacion : IGeneradorCodigoVinculacion
{
    private const int BytesCodigo = 32;

    public (string Codigo, string Huella) Generar()
    {
        var codigo = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(BytesCodigo));
        return (codigo, Huella(codigo));
    }

    public string Huella(string codigo) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(codigo)));
}
