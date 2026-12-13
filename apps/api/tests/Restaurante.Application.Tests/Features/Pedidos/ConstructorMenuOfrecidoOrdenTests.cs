using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Orden de los grupos de una variante en el menú ofrecido (026/RF-03).</summary>
public class ConstructorMenuOfrecidoOrdenTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly Platillo _platillo;
    private readonly Variante _variante;

    public ConstructorMenuOfrecidoOrdenTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        _disponibilidad = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(Guid.NewGuid()));

        var categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(categoria);
        _platillo = Platillo.Crear(RestauranteId, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
        _platillos.Platillos.Add(_platillo);
        _variante = Variante.Crear(RestauranteId, _platillo.Id, new DatosVariante("Regular", 130m, null), Ahora);
        _variantes.Variantes.Add(_variante);
    }

    // Crea grupos con los nombres dados hasta que sus ids queden en orden inverso al de los nombres,
    // para que la prueba demuestre que se ordena por nombre y no por id.
    private List<GrupoModificadores> CrearConIdsInversos(params string[] nombresAscendentes)
    {
        while (true)
        {
            var grupos = nombresAscendentes
                .Select(n => GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(n, 0, 2), Ahora))
                .ToList();
            var ids = grupos.Select(g => g.Id).ToList();
            if (ids.SequenceEqual(ids.OrderByDescending(i => i)))
            {
                foreach (var g in grupos)
                {
                    _grupos.Agregar(g);
                    _opciones.Agregar(OpcionModificador.Crear(RestauranteId, g.Id, new DatosOpcionModificador("Opción", 0m, 1), Ahora));
                }

                return grupos;
            }
        }
    }

    private void VincularPlatillo(GrupoModificadores g) =>
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, g.Id, _platillo.Id, Ahora));

    private void VincularVariante(GrupoModificadores g) =>
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, g.Id, _variante.Id, Ahora));

    private async Task<IReadOnlyList<string>> NombresDeGruposAsync()
    {
        var menu = await new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones).ConstruirAsync(CancellationToken.None);
        return menu.Variantes[_variante.Id].Grupos.Select(g => g.Nombre).ToList();
    }

    [Fact(DisplayName = "026/RF-03: los grupos del platillo van antes que los de la variante y cada nivel por nombre, aunque los ids estén en otro orden")]
    public async Task Grupos_del_platillo_antes_que_los_de_la_variante_cada_nivel_por_nombre()
    {
        var delPlatillo = CrearConIdsInversos("Aderezo", "Bebida", "Carne");
        var deLaVariante = CrearConIdsInversos("Ancla", "Zumo");
        // Vínculos en un orden distinto al alfabético.
        foreach (var g in delPlatillo.AsEnumerable().Reverse()) VincularPlatillo(g);
        foreach (var g in deLaVariante.AsEnumerable().Reverse()) VincularVariante(g);

        var nombres = await NombresDeGruposAsync();

        Assert.Equal(["Aderezo", "Bebida", "Carne", "Ancla", "Zumo"], nombres);
    }

    [Fact(DisplayName = "026/RF-03: un grupo vinculado al platillo y a la variante aparece una vez, en la posición del platillo")]
    public async Task Grupo_en_platillo_y_variante_aparece_una_vez_en_la_posicion_del_platillo()
    {
        var grupos = CrearConIdsInversos("Aderezo", "Bebida", "Carne", "Zumo");
        var (aderezo, bebida, carne, zumo) = (grupos[0], grupos[1], grupos[2], grupos[3]);
        VincularPlatillo(zumo);
        VincularPlatillo(bebida);
        VincularVariante(zumo);
        VincularVariante(carne);
        VincularVariante(aderezo);

        var nombres = await NombresDeGruposAsync();

        // Zumo está en ambos niveles: queda en el del platillo; los de la variante siguen por nombre.
        Assert.Equal(["Bebida", "Zumo", "Aderezo", "Carne"], nombres);
    }
}
