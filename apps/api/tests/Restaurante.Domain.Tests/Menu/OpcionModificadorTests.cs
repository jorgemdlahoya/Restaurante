using Restaurante.Domain.Menu;

namespace Restaurante.Domain.Tests.Menu;

public class OpcionModificadorTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid GrupoId = Guid.NewGuid();

    [Fact(DisplayName = "011/RF-02: una opción nueva está activa y con el nombre recortado")]
    public void Crear_OpcionNueva_EstaActivaYRecortaNombre()
    {
        var o = OpcionModificador.Crear(RestauranteId, GrupoId, new DatosOpcionModificador("  Huevo extra ", 10.5m, 1), Ahora);

        Assert.NotEqual(Guid.Empty, o.Id);
        Assert.Equal(RestauranteId, o.RestauranteId);
        Assert.Equal(GrupoId, o.GrupoId);
        Assert.Equal("Huevo extra", o.Nombre);
        Assert.Equal("huevo extra", o.NombreNormalizado);
        Assert.Equal(10.50m, o.PrecioExtra);
        Assert.Equal(1, o.Orden);
        Assert.True(o.Activa);
        Assert.Equal(Ahora, o.CreadaEn);
        Assert.Null(o.EliminadaEn);
    }

    public static TheoryData<string, decimal, int, bool> Datos => new()
    {
        { "", 10m, 1, false },
        { new string('a', 25), 10m, 1, false },
        { "Huevo", -0.01m, 1, false },
        { "Huevo", 100_000m, 1, false },
        { "Huevo", 1.005m, 1, false },
        { "Huevo", 10m, 0, false },
        { "Huevo", 10m, -1, false },
        { new string('a', 24), 10m, 1, true },
        { "Huevo", 0m, 1, true },
        { "Huevo", 99_999.99m, 1, true },
    };

    [Theory(DisplayName = "011/RF-02: Crear y Editar rechazan formatos inválidos")]
    [MemberData(nameof(Datos))]
    public void CrearYEditar_Formato_ValidaORechaza(string nombre, decimal precio, int orden, bool valido)
    {
        var datos = new DatosOpcionModificador(nombre, precio, orden);
        var o = OpcionModificador.Crear(RestauranteId, GrupoId, new DatosOpcionModificador("Huevo", 5m, 2), Ahora);

        if (valido)
        {
            var nueva = OpcionModificador.Crear(RestauranteId, GrupoId, datos, Ahora);
            Assert.Equal(precio, nueva.PrecioExtra);
            o.Editar(datos);
            Assert.Equal(nombre, o.Nombre);
            Assert.Equal(orden, o.Orden);
            return;
        }

        Assert.Throws<ArgumentException>(() => OpcionModificador.Crear(RestauranteId, GrupoId, datos, Ahora));
        Assert.Throws<ArgumentException>(() => o.Editar(datos));
        Assert.Equal("Huevo", o.Nombre);
        Assert.Equal("huevo", o.NombreNormalizado);
        Assert.Equal(5m, o.PrecioExtra);
        Assert.Equal(2, o.Orden);
    }

    [Fact(DisplayName = "011/RF-08: eliminar marca la fecha y conserva los datos")]
    public void Eliminar_MarcaFechaYConservaDatos()
    {
        var o = OpcionModificador.Crear(RestauranteId, GrupoId, new DatosOpcionModificador("Huevo", 5m, 1), Ahora);
        var despues = Ahora.AddDays(1);

        o.Eliminar(despues);

        Assert.Equal(despues, o.EliminadaEn);
        Assert.Equal("Huevo", o.Nombre);
        Assert.Equal(5m, o.PrecioExtra);
        Assert.Equal(GrupoId, o.GrupoId);
    }

    [Fact(DisplayName = "011/RF-08: activar y desactivar cambian el estado")]
    public void ActivarDesactivar_CambiaEstado()
    {
        var o = OpcionModificador.Crear(RestauranteId, GrupoId, new DatosOpcionModificador("Huevo", 5m, 1), Ahora);

        o.Desactivar();
        Assert.False(o.Activa);
        o.Activar();
        Assert.True(o.Activa);
    }
}
