using Restaurante.Application.Features.Disponibilidad.ObtenerDisponibilidad;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Disponibilidad;

public class ObtenerDisponibilidadTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid Centro = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;

    public ObtenerDisponibilidadTests()
    {
        var restaurante = new ContextoRestauranteFalso(RestauranteId);
        _categorias = new(restaurante);
        _platillos = new(restaurante);
        _variantes = new(restaurante);
        _disponibilidad = new(_categorias, _platillos, _variantes, restaurante, new ContextoSucursalFalso(Centro));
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
            RestauranteId, categoria.Id, new DatosPlatillo(nombre, null, null, orden, []), Ahora);
        _platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante Variante(Platillo platillo, string nombre, decimal precio)
    {
        var variante = Domain.Menu.Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(nombre, precio, null), Ahora);
        _variantes.Variantes.Add(variante);
        return variante;
    }

    [Fact(DisplayName = "010/RF-01: arma el árbol en el orden del menú con agotado y agotada")]
    public async Task Arma_el_arbol_en_el_orden_del_menu()
    {
        // Orden invertido respecto del nombre: Bebidas (orden 2) va después de Antojitos (orden 1)... y al revés.
        var postres = Categoria("Antojitos", 2);
        var fuertes = Categoria("Bebidas", 1);
        var vacia = Categoria("Sin platillos", 3);
        var sinVariantes = Categoria("Sólo inactivas", 4);

        var tacos = Platillo(fuertes, "Tacos", 1);
        var sopa = Platillo(fuertes, "Sopa", 2);
        var flan = Platillo(postres, "Flan", 1);
        var fantasma = Platillo(sinVariantes, "Sin variantes activas", 1);
        _ = vacia;

        var grande = Variante(tacos, "Grande", 80m);
        var chica = Variante(tacos, "Chica", 50m);
        var mediana = Variante(tacos, "Mediana", 50m);
        var regular = Variante(sopa, "Regular", 30m);
        var unica = Variante(flan, "Regular", 25m);
        var inactiva = Variante(fantasma, "Regular", 10m);
        inactiva.Desactivar();

        _disponibilidad.Agregar(PlatilloAgotado.Crear(RestauranteId, Centro, sopa.Id, Guid.NewGuid(), Ahora));
        _disponibilidad.Agregar(VarianteAgotada.Crear(RestauranteId, Centro, grande.Id, Guid.NewGuid(), Ahora));
        // Marca de otra sucursal: no cuenta.
        _disponibilidad.Agregar(PlatilloAgotado.Crear(RestauranteId, Guid.NewGuid(), flan.Id, Guid.NewGuid(), Ahora));

        var resultado = await new ObtenerDisponibilidadHandler(_disponibilidad)
            .Handle(new ObtenerDisponibilidadQuery(), CancellationToken.None);

        Assert.Equal(["Bebidas", "Antojitos"], resultado.Categorias.Select(c => c.Nombre));
        var bebidas = resultado.Categorias[0];
        Assert.Equal(["Tacos", "Sopa"], bebidas.Platillos.Select(p => p.Nombre));
        var tacosDto = bebidas.Platillos[0];
        Assert.False(tacosDto.Agotado);
        Assert.Equal(["Chica", "Mediana", "Grande"], tacosDto.Variantes.Select(v => v.Nombre));
        Assert.Equal([chica.Id, mediana.Id, grande.Id], tacosDto.Variantes.Select(v => v.Id));
        Assert.Equal([false, false, true], tacosDto.Variantes.Select(v => v.Agotada));
        var sopaDto = bebidas.Platillos[1];
        Assert.True(sopaDto.Agotado);
        Assert.Equal([regular.Id], sopaDto.Variantes.Select(v => v.Id));
        var antojitos = resultado.Categorias[1];
        Assert.Equal([flan.Id], antojitos.Platillos.Select(p => p.Id));
        Assert.False(antojitos.Platillos[0].Agotado);
        Assert.Equal([unica.Id], antojitos.Platillos[0].Variantes.Select(v => v.Id));
    }

    [Fact(DisplayName = "010/RF-01: el menú sin platillos a la venta devuelve un árbol vacío")]
    public async Task Sin_platillos_devuelve_arbol_vacio()
    {
        Categoria("Vacía", 1);

        var resultado = await new ObtenerDisponibilidadHandler(_disponibilidad)
            .Handle(new ObtenerDisponibilidadQuery(), CancellationToken.None);

        Assert.Empty(resultado.Categorias);
    }
}
