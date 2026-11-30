namespace Restaurante.Domain.Menu;

/// <summary>Regla de grupo completo: tiene al menos las opciones activas que pide elegir (011/RF-12).</summary>
public static class GrupoCompleto
{
    public static bool Es(GrupoModificadores grupo, int opcionesActivas)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        return opcionesActivas >= Math.Max(grupo.Minimo, 1);
    }
}
