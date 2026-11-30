using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class VariantesOfrecidasTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid RestauranteId = Guid.NewGuid();

    private static Categoria CategoriaDe(bool activa)
    {
        var c = Categoria.Crear(RestauranteId, new DatosCategoria("Bebidas", null, 1), Ahora);
        if (!activa)
        {
            c.Desactivar();
        }

        return c;
    }

    private static Platillo PlatilloDe(Categoria c, bool activo)
    {
        var p = Platillo.Crear(RestauranteId, c.Id, new DatosPlatillo("Agua", null, null, 1, []), Ahora);
        if (!activo)
        {
            p.Desactivar();
        }

        return p;
    }

    private static Variante V(Platillo p, string nombre, decimal precio, bool activa = true)
    {
        var v = Variante.Crear(RestauranteId, p.Id, new DatosVariante(nombre, precio, null), Ahora);
        if (!activa)
        {
            v.Desactivar();
        }

        return v;
    }

    [Fact(DisplayName = "010/RF-06: calcula las variantes ofrecidas en la sucursal (todo disponible)")]
    public void De_TodoDisponible_DevuelveLasALaVentaOrdenadasPorPrecio()
    {
        var c = CategoriaDe(true);
        var p = PlatilloDe(c, true);
        var grande = V(p, "Grande", 60m);
        var chica = V(p, "Chica", 30m);

        var resultado = VariantesOfrecidas.De(c, p, [grande, chica], false, new HashSet<Guid>());

        Assert.Equal([chica, grande], resultado);
    }

    [Fact(DisplayName = "010/RF-06: calcula las variantes ofrecidas en la sucursal (variante agotada)")]
    public void De_VarianteAgotada_NoSale()
    {
        var c = CategoriaDe(true);
        var p = PlatilloDe(c, true);
        var grande = V(p, "Grande", 60m);
        var chica = V(p, "Chica", 30m);

        var resultado = VariantesOfrecidas.De(c, p, [grande, chica], false, new HashSet<Guid> { chica.Id });

        Assert.Equal([grande], resultado);
    }

    [Fact(DisplayName = "010/RF-06: calcula las variantes ofrecidas en la sucursal (platillo agotado)")]
    public void De_PlatilloAgotado_NoHayNinguna()
    {
        var c = CategoriaDe(true);
        var p = PlatilloDe(c, true);

        var resultado = VariantesOfrecidas.De(c, p, [V(p, "Grande", 60m), V(p, "Chica", 30m)], true, new HashSet<Guid>());

        Assert.Empty(resultado);
    }

    [Fact(DisplayName = "010/RF-06: calcula las variantes ofrecidas en la sucursal (platillo inactivo)")]
    public void De_PlatilloInactivo_NoHayNinguna()
    {
        var c = CategoriaDe(true);
        var p = PlatilloDe(c, false);

        var resultado = VariantesOfrecidas.De(c, p, [V(p, "Grande", 60m)], false, new HashSet<Guid>());

        Assert.Empty(resultado);
    }

    [Fact(DisplayName = "010/RF-06: calcula las variantes ofrecidas en la sucursal (categoría inactiva)")]
    public void De_CategoriaInactiva_NoHayNinguna()
    {
        var c = CategoriaDe(false);
        var p = PlatilloDe(c, true);

        var resultado = VariantesOfrecidas.De(c, p, [V(p, "Grande", 60m)], false, new HashSet<Guid>());

        Assert.Empty(resultado);
    }

    [Fact(DisplayName = "010/RF-06: calcula las variantes ofrecidas en la sucursal (una inactiva y otra agotada)")]
    public void De_InactivaYAgotada_SoloLaRestante()
    {
        var c = CategoriaDe(true);
        var p = PlatilloDe(c, true);
        var inactiva = V(p, "Inactiva", 10m, activa: false);
        var agotada = V(p, "Agotada", 20m);
        var restante = V(p, "Restante", 30m);

        var resultado = VariantesOfrecidas.De(c, p, [inactiva, agotada, restante], false, new HashSet<Guid> { agotada.Id });

        Assert.Equal([restante], resultado);
    }
}
