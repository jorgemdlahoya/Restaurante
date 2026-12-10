using System.Security.Cryptography;
using System.Text;

namespace Restaurante.Domain.Pedidos;

/// <summary>Código de 4 dígitos para confirmar un pedido web; sólo se guarda su hash con sal (016/RF-01).</summary>
public static class CodigoVerificacion
{
    public const int Longitud = 4;
    private const int LongitudSal = 16;

    public static string Generar() => RandomNumberGenerator.GetInt32(0, 10000).ToString("D4");

    public static byte[] NuevaSal() => RandomNumberGenerator.GetBytes(LongitudSal);

    /// <summary>SHA-256 de la sal seguida del código en UTF-8.</summary>
    public static byte[] Hash(string codigo, byte[] sal)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        ArgumentNullException.ThrowIfNull(sal);
        var texto = Encoding.UTF8.GetBytes(codigo);
        var datos = new byte[sal.Length + texto.Length];
        sal.CopyTo(datos, 0);
        texto.CopyTo(datos, sal.Length);
        return SHA256.HashData(datos);
    }

    public static bool Coincide(string codigo, byte[] sal, byte[] hash) =>
        CryptographicOperations.FixedTimeEquals(Hash(codigo, sal), hash);
}
