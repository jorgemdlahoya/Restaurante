using Restaurante.Domain.WhatsApp;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>Persistencia del estado del cierre del carrito de WhatsApp (025/RF-02).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class CarritoWhatsAppCierrePersistenciaTests(PostgresFixture postgres)
{
    private const string Cliente = "+525512345678";
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact(DisplayName = "025/RF-02: guardar y releer conserva PasoCierre, NombreCliente, VersionResumen y PrecioMostrado")]
    public async Task Guardar_y_releer_conserva_el_estado_del_cierre()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "cie-rf02");
        var v1 = Guid.NewGuid();
        var v2 = Guid.NewGuid();
        var carrito = CarritoWhatsApp.Crear(r, s, Cliente, Ahora);
        carrito.Agregar(v1, 2, "m1", Ahora);
        carrito.Agregar(v2, 1, "m2", Ahora);
        carrito.MostrarResumen("Ana María O’Neil", new Dictionary<Guid, decimal> { [carrito.Lineas.Single(l => l.VarianteId == v1).Id] = 130.50m });

        await using (var escritura = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new CarritoWhatsAppRepository(escritura);
            repo.Agregar(carrito);
            await repo.GuardarCambiosAsync(Ct);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = await new CarritoWhatsAppRepository(lectura).ObtenerAsync(Cliente, Ct);

        Assert.NotNull(leido);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, leido.PasoCierre);
        Assert.Equal("Ana María O’Neil", leido.NombreCliente);
        Assert.Equal(1, leido.VersionResumen);
        Assert.Equal(130.50m, leido.Lineas.Single(l => l.VarianteId == v1).PrecioMostrado);
        Assert.Null(leido.Lineas.Single(l => l.VarianteId == v2).PrecioMostrado);
    }
}
