using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class MenuWhatsAppTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly Sucursal _sucursal;

    public MenuWhatsAppTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        _sucursal = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        _disponibilidad = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(_sucursal.Id));
    }

    private Categoria Categoria(string nombre, int orden)
    {
        var categoria = Domain.Menu.Categoria.Crear(RestauranteId, new DatosCategoria(nombre, null, orden), Ahora);
        _categorias.Categorias.Add(categoria);
        return categoria;
    }

    private Platillo Platillo(Categoria categoria, string nombre, int orden)
    {
        var platillo = Domain.Menu.Platillo.Crear(
            RestauranteId, categoria.Id, new DatosPlatillo(nombre, null, "desc", orden, ["sal"]), Ahora);
        _platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante Variante(Platillo platillo, string nombre, decimal precio)
    {
        var variante = Domain.Menu.Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(nombre, precio, null), Ahora);
        _variantes.Variantes.Add(variante);
        return variante;
    }

    private Task<VistaMenuWhatsApp> CargarAsync() => new MenuWhatsApp(_disponibilidad).CargarAsync(CancellationToken.None);

    [Fact(DisplayName = "023/RF-09: el menú omite categorías sin platillos a la venta en la sucursal y respeta el orden")]
    public async Task OmiteVaciasYOrdena()
    {
        var postres = Categoria("Postres", 2);
        var tacos = Categoria("Tacos", 1);
        Categoria("Vacía", 3);
        Variante(Platillo(postres, "Flan", 1), "Normal", 40m);
        Variante(Platillo(tacos, "Pastor", 2), "Normal", 20m);
        Variante(Platillo(tacos, "Bistec", 1), "Normal", 25m);

        var menu = await CargarAsync();

        Assert.Equal(["Tacos", "Postres"], menu.Categorias.Select(c => c.Nombre));
        Assert.Equal(["Bistec", "Pastor"], menu.Categorias[0].Platillos.Select(p => p.Nombre));
        Assert.Equal(["sal"], menu.Categorias[0].Platillos[0].Ingredientes);
        Assert.Equal(tacos.Id, menu.Categorias[0].Platillos[0].CategoriaId);
    }

    [Fact(DisplayName = "023/RF-18: un platillo agotado en la sucursal no aparece")]
    public async Task OmiteAgotados()
    {
        var categoria = Categoria("Tacos", 1);
        var agotado = Platillo(categoria, "Agotado", 1);
        Variante(agotado, "Normal", 20m);
        Variante(Platillo(categoria, "Libre", 2), "Normal", 20m);
        _disponibilidad.PlatillosAgotados.Add(
            PlatilloAgotado.Crear(RestauranteId, _sucursal.Id, agotado.Id, Guid.NewGuid(), Ahora));

        var menu = await CargarAsync();

        Assert.Equal(["Libre"], menu.Categorias.Single().Platillos.Select(p => p.Nombre));
    }

    [Fact(DisplayName = "023/RF-15: un platillo con dos variantes a la venta lleva ambas con su precio")]
    public async Task DosVariantes()
    {
        var platillo = Platillo(Categoria("Tacos", 1), "Orden", 1);
        Variante(platillo, "Chico", 95m);
        Variante(platillo, "Grande", 130m);

        var menu = await CargarAsync();

        var variantes = menu.Categorias.Single().Platillos.Single().Variantes;
        Assert.Equal(2, variantes.Count);
        var pares = variantes.Select(v => (v.Nombre, v.Precio)).ToList();
        Assert.Contains(("Chico", 95m), pares);
        Assert.Contains(("Grande", 130m), pares);
    }

    private GrupoModificadores Grupo(int minimo, int maximo, int opciones, bool activo = true)
    {
        var grupo = GrupoModificadores.Crear(
            RestauranteId, new DatosGrupoModificadores("G" + Guid.NewGuid().ToString("N")[..6], minimo, maximo), Ahora);
        if (!activo)
        {
            grupo.Desactivar();
        }

        _grupos.Agregar(grupo);
        for (var i = 0; i < opciones; i++)
        {
            _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador("O" + i, 0m, i + 1), Ahora));
        }

        return grupo;
    }

    [Fact(DisplayName = "026/RF-01: un platillo con grupo obligatorio del platillo o de la variante sigue en el menú con todas sus variantes")]
    public async Task GruposObligatoriosNoOcultan()
    {
        var categoria = Categoria("Tacos", 1);
        var conGrupoDePlatillo = Platillo(categoria, "Orden", 1);
        Variante(conGrupoDePlatillo, "Normal", 50m);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(1, 1, 2).Id, conGrupoDePlatillo.Id, Ahora));
        var conGrupoDeVariante = Platillo(categoria, "Combo", 2);
        var chica = Variante(conGrupoDeVariante, "Chica", 50m);
        var grande = Variante(conGrupoDeVariante, "Grande", 80m);
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, Grupo(2, 3, 3).Id, grande.Id, Ahora));

        var platillos = (await CargarAsync()).Categorias.Single().Platillos;

        Assert.Equal(["Orden", "Combo"], platillos.Select(p => p.Nombre));
        Assert.Single(platillos[0].Variantes);
        Assert.Equal([(chica.Id, 50m), (grande.Id, 80m)], platillos[1].Variantes.Select(v => (v.Id, v.Precio)));
    }

    [Fact(DisplayName = "023/RF-18: una variante agotada no aparece y un platillo sin variantes a la venta no se lista")]
    public async Task VarianteAgotadaONoALaVentaNoAparece()
    {
        var categoria = Categoria("Tacos", 1);
        var orden = Platillo(categoria, "Orden", 1);
        var chica = Variante(orden, "Chica", 50m);
        var grande = Variante(orden, "Grande", 80m);
        _disponibilidad.VariantesAgotadas.Add(
            VarianteAgotada.Crear(RestauranteId, _sucursal.Id, grande.Id, Guid.NewGuid(), Ahora));
        var sinVenta = Platillo(categoria, "Sin venta", 2);
        Variante(sinVenta, "Normal", 40m).Desactivar();

        var platillos = (await CargarAsync()).Categorias.Single().Platillos;

        var resultado = Assert.Single(platillos);
        Assert.Equal(orden.Id, resultado.Id);
        Assert.Equal(chica.Id, Assert.Single(resultado.Variantes).Id);
    }
}
