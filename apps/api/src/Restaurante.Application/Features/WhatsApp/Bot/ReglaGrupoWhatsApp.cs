namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Texto de la regla de selección de un grupo de modificadores para el chat de WhatsApp (026/RF-04).
/// Refleja <c>textoRegla</c> de <c>apps/web/src/menu/reglaSeleccion.ts</c>: «Elige 2», «Hasta 3», «Elige 1 a 2».
/// </summary>
public static class ReglaGrupoWhatsApp
{
    public static string Texto(int minimo, int maximo)
    {
        if (minimo == maximo)
        {
            return $"Elige {maximo}";
        }

        return minimo == 0 ? $"Hasta {maximo}" : $"Elige {minimo} a {maximo}";
    }
}
