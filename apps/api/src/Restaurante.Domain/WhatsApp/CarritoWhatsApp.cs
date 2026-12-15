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

    /// <summary>Paso del cierre del pedido (025/RF-01).</summary>
    public PasoCierreWhatsApp PasoCierre { get; private set; }

    /// <summary>Nombre dado para el pedido; se conserva al reiniciar el cierre (025/RF-02).</summary>
    public string? NombreCliente { get; private set; }

    /// <summary>Versión del último resumen final mostrado; 0 al crear (025/RF-05).</summary>
    public int VersionResumen { get; private set; }

    public static CarritoWhatsApp Crear(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        TelefonoWhatsApp.ExigirE164(telefono);
        return new CarritoWhatsApp(restauranteId, sucursalId, telefono, ahora);
    }

    public bool EstaVigente(DateTimeOffset ahora) => ahora - UltimoCambio < Vigencia;

    /// <summary>Suma <paramref name="cantidad"/> de la variante; sólo un resultado aplicado cambia el carrito.</summary>
    public ResultadoAgregarCarrito Agregar(Guid varianteId, int cantidad, string idMensaje, DateTimeOffset ahora) =>
        Agregar(varianteId, [], cantidad, idMensaje, ahora);

    /// <summary>
    /// Suma <paramref name="cantidad"/> de la variante con ese conjunto de opciones (026/RF-15). Las opciones se
    /// guardan tal cual llegan (ya en orden canónico) y se comparan como conjunto.
    /// </summary>
    public ResultadoAgregarCarrito Agregar(
        Guid varianteId, IReadOnlyList<Guid> opcionIds, int cantidad, string idMensaje, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(opcionIds);
        ArgumentOutOfRangeException.ThrowIfLessThan(cantidad, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cantidad, MaximoPorLinea);

        if (idMensaje == UltimoMensajeAplicado)
            return new ResultadoAgregarCarrito.YaAplicado();

        var existente = _lineas.FirstOrDefault(l => l.VarianteId == varianteId && l.TieneLasOpciones(opcionIds));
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

            _lineas.Add(new LineaCarritoWhatsApp(Id, varianteId, opcionIds.ToArray(), cantidad, _lineas.Count));
            resultado = new ResultadoAgregarCarrito.Agregada();
        }

        UltimoCambio = ahora;
        UltimoMensajeAplicado = idMensaje;
        ReiniciarCierre();
        return resultado;
    }

    public void Vaciar()
    {
        _lineas.Clear();
        UltimoMensajeAplicado = null;
        ReiniciarCierre();
    }

    public void EsperarNombre() => PasoCierre = PasoCierreWhatsApp.EsperandoNombre;

    public void DejarDeEsperarNombre()
    {
        if (PasoCierre == PasoCierreWhatsApp.EsperandoNombre)
            PasoCierre = PasoCierreWhatsApp.Ninguno;
    }

    /// <summary>
    /// Guarda el nombre y el precio unitario visto de cada línea en el resumen final (clave = id de la línea, 026/RF-19);
    /// incrementa la versión.
    /// </summary>
    public void MostrarResumen(string nombre, IReadOnlyDictionary<Guid, decimal> preciosPorLinea)
    {
        ArgumentNullException.ThrowIfNull(nombre);
        ArgumentNullException.ThrowIfNull(preciosPorLinea);

        NombreCliente = nombre;
        foreach (var linea in _lineas)
            linea.FijarPrecioMostrado(preciosPorLinea.TryGetValue(linea.Id, out var precio) ? precio : null);
        VersionResumen++;
        PasoCierre = PasoCierreWhatsApp.ResumenMostrado;
    }

    /// <summary>Vuelve a Ninguno y borra los precios mostrados; conserva el nombre y la versión.</summary>
    public void ReiniciarCierre()
    {
        PasoCierre = PasoCierreWhatsApp.Ninguno;
        foreach (var linea in _lineas)
            linea.FijarPrecioMostrado(null);
    }

    /// <summary>Quita la línea con ese id y reordena; no cambia <see cref="UltimoCambio"/> (026/RF-18).</summary>
    public void Quitar(Guid lineaId)
    {
        if (_lineas.RemoveAll(l => l.Id == lineaId) == 0)
            return;

        for (var i = 0; i < _lineas.Count; i++)
            _lineas[i].FijarOrden(i);
    }

    /// <summary>
    /// Quita la línea con ese id por una edición del cliente (027/RF-06): reordena, reinicia el cierre y registra el
    /// cambio y el mensaje. Devuelve false, sin cambiar nada, si la línea no existe (027/RF-12).
    /// </summary>
    public bool QuitarLinea(Guid lineaId, string idMensaje, DateTimeOffset ahora)
    {
        if (!_lineas.Any(l => l.Id == lineaId))
            return false;

        Quitar(lineaId);
        RegistrarEdicion(idMensaje, ahora);
        return true;
    }

    /// <summary>
    /// Fija la cantidad de la línea (027/RF-08). Fuera de 1..<see cref="MaximoPorLinea"/> lanza; la misma cantidad no
    /// toca nada; una línea inexistente no cambia nada (027/RF-12).
    /// </summary>
    public ResultadoCambiarCantidad CambiarCantidad(
        Guid lineaId, int cantidad, string idMensaje, DateTimeOffset ahora)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cantidad, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cantidad, MaximoPorLinea);

        var linea = _lineas.FirstOrDefault(l => l.Id == lineaId);
        if (linea is null)
            return ResultadoCambiarCantidad.LineaNoEncontrada;
        if (linea.Cantidad == cantidad)
            return ResultadoCambiarCantidad.SinCambio;

        linea.FijarCantidad(cantidad);
        RegistrarEdicion(idMensaje, ahora);
        return ResultadoCambiarCantidad.Cambiada;
    }

    private void RegistrarEdicion(string idMensaje, DateTimeOffset ahora)
    {
        UltimoCambio = ahora;
        UltimoMensajeAplicado = idMensaje;
        ReiniciarCierre();
    }
}
