using Restaurante.Domain.Comun;

namespace Restaurante.Domain.WhatsApp;

/// <summary>Carrito de un cliente de WhatsApp en una sucursal (024/RF-07 a RF-09, RF-17).</summary>
public sealed class CarritoWhatsApp : IEntidadDeSucursal
{
    public const int MaximoPorLinea = 99;
    public const int MaximoLineas = 20;
    public static readonly TimeSpan Vigencia = TimeSpan.FromHours(2);

    private readonly List<LineaCarritoWhatsApp> _lineas = [];

    // Requerido por EF Core.
    private CarritoWhatsApp()
    {
        Telefono = string.Empty;
    }

    private CarritoWhatsApp(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        Telefono = telefono;
        UltimoCambio = ahora;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Telefono { get; private set; }
    public DateTimeOffset UltimoCambio { get; private set; }
    public string? UltimoMensajeAplicado { get; private set; }
    public IReadOnlyList<LineaCarritoWhatsApp> Lineas => _lineas;

    public static CarritoWhatsApp Crear(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        TelefonoWhatsApp.ExigirE164(telefono);
        return new CarritoWhatsApp(restauranteId, sucursalId, telefono, ahora);
    }

    public bool EstaVigente(DateTimeOffset ahora) => ahora - UltimoCambio < Vigencia;

    /// <summary>Suma <paramref name="cantidad"/> de la variante; sólo un resultado aplicado cambia el carrito.</summary>
    public ResultadoAgregarCarrito Agregar(Guid varianteId, int cantidad, string idMensaje, DateTimeOffset ahora)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cantidad, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cantidad, MaximoPorLinea);

        if (idMensaje == UltimoMensajeAplicado)
            return new ResultadoAgregarCarrito.YaAplicado();

        var existente = _lineas.FirstOrDefault(l => l.VarianteId == varianteId);
        ResultadoAgregarCarrito resultado;
        if (existente is not null)
        {
            if (existente.Cantidad + cantidad > MaximoPorLinea)
                return new ResultadoAgregarCarrito.ExcedeMaximoPorLinea(existente.Cantidad);

            existente.Sumar(cantidad);
            resultado = new ResultadoAgregarCarrito.Sumada(existente.Cantidad);
        }
        else
        {
            if (_lineas.Count >= MaximoLineas)
                return new ResultadoAgregarCarrito.ExcedeMaximoLineas();

            _lineas.Add(new LineaCarritoWhatsApp(Id, varianteId, cantidad, _lineas.Count));
            resultado = new ResultadoAgregarCarrito.Agregada();
        }

        UltimoCambio = ahora;
        UltimoMensajeAplicado = idMensaje;
        return resultado;
    }

    public void Vaciar()
    {
        _lineas.Clear();
        UltimoMensajeAplicado = null;
    }
}
