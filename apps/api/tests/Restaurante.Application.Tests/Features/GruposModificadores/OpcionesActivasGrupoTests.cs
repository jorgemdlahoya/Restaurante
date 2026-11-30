using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.GruposModificadores.CambiarEstadoGrupo;
using Restaurante.Application.Features.GruposModificadores.CrearGrupo;
using Restaurante.Application.Features.GruposModificadores.EditarGrupo;
using Restaurante.Application.Features.GruposModificadores.ListarGrupos;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Tests.Features.GruposModificadores;

public class OpcionesActivasGrupoTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly RelojFijo _reloj = new();

    public OpcionesActivasGrupoTests()
    {
        _opciones = new(_contexto);
        _grupos = new(
            _contexto, new PlatilloRepositoryEnMemoria(_contexto), new VarianteRepositoryEnMemoria(_contexto), _opciones);
    }

    private GrupoModificadores Grupo(string nombre, int minimo = 0, int maximo = 3)
    {
        var grupo = GrupoModificadores.Crear(
            RestauranteId, new DatosGrupoModificadores(nombre, minimo, maximo), _reloj.Ahora);
        _grupos.Agregar(grupo);
        return grupo;
    }

    private OpcionModificador Opcion(Guid grupoId, string nombre, bool activa = true, bool eliminada = false)
    {
        var opcion = OpcionModificador.Crear(
            RestauranteId, grupoId, new DatosOpcionModificador(nombre, 0m, 1), _reloj.Ahora);
        if (!activa)
        {
            opcion.Desactivar();
        }

        if (eliminada)
        {
            opcion.Eliminar(_reloj.Ahora);
        }

        _opciones.Agregar(opcion);
        return opcion;
    }

    private async Task<IReadOnlyList<GrupoModificadoresDto>> ListarAsync() =>
        await new ListarGruposHandler(_grupos).Handle(new ListarGruposQuery(), CancellationToken.None);

    [Fact(DisplayName = "011/RF-13: el catálogo incluye opciones activas y completo")]
    public async Task ElCatalogoIncluyeOpcionesActivasYCompleto()
    {
        var grupo = Grupo("Guisos", minimo: 2);
        Opcion(grupo.Id, "Pollo");
        var segunda = Opcion(grupo.Id, "Res");

        var completo = Assert.Single(await ListarAsync());
        Assert.Equal(2, completo.OpcionesActivas);
        Assert.True(completo.Completo);

        segunda.Desactivar();

        var incompleto = Assert.Single(await ListarAsync());
        Assert.Equal(1, incompleto.OpcionesActivas);
        Assert.False(incompleto.Completo);
    }

    [Fact(DisplayName = "011/RF-13: un grupo sin opciones sale incompleto")]
    public async Task UnGrupoSinOpcionesSaleIncompleto()
    {
        Grupo("Vacío", minimo: 0);

        var dto = Assert.Single(await ListarAsync());

        Assert.Equal(0, dto.OpcionesActivas);
        Assert.False(dto.Completo);
    }

    [Fact(DisplayName = "011/RF-13: las opciones inactivas o eliminadas no cuentan")]
    public async Task LasOpcionesInactivasOEliminadasNoCuentan()
    {
        var grupo = Grupo("Extras", minimo: 1);
        Opcion(grupo.Id, "Activa");
        Opcion(grupo.Id, "Inactiva", activa: false);
        Opcion(grupo.Id, "Eliminada", eliminada: true);

        var dto = Assert.Single(await ListarAsync());

        Assert.Equal(1, dto.OpcionesActivas);
        Assert.True(dto.Completo);
        Assert.Equal(1, await _grupos.ContarOpcionesActivasAsync(grupo.Id, CancellationToken.None));
    }

    [Fact(DisplayName = "011/RF-13: crear, editar y cambiar el estado de un grupo devuelven opcionesActivas y completo")]
    public async Task CrearEditarYCambiarEstadoDevuelvenOpcionesActivasYCompleto()
    {
        var creado = await new CrearGrupoHandler(_grupos, new ComprobadorUnicidadGrupo(_grupos), _reloj, _contexto)
            .Handle(new CrearGrupoCommand(new DatosGrupoDto("Salsas", 1, 2)), CancellationToken.None);
        Assert.Equal(0, creado.OpcionesActivas);
        Assert.False(creado.Completo);

        Opcion(creado.Id, "Verde");

        var editado = await new EditarGrupoHandler(_grupos, new ComprobadorUnicidadGrupo(_grupos))
            .Handle(new EditarGrupoCommand(creado.Id, new DatosGrupoDto("Salsas", 1, 2)), CancellationToken.None);
        Assert.Equal(1, editado.OpcionesActivas);
        Assert.True(editado.Completo);

        var desactivado = await new CambiarEstadoGrupoHandler(_grupos)
            .Handle(new CambiarEstadoGrupoCommand(creado.Id, false), CancellationToken.None);
        Assert.Equal(1, desactivado.OpcionesActivas);
        Assert.True(desactivado.Completo);
    }
}
