using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Pedidos;

/// <summary>Registro de un envío de código por WhatsApp, base del límite por teléfono (016/RF-11).</summary>
public sealed class EnvioCodigo : IEntidadDeSucursal
{
    // Requerido por EF Core.
    private EnvioCodigo()
    {
        Telefono = string.Empty;
    }

    private EnvioCodigo(Guid restauranteId, Guid sucursalId, Guid pedidoId, string telefono, DateTimeOffset enviadoEn, bool exito)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        PedidoId = pedidoId;
        Telefono = telefono;
        EnviadoEn = enviadoEn;
        Exito = exito;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid PedidoId { get; private set; }
    public string Telefono { get; private set; }
    public DateTimeOffset EnviadoEn { get; private set; }
    public bool Exito { get; private set; }

    public static EnvioCodigo Crear(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, string telefono, DateTimeOffset enviadoEn, bool exito)
    {
        if (!Consentimiento.EsTelefonoE164(telefono))
        {
            throw new ArgumentException("El teléfono debe venir normalizado (E.164).", nameof(telefono));
        }

        return new EnvioCodigo(restauranteId, sucursalId, pedidoId, telefono, enviadoEn, exito);
    }
}
