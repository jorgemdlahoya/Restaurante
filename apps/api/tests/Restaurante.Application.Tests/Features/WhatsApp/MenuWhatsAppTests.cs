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
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly Sucursal _sucursal;

    public MenuWhatsAppTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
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
        Assert.Contains(("Chico", 95m), variantes);
        Assert.Contains(("Grande", 130m), variantes);
    }
}
