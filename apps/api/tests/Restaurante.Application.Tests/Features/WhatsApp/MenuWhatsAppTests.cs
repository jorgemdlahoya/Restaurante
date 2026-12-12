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

    private Task<VistaMenuWhatsApp> CargarAsync() => new MenuWhatsApp(_disponibilidad, _grupos).CargarAsync(CancellationToken.None);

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

    [Fact(DisplayName = "024/RF-02: un grupo obligatorio visible del platillo deja SePuedePedir=false")]
    public async Task GrupoObligatorioDelPlatilloNoPedible()
    {
        var platillo = Platillo(Categoria("Tacos", 1), "Orden", 1);
        Variante(platillo, "Normal", 50m);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(1, 1, 2).Id, platillo.Id, Ahora));

        var resultado = (await CargarAsync()).Categorias.Single().Platillos.Single();

        Assert.False(resultado.SePuedePedir);
        Assert.Empty(resultado.VariantesPedibles);
    }

    [Fact(DisplayName = "024/RF-03: un grupo obligatorio visible de una variante la deja Pedible=false y las demás sí")]
    public async Task GrupoObligatorioDeVarianteSoloLaBloquea()
    {
        var platillo = Platillo(Categoria("Tacos", 1), "Orden", 1);
        var chica = Variante(platillo, "Chica", 50m);
        var grande = Variante(platillo, "Grande", 80m);
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, Grupo(1, 1, 2).Id, grande.Id, Ahora));

        var resultado = (await CargarAsync()).Categorias.Single().Platillos.Single();

        Assert.True(resultado.SePuedePedir);
        Assert.Equal(2, resultado.Variantes.Count);
        Assert.Equal(chica.Id, Assert.Single(resultado.VariantesPedibles).Id);
        Assert.False(resultado.Variantes.Single(v => v.Id == grande.Id).Pedible);
    }

    [Fact(DisplayName = "024/RF-03: si todas las variantes exigen un grupo obligatorio el platillo no se puede pedir")]
    public async Task TodasLasVariantesBloqueadas()
    {
        var platillo = Platillo(Categoria("Tacos", 1), "Orden", 1);
        var unica = Variante(platillo, "Única", 50m);
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, Grupo(2, 3, 3).Id, unica.Id, Ahora));

        var resultado = (await CargarAsync()).Categorias.Single().Platillos.Single();

        Assert.False(resultado.SePuedePedir);
    }

    [Fact(DisplayName = "024/RF-11: una variante agotada no es pedible y un platillo sin variantes a la venta no se puede pedir")]
    public async Task VarianteAgotadaONoALaVentaNoEsPedible()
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
        Assert.Equal(chica.Id, Assert.Single(resultado.VariantesPedibles).Id);
        Assert.True(resultado.SePuedePedir);
    }

    [Fact(DisplayName = "024/RF-02: un grupo obligatorio inactivo o incompleto, o un grupo opcional, no cuenta")]
    public async Task GruposQueNoCuentan()
    {
        var platillo = Platillo(Categoria("Tacos", 1), "Orden", 1);
        var variante = Variante(platillo, "Normal", 50m);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(1, 1, 2, activo: false).Id, platillo.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(2, 3, 1).Id, platillo.Id, Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, Grupo(0, 2, 2).Id, variante.Id, Ahora));

        var resultado = (await CargarAsync()).Categorias.Single().Platillos.Single();

        Assert.True(resultado.SePuedePedir);
        Assert.True(Assert.Single(resultado.Variantes).Pedible);
    }
}
