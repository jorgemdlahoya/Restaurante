using Restaurante.Application.Features.MenuPublico;
using Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;

namespace Restaurante.Application.Tests.Features.MenuPublico;

public class ObtenerMenuPublicoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly Sucursal _sucursalCentro;
    private readonly Sucursal _sucursalNorte;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidadCentro;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidadNorte;

    public ObtenerMenuPublicoTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        _sucursales = new(_restaurante);
        _sucursalCentro = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        _sucursalNorte = SucursalesDePrueba.Crear(RestauranteId, "norte", "Norte", "N", "+525522222222");
        _sucursales.Sucursales.AddRange([_sucursalCentro, _sucursalNorte]);
        _disponibilidadCentro = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(_sucursalCentro.Id));
        _disponibilidadNorte = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(_sucursalNorte.Id));
    }

    private Categoria Categoria(string nombre, int orden, bool activa = true)
    {
        var categoria = Domain.Menu.Categoria.Crear(RestauranteId, new DatosCategoria(nombre, null, orden), Ahora);
        if (!activa)
        {
            categoria.Desactivar();
        }

        _categorias.Categorias.Add(categoria);
        return categoria;
    }

    private Platillo Platillo(
        Categoria categoria, string nombre, int orden, string? descripcion = null, IReadOnlyList<string>? ingredientes = null)
    {
        var platillo = Domain.Menu.Platillo.Crear(
            RestauranteId, categoria.Id, new DatosPlatillo(nombre, null, descripcion, orden, ingredientes ?? []), Ahora);
        _platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante Variante(Platillo platillo, string nombre, decimal precio)
    {
        var variante = Domain.Menu.Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(nombre, precio, null), Ahora);
        _variantes.Variantes.Add(variante);
        return variante;
    }

    private GrupoModificadores Grupo(int minimo, int maximo, int opcionesActivas, bool activo = true)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Grupo " + Guid.NewGuid().ToString("N")[..8], minimo, maximo), Ahora);
        if (!activo)
        {
            grupo.Desactivar();
        }

        _grupos.Agregar(grupo);
        for (var i = 0; i < opcionesActivas; i++)
        {
            _opciones.Agregar(OpcionModificador.Crear(
                RestauranteId, grupo.Id, new DatosOpcionModificador("Opción " + i, 0m, i + 1), Ahora));
        }

        return grupo;
    }

    private GrupoModificadores GrupoNombrado(string nombre, int minimo, int maximo, params (string Nombre, decimal Extra, int Orden)[] opciones)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, minimo, maximo), Ahora);
        _grupos.Agregar(grupo);
        foreach (var (nombreOpcion, extra, orden) in opciones)
        {
            _opciones.Agregar(OpcionModificador.Crear(
                RestauranteId, grupo.Id, new DatosOpcionModificador(nombreOpcion, extra, orden), Ahora));
        }

        return grupo;
    }

    private Task<MenuPublicoDto> MenuAsync(bool norte = false) =>
        new ObtenerMenuPublicoHandler(
                norte ? _disponibilidadNorte : _disponibilidadCentro,
                _grupos,
                _opciones,
                _sucursales,
                new ContextoSucursalFalso((norte ? _sucursalNorte : _sucursalCentro).Id))
            .Handle(new ObtenerMenuPublicoQuery(), CancellationToken.None);

    [Fact(DisplayName = "012/RF-01: arma categorías y platillos en orden con los campos exactos")]
    public async Task Arma_el_menu_en_orden_con_los_campos_exactos()
    {
        var segunda = Categoria("Antojitos", 2);
        var primera = Categoria("Bebidas", 1);
        var tacos = Platillo(primera, "Tacos", 2, "De la casa");
        var sopa = Platillo(primera, "Sopa", 1);
        var flan = Platillo(segunda, "Flan", 1);
        var unicaTacos = Variante(tacos, "Regular", 50m);
        var unicaSopa = Variante(sopa, "Regular", 30m);
        var unicaFlan = Variante(flan, "Regular", 25m);

        var menu = await MenuAsync();

        Assert.Equal(["Bebidas", "Antojitos"], menu.Categorias.Select(c => c.Nombre));
        Assert.Equal([primera.Id, segunda.Id], menu.Categorias.Select(c => c.Id));
        var bebidas = menu.Categorias[0].Platillos;
        Assert.Equal(["Sopa", "Tacos"], bebidas.Select(p => p.Nombre));
        var tacosDto = bebidas[1];
        Assert.Equal(new MenuPublicoPlatilloDto(tacos.Id, "Tacos", "De la casa", "simple", unicaTacos.Id, 50m, null), tacosDto);
        Assert.Equal(new MenuPublicoPlatilloDto(sopa.Id, "Sopa", null, "simple", unicaSopa.Id, 30m, null), bebidas[0]);
        Assert.Equal([unicaFlan.Id], menu.Categorias[1].Platillos.Select(p => p.VarianteId));
    }

    [Fact(DisplayName = "012/RF-02: lo agotado en una sucursal no sale en ella y sí en otra")]
    public async Task Lo_agotado_no_sale_en_su_sucursal_y_si_en_otra()
    {
        var bebidas = Categoria("Bebidas", 1);
        var postres = Categoria("Postres", 2);
        var sopa = Platillo(bebidas, "Sopa", 1);
        var tacos = Platillo(bebidas, "Tacos", 2);
        var flan = Platillo(postres, "Flan", 1);
        Variante(sopa, "Regular", 30m);
        Variante(tacos, "Regular", 50m);
        Variante(flan, "Regular", 25m);
        _disponibilidadCentro.Agregar(PlatilloAgotado.Crear(RestauranteId, _sucursalCentro.Id, sopa.Id, Guid.NewGuid(), Ahora));
        _disponibilidadCentro.Agregar(PlatilloAgotado.Crear(RestauranteId, _sucursalCentro.Id, flan.Id, Guid.NewGuid(), Ahora));

        var centro = await MenuAsync();
        var norte = await MenuAsync(norte: true);

        Assert.Equal(["Bebidas"], centro.Categorias.Select(c => c.Nombre));
        Assert.Equal(["Tacos"], centro.Categorias[0].Platillos.Select(p => p.Nombre));
        Assert.Equal(["Bebidas", "Postres"], norte.Categorias.Select(c => c.Nombre));
        Assert.Equal(["Sopa", "Tacos"], norte.Categorias[0].Platillos.Select(p => p.Nombre));
    }

    [Fact(DisplayName = "012/RF-05: una sucursal inactiva no tiene menú público")]
    public async Task Una_sucursal_inactiva_no_tiene_menu()
    {
        Variante(Platillo(Categoria("Antojitos", 1), "Tacos", 1), "Regular", 50m);
        _sucursalCentro.Desactivar();

        await Assert.ThrowsAsync<SucursalNoDisponibleException>(() => MenuAsync());
    }

    [Fact(DisplayName = "012/RF-02: una categoría sin platillos a la venta no sale")]
    public async Task Una_categoria_sin_platillos_a_la_venta_no_sale()
    {
        Categoria("Vacía", 1);
        var inactiva = Categoria("Inactiva", 2, activa: false);
        Variante(Platillo(inactiva, "Oculto", 1), "Regular", 10m);
        var sinVariantes = Categoria("Sin variantes", 3);
        Platillo(sinVariantes, "Sin precio", 1);
        var viva = Categoria("Viva", 4);
        Variante(Platillo(viva, "Pan", 1), "Regular", 5m);

        var menu = await MenuAsync();

        Assert.Equal(["Viva"], menu.Categorias.Select(c => c.Nombre));
    }

    [Fact(DisplayName = "012/RF-03: una variante agotada y otra disponible es simple con la disponible")]
    public async Task Una_variante_agotada_y_otra_disponible_es_simple_con_la_disponible()
    {
        var categoria = Categoria("Antojitos", 1);
        var tacos = Platillo(categoria, "Tacos", 1);
        var chica = Variante(tacos, "Chica", 50m);
        var grande = Variante(tacos, "Grande", 80m);
        _disponibilidadCentro.Agregar(VarianteAgotada.Crear(RestauranteId, _sucursalCentro.Id, chica.Id, Guid.NewGuid(), Ahora));

        var platillo = (await MenuAsync()).Categorias[0].Platillos[0];

        Assert.Equal("simple", platillo.Tipo);
        Assert.Equal(grande.Id, platillo.VarianteId);
        Assert.Equal(80m, platillo.Precio);
        Assert.Null(platillo.PrecioDesde);
    }

    [Fact(DisplayName = "012/RF-03: con dos variantes disponibles es configurable con el menor precio")]
    public async Task Con_dos_variantes_disponibles_es_configurable_con_el_menor_precio()
    {
        var categoria = Categoria("Antojitos", 1);
        var tacos = Platillo(categoria, "Tacos", 1);
        Variante(tacos, "Grande", 80m);
        Variante(tacos, "Chica", 50m);

        var platillo = (await MenuAsync()).Categorias[0].Platillos[0];

        Assert.Equal("configurable", platillo.Tipo);
        Assert.Equal(50m, platillo.PrecioDesde);
        Assert.Null(platillo.VarianteId);
        Assert.Null(platillo.Precio);
    }

    [Fact(DisplayName = "012/RF-04: un grupo visible del platillo o de una variante ofrecida lo vuelve configurable")]
    public async Task Un_grupo_visible_lo_vuelve_configurable()
    {
        var categoria = Categoria("Antojitos", 1);
        var conGrupoDePlatillo = Platillo(categoria, "A directo", 1);
        var conGrupoDeVariante = Platillo(categoria, "B por variante", 2);
        Variante(conGrupoDePlatillo, "Regular", 40m);
        var variante = Variante(conGrupoDeVariante, "Regular", 60m);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(0, 2, 1).Id, conGrupoDePlatillo.Id, Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, Grupo(1, 1, 2).Id, variante.Id, Ahora));

        var platillos = (await MenuAsync()).Categorias[0].Platillos;

        Assert.All(platillos, p => Assert.Equal("configurable", p.Tipo));
        Assert.Equal([40m, 60m], platillos.Select(p => p.PrecioDesde));
    }

    [Fact(DisplayName = "012/RF-04: un grupo incompleto, inactivo o de una variante agotada no lo vuelve configurable")]
    public async Task Un_grupo_no_visible_no_lo_vuelve_configurable()
    {
        var categoria = Categoria("Antojitos", 1);
        var incompleto = Platillo(categoria, "Incompleto", 1);
        var inactivo = Platillo(categoria, "Inactivo", 2);
        var agotada = Platillo(categoria, "De variante agotada", 3);
        Variante(incompleto, "Regular", 10m);
        Variante(inactivo, "Regular", 20m);
        var buena = Variante(agotada, "Buena", 30m);
        var mala = Variante(agotada, "Mala", 35m);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(2, 3, 1).Id, incompleto.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, Grupo(0, 2, 2, activo: false).Id, inactivo.Id, Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, Grupo(0, 2, 2).Id, mala.Id, Ahora));
        _disponibilidadCentro.Agregar(VarianteAgotada.Crear(RestauranteId, _sucursalCentro.Id, mala.Id, Guid.NewGuid(), Ahora));

        var platillos = (await MenuAsync()).Categorias[0].Platillos;

        Assert.All(platillos, p => Assert.Equal("simple", p.Tipo));
        Assert.Equal(buena.Id, platillos[2].VarianteId);
    }

    [Fact(DisplayName = "013/RF-01: un configurable trae ingredientes, variantes ofrecidas y grupos")]
    public async Task Un_configurable_trae_ingredientes_variantes_y_grupos()
    {
        var categoria = Categoria("Antojitos", 1);
        var tacos = Platillo(categoria, "Tacos", 1, ingredientes: ["Tortilla", "Carne"]);
        var chica = Variante(tacos, "Chica", 50m);
        var grande = Variante(tacos, "Grande", 80m);
        var salsa = GrupoNombrado("Salsa", 0, 2, ("Verde", 0m, 1), ("Roja", 2.5m, 2));
        var extras = GrupoNombrado("Extras", 1, 1, ("Queso", 10m, 1));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, salsa.Id, tacos.Id, Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, extras.Id, grande.Id, Ahora));
        var simple = Platillo(categoria, "Pan", 2);
        var unica = Variante(simple, "Regular", 5m);

        var platillos = (await MenuAsync()).Categorias[0].Platillos;

        var dto = platillos[0];
        Assert.Equal("configurable", dto.Tipo);
        Assert.Equal(["tortilla", "carne"], dto.Ingredientes!.Select(i => i.ToLowerInvariant()));
        var grupoSalsa = Assert.Single(dto.Grupos!);
        Assert.Equal(salsa.Id, grupoSalsa.Id);
        Assert.Equal(("Salsa", 0, 2, false), (grupoSalsa.Nombre, grupoSalsa.Minimo, grupoSalsa.Maximo, grupoSalsa.EsObligatorio));
        Assert.Equal(["Verde", "Roja"], grupoSalsa.Opciones.Select(o => o.Nombre));
        Assert.Equal([0m, 2.5m], grupoSalsa.Opciones.Select(o => o.PrecioExtra));
        Assert.Equal([chica.Id, grande.Id], dto.Variantes!.Select(v => v.Id));
        Assert.Equal(["Chica", "Grande"], dto.Variantes!.Select(v => v.Nombre));
        Assert.Equal([50m, 80m], dto.Variantes!.Select(v => v.Precio));
        Assert.Empty(dto.Variantes![0].Grupos);
        var grupoExtras = Assert.Single(dto.Variantes![1].Grupos);
        Assert.Equal((extras.Id, "Extras", 1, 1, true), (grupoExtras.Id, grupoExtras.Nombre, grupoExtras.Minimo, grupoExtras.Maximo, grupoExtras.EsObligatorio));
        Assert.Equal("Queso", Assert.Single(grupoExtras.Opciones).Nombre);
        var pan = platillos[1];
        Assert.Equal(new MenuPublicoPlatilloDto(simple.Id, "Pan", null, "simple", unica.Id, 5m, null), pan);
        Assert.Null(pan.Ingredientes);
        Assert.Null(pan.Grupos);
        Assert.Null(pan.Variantes);
    }

    [Fact(DisplayName = "013/RF-02: grupos por nombre y opciones por orden y nombre")]
    public async Task Grupos_por_nombre_y_opciones_por_orden_y_nombre()
    {
        var categoria = Categoria("Antojitos", 1);
        var tacos = Platillo(categoria, "Tacos", 1);
        Variante(tacos, "Chica", 50m);
        Variante(tacos, "Grande", 80m);
        var zeta = GrupoNombrado("Zeta", 0, 3, ("B", 0m, 2), ("a", 0m, 2), ("Z", 0m, 1));
        var alfa = GrupoNombrado("Alfa", 0, 1, ("Uno", 0m, 1));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, zeta.Id, tacos.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, alfa.Id, tacos.Id, Ahora));

        var dto = (await MenuAsync()).Categorias[0].Platillos[0];

        Assert.Equal(["Alfa", "Zeta"], dto.Grupos!.Select(g => g.Nombre));
        Assert.Equal(["Z", "a", "B"], dto.Grupos![1].Opciones.Select(o => o.Nombre));
    }

    [Fact(DisplayName = "013/RF-03: grupos de variantes agotadas, grupos incompletos y opciones inactivas no salen")]
    public async Task Lo_no_visible_no_sale()
    {
        var categoria = Categoria("Antojitos", 1);
        var tacos = Platillo(categoria, "Tacos", 1);
        var chica = Variante(tacos, "Chica", 50m);
        var grande = Variante(tacos, "Grande", 80m);
        var agotada = Variante(tacos, "Agotada", 90m);
        var visible = GrupoNombrado("Visible", 0, 2, ("Activa", 0m, 1));
        var inactivaOpcion = OpcionModificador.Crear(RestauranteId, visible.Id, new DatosOpcionModificador("Inactiva", 0m, 2), Ahora);
        inactivaOpcion.Desactivar();
        _opciones.Agregar(inactivaOpcion);
        var incompleto = GrupoNombrado("Incompleto", 2, 3, ("Sola", 0m, 1));
        var inactivo = GrupoNombrado("Inactivo", 0, 1, ("X", 0m, 1));
        inactivo.Desactivar();
        var deAgotada = GrupoNombrado("De agotada", 0, 1, ("Y", 0m, 1));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, visible.Id, tacos.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, incompleto.Id, tacos.Id, Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, inactivo.Id, tacos.Id, Ahora));
        _grupos.AgregarVinculo(GrupoVariante.Crear(RestauranteId, deAgotada.Id, agotada.Id, Ahora));
        _disponibilidadCentro.Agregar(VarianteAgotada.Crear(RestauranteId, _sucursalCentro.Id, agotada.Id, Guid.NewGuid(), Ahora));

        var dto = (await MenuAsync()).Categorias[0].Platillos[0];

        Assert.Equal([chica.Id, grande.Id], dto.Variantes!.Select(v => v.Id));
        Assert.All(dto.Variantes!, v => Assert.Empty(v.Grupos));
        var grupo = Assert.Single(dto.Grupos!);
        Assert.Equal("Visible", grupo.Nombre);
        Assert.Equal(["Activa"], grupo.Opciones.Select(o => o.Nombre));
    }
}
