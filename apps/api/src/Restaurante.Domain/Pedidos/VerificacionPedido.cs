using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Pedidos;

/// <summary>Verificación por código de un pedido web: intentos, reenvíos y vigencia (016/RF-01, RF-07..RF-10).</summary>
public sealed class VerificacionPedido : IEntidadDeSucursal
{
    public const int Intentos = 3;
    public const int Reenvios = 3;
    public static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(10);

    // Requerido por EF Core.
    private VerificacionPedido()
    {
        HashCodigo = Array.Empty<byte>();
        Sal = Array.Empty<byte>();
    }

    private VerificacionPedido(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, string codigo, DateTimeOffset ahora, DateTimeOffset limitePedido)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        PedidoId = pedidoId;
        ReenviosRestantes = Reenvios;
        HashCodigo = Array.Empty<byte>();
        Sal = Array.Empty<byte>();
        NuevoCodigo(codigo, ahora, limitePedido);
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid PedidoId { get; private set; }
    public byte[] HashCodigo { get; private set; }
    public byte[] Sal { get; private set; }
    public DateTimeOffset GeneradoEn { get; private set; }
    public DateTimeOffset VenceEn { get; private set; }
    public int IntentosRestantes { get; private set; }
    public int ReenviosRestantes { get; private set; }
    public bool UltimoEnvioFallido { get; private set; }

    public bool Agotado => IntentosRestantes == 0;

    /// <summary>
    /// Reenvíos que el cliente todavía puede pedir (016/RF-10): tras un envío fallido el siguiente <see cref="Renovar"/>
    /// no descuenta, así que el reenvío fallido no cuenta; nunca más de <see cref="Reenvios"/>.
    /// </summary>
    public int ReenviosDisponibles => Math.Min(Reenvios, ReenviosRestantes + (UltimoEnvioFallido ? 1 : 0));

    public static VerificacionPedido Crear(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, string codigo, DateTimeOffset ahora, DateTimeOffset limitePedido) =>
        new(restauranteId, sucursalId, pedidoId, codigo, ahora, limitePedido);

    /// <summary>Verifica el código: agotado y vencido no descuentan; incorrecto descuenta un intento.</summary>
    public ResultadoVerificacion Verificar(string codigo, DateTimeOffset ahora)
    {
        if (Agotado)
        {
            return ResultadoVerificacion.Agotado;
        }

        if (ahora > VenceEn)
        {
            return ResultadoVerificacion.Vencido;
        }

        if (codigo is not null && CodigoVerificacion.Coincide(codigo, Sal, HashCodigo))
        {
            return ResultadoVerificacion.Correcto;
        }

        IntentosRestantes--;
        return Agotado ? ResultadoVerificacion.Agotado : ResultadoVerificacion.Incorrecto(IntentosRestantes);
    }

    /// <summary>Sustituye el código; consume un reenvío salvo que el último envío haya fallado.</summary>
    public void Renovar(string codigo, DateTimeOffset ahora, DateTimeOffset limitePedido)
    {
        if (!UltimoEnvioFallido)
        {
            if (ReenviosRestantes == 0)
            {
                throw new ReenviosAgotadosException();
            }

            ReenviosRestantes--;
        }

        NuevoCodigo(codigo, ahora, limitePedido);
    }

    public void RegistrarEnvio(bool exito) => UltimoEnvioFallido = !exito;

    private void NuevoCodigo(string codigo, DateTimeOffset ahora, DateTimeOffset limitePedido)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        Sal = CodigoVerificacion.NuevaSal();
        HashCodigo = CodigoVerificacion.Hash(codigo, Sal);
        GeneradoEn = ahora;
        var vence = ahora + Vigencia;
        VenceEn = vence < limitePedido ? vence : limitePedido;
        IntentosRestantes = Intentos;
    }
}
