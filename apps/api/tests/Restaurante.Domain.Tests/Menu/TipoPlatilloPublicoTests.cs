using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class TipoPlatilloPublicoTests
{
    private static Variante NuevaVariante(string nombre, decimal precio) =>
        Variante.Crear(Guid.NewGuid(), Guid.NewGuid(), new DatosVariante(nombre, precio, null), DateTimeOffset.UnixEpoch);

    [Fact(DisplayName = "012/RF-03: decide si un platillo es simple o configurable (una variante sin grupos)")]
    public void De_UnaVarianteSinGrupos_EsSimple()
    {
        var variante = NuevaVariante("Regular", 45.00m);

        var tipo = TipoPlatilloPublico.De([variante], hayGruposVisibles: false);

        Assert.Equal(new TipoPlatilloPublico.Simple(variante.Id, 45.00m), tipo);
    }

    [Fact(DisplayName = "012/RF-03: decide si un platillo es simple o configurable (varias variantes, precio desde el menor)")]
    public void De_VariasVariantes_EsConfigurableDesdeElMenorPrecio()
    {
        var tipo = TipoPlatilloPublico.De([NuevaVariante("Grande", 120.00m), NuevaVariante("Chica", 95.00m)], hayGruposVisibles: false);

        Assert.Equal(new TipoPlatilloPublico.Configurable(95.00m), tipo);
    }

    [Fact(DisplayName = "012/RF-03: decide si un platillo es simple o configurable (una variante con grupos visibles)")]
    public void De_UnaVarianteConGruposVisibles_EsConfigurableDesdeSuPrecio()
    {
        var tipo = TipoPlatilloPublico.De([NuevaVariante("Regular", 60.00m)], hayGruposVisibles: true);

        Assert.Equal(new TipoPlatilloPublico.Configurable(60.00m), tipo);
    }

    [Fact(DisplayName = "012/RF-02: sin variantes ofrecidas no se ofrece")]
    public void De_SinVariantes_DevuelveNull()
    {
        Assert.Null(TipoPlatilloPublico.De([], hayGruposVisibles: false));
        Assert.Null(TipoPlatilloPublico.De([], hayGruposVisibles: true));
    }
}
