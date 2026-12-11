namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>Texto del WhatsApp que avisa al cliente que su orden está lista (020/RF-01).</summary>
public static class MensajeLista
{
    public static string Texto(string nombre, int numero) =>
        $"¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a recogerla.";
}
