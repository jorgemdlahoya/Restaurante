using System.Globalization;

namespace Restaurante.Application.Features.Pedidos.Verificacion;

/// <summary>Texto exacto del WhatsApp con el código de confirmación (016/RF-01).</summary>
public static class MensajeCodigo
{
    public static string Texto(int numero, string restaurante, string codigo) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Tu código para confirmar el pedido #{numero} en {restaurante} es {codigo}. Vence en 10 minutos.");
}
