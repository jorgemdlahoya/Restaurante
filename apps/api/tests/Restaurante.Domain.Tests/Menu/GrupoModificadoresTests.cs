using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class GrupoModificadoresTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid RestauranteId = Guid.NewGuid();

    [Fact(DisplayName = "009/RF-02: un grupo nuevo está activo y con el nombre recortado")]
    public void Crear_GrupoNuevo_EstaActivoYRecortaNombre()
    {
        var g = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("  Picoso ", 0, 1), Ahora);

        Assert.NotEqual(Guid.Empty, g.Id);
        Assert.Equal(RestauranteId, g.RestauranteId);
        Assert.Equal("Picoso", g.Nombre);
        Assert.Equal("picoso", g.NombreNormalizado);
        Assert.Equal(0, g.Minimo);
        Assert.Equal(1, g.Maximo);
        Assert.True(g.Activo);
        Assert.Equal(Ahora, g.CreadoEn);
        Assert.Null(g.EliminadaEn);
    }

    public static TheoryData<string, int, int> DatosInvalidos => new()
    {
        { "", 0, 1 },
        { "   ", 0, 1 },
        { new string('a', 25), 0, 1 },
        { "Picoso", 3, 2 },
        { "Picoso", -1, 1 },
        { "Picoso", 0, 0 },
        { "Picoso", 0, 11 },
    };

    [Theory(DisplayName = "009/RF-02: Crear y Editar rechazan nombres o reglas inválidas")]
    [MemberData(nameof(DatosInvalidos))]
    public void CrearYEditar_DatosInvalidos_Lanzan(string nombre, int minimo, int maximo)
    {
        var invalidos = new DatosGrupoModificadores(nombre, minimo, maximo);
        Assert.Throws<ArgumentException>(() => GrupoModificadores.Crear(RestauranteId, invalidos, Ahora));

        var g = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsa", 1, 2), Ahora);
        Assert.Throws<ArgumentException>(() => g.Editar(invalidos));
        Assert.Equal("Salsa", g.Nombre);
        Assert.Equal("salsa", g.NombreNormalizado);
        Assert.Equal(1, g.Minimo);
        Assert.Equal(2, g.Maximo);
    }

    [Fact(DisplayName = "009/RF-02: acepta un nombre de 24 caracteres y Editar lo aplica")]
    public void CrearYEditar_NombreDe24_Acepta()
    {
        var nombre = new string('a', GrupoModificadores.LongitudMaximaNombre);
        var g = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, 0, 1), Ahora);
        Assert.Equal(nombre, g.Nombre);

        g.Editar(new DatosGrupoModificadores("  Término ", 1, 3));
        Assert.Equal("Término", g.Nombre);
        Assert.Equal("término", g.NombreNormalizado);
        Assert.Equal(1, g.Minimo);
        Assert.Equal(3, g.Maximo);
    }

    [Fact(DisplayName = "009/RF-04: es obligatorio sólo si el mínimo es mayor que 0")]
    public void EsObligatorio_SoloConMinimoMayorQueCero()
    {
        var opcional = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("A", 0, 3), Ahora);
        var obligatorio = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("B", 1, 3), Ahora);

        Assert.False(opcional.EsObligatorio);
        Assert.True(obligatorio.EsObligatorio);
    }

    [Fact(DisplayName = "009/RF-07: eliminar marca la fecha y conserva los datos")]
    public void Eliminar_MarcaFechaYConservaDatos()
    {
        var g = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsa", 1, 2), Ahora);
        var despues = Ahora.AddDays(1);

        g.Eliminar(despues);

        Assert.Equal(despues, g.EliminadaEn);
        Assert.Equal("Salsa", g.Nombre);
        Assert.Equal(1, g.Minimo);
        Assert.Equal(2, g.Maximo);
    }

    [Fact(DisplayName = "009/RF-06: desactivar y activar cambian el estado")]
    public void DesactivarYActivar_CambianEstado()
    {
        var g = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsa", 0, 2), Ahora);

        g.Desactivar();
        Assert.False(g.Activo);
        g.Activar();
        Assert.True(g.Activo);
    }
}
