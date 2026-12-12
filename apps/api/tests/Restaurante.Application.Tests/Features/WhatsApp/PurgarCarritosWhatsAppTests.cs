using Restaurante.Application.Features.WhatsApp.Carrito;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class PurgarCarritosWhatsAppTests
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static CarritoWhatsApp Carrito(string telefono, TimeSpan antiguedad)
    {
        var carrito = CarritoWhatsApp.Crear(Guid.NewGuid(), Guid.NewGuid(), telefono, Ahora - antiguedad);
        carrito.Agregar(Guid.NewGuid(), 1, "wamid." + telefono, Ahora - antiguedad);
        return carrito;
    }

    [Fact(DisplayName = "024/RF-17: la purga borra los carritos con más de 2 horas sin cambios y conserva los demás")]
    public async Task Borra_los_caducados_y_conserva_los_demas()
    {
        var viejo = Carrito("+525500000001", CarritoWhatsApp.Vigencia + TimeSpan.FromSeconds(1));
        var limite = Carrito("+525500000002", CarritoWhatsApp.Vigencia);
        var reciente = Carrito("+525500000003", TimeSpan.FromMinutes(5));
        var carritos = new CarritosWhatsAppEnMemoria();
        carritos.Carritos.AddRange([viejo, limite, reciente]);
        var manejador = new PurgarCarritosWhatsAppHandler(carritos, new RelojFijo(Ahora));

        var borrados = await manejador.Handle(new PurgarCarritosWhatsAppCommand(), CancellationToken.None);

        Assert.Equal(1, borrados);
        Assert.DoesNotContain(viejo, carritos.Carritos);
        Assert.Contains(limite, carritos.Carritos);
        Assert.Contains(reciente, carritos.Carritos);
    }
}
