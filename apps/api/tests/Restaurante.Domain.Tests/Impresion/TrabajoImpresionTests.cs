using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Impresion;

public class TrabajoImpresionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    private static Pedido UnPedido()
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Taco", "Único", true, 20m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 20m);
        return Pedido.Crear(Guid.NewGuid(), Guid.NewGuid(), 7, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "Ana López", "+525512345678", new[] { linea }, Guid.NewGuid(), Ahora);
    }

    private static TrabajoImpresion Nuevo() => TrabajoImpresion.Crear(UnPedido(), EstacionImpresion.Cocina, Ahora);

    [Fact(DisplayName = "021/RF-14: un trabajo nuevo está Pendiente, disponible y con 0 intentos")]
    public void TrabajoNuevoPendiente()
    {
        var pedido = UnPedido();

        var t = TrabajoImpresion.Crear(pedido, EstacionImpresion.Mostrador, Ahora);

        Assert.NotEqual(Guid.Empty, t.Id);
        Assert.Equal(pedido.RestauranteId, t.RestauranteId);
        Assert.Equal(pedido.SucursalId, t.SucursalId);
        Assert.Equal(pedido.Id, t.PedidoId);
        Assert.Equal(pedido.Numero, t.NumeroOrden);
        Assert.Equal(EstacionImpresion.Mostrador, t.Estacion);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, t.Estado);
        Assert.Equal(0, t.Intentos);
        Assert.Null(t.DispositivoId);
        Assert.Null(t.ReclamadoEn);
        Assert.Equal(Ahora, t.CreadoEn);
        Assert.Equal(Ahora, t.ActualizadoEn);
        Assert.True(t.EstaDisponible(Ahora));
    }

    [Fact(DisplayName = "021/RF-14: un reclamo de hace 2 minutos sigue vigente y uno de 2 minutos y 1 segundo vence")]
    public void VigenciaDelReclamo()
    {
        Assert.Equal(TimeSpan.FromMinutes(2), TrabajoImpresion.VigenciaReclamo);
        var t = Nuevo();
        t.Reclamar(Guid.NewGuid(), Ahora);

        Assert.False(t.EstaDisponible(Ahora.AddMinutes(2)));
        Assert.True(t.EstaDisponible(Ahora.AddMinutes(2).AddSeconds(1)));
    }

    [Fact(DisplayName = "021/RF-15: Reclamar un trabajo disponible lo pasa a Enviado con dispositivo, hora e intentos 1")]
    public void ReclamarDisponible()
    {
        var t = Nuevo();
        var dispositivo = Guid.NewGuid();
        var luego = Ahora.AddSeconds(30);

        var cambio = t.Reclamar(dispositivo, luego);

        Assert.True(cambio);
        Assert.Equal(EstadoTrabajoImpresion.Enviado, t.Estado);
        Assert.Equal(dispositivo, t.DispositivoId);
        Assert.Equal(luego, t.ReclamadoEn);
        Assert.Equal(luego, t.ActualizadoEn);
        Assert.Equal(1, t.Intentos);
    }

    [Fact(DisplayName = "021/RF-15: Reclamar de nuevo el mismo dispositivo devuelve false y no suma intentos")]
    public void ReclamarDeNuevoMismoDispositivo()
    {
        var t = Nuevo();
        var dispositivo = Guid.NewGuid();
        t.Reclamar(dispositivo, Ahora);

        var cambio = t.Reclamar(dispositivo, Ahora.AddSeconds(10));

        Assert.False(cambio);
        Assert.Equal(1, t.Intentos);
        Assert.Equal(Ahora, t.ReclamadoEn);
    }

    [Fact(DisplayName = "021/RF-16: Reclamar un trabajo Enviado vigente de otro dispositivo lanza TrabajoNoDisponibleException")]
    public void ReclamarVigenteDeOtro()
    {
        var t = Nuevo();
        t.Reclamar(Guid.NewGuid(), Ahora);

        var ex = Assert.Throws<TrabajoNoDisponibleException>(() => t.Reclamar(Guid.NewGuid(), Ahora.AddMinutes(1)));
        Assert.Equal("El trabajo ya lo tomó otro dispositivo.", ex.Message);
    }

    [Fact(DisplayName = "021/RF-16: Reclamar un trabajo Impreso lanza TrabajoNoDisponibleException")]
    public void ReclamarImpreso()
    {
        var t = Nuevo();
        var dispositivo = Guid.NewGuid();
        t.Reclamar(dispositivo, Ahora);
        t.InformarResultado(dispositivo, true, Ahora.AddSeconds(5));

        Assert.Throws<TrabajoNoDisponibleException>(() => t.Reclamar(Guid.NewGuid(), Ahora.AddHours(1)));
        Assert.Throws<TrabajoNoDisponibleException>(() => t.Reclamar(dispositivo, Ahora.AddHours(1)));
    }

    [Fact(DisplayName = "021/RF-15: un reclamo vencido lo puede tomar otro dispositivo y suma un intento")]
    public void ReclamoVencidoLoTomaOtro()
    {
        var t = Nuevo();
        t.Reclamar(Guid.NewGuid(), Ahora);
        var otro = Guid.NewGuid();
        var luego = Ahora.AddMinutes(3);

        var cambio = t.Reclamar(otro, luego);

        Assert.True(cambio);
        Assert.Equal(otro, t.DispositivoId);
        Assert.Equal(luego, t.ReclamadoEn);
        Assert.Equal(2, t.Intentos);
        Assert.Equal(EstadoTrabajoImpresion.Enviado, t.Estado);
    }

    [Fact(DisplayName = "021/RF-17: InformarResultado impreso pasa a Impreso; no impreso pasa a Fallido, disponible otra vez")]
    public void InformarResultado()
    {
        var dispositivo = Guid.NewGuid();
        var impreso = Nuevo();
        impreso.Reclamar(dispositivo, Ahora);
        Assert.True(impreso.InformarResultado(dispositivo, true, Ahora.AddSeconds(5)));
        Assert.Equal(EstadoTrabajoImpresion.Impreso, impreso.Estado);
        Assert.Equal(Ahora.AddSeconds(5), impreso.ActualizadoEn);
        Assert.False(impreso.EstaDisponible(Ahora.AddHours(1)));

        var fallido = Nuevo();
        fallido.Reclamar(dispositivo, Ahora);
        Assert.True(fallido.InformarResultado(dispositivo, false, Ahora.AddSeconds(5)));
        Assert.Equal(EstadoTrabajoImpresion.Fallido, fallido.Estado);
        Assert.True(fallido.EstaDisponible(Ahora.AddSeconds(5)));
    }

    [Fact(DisplayName = "021/RF-17: repetir el mismo resultado devuelve false sin cambios")]
    public void RepetirResultado()
    {
        var dispositivo = Guid.NewGuid();
        var impreso = Nuevo();
        impreso.Reclamar(dispositivo, Ahora);
        impreso.InformarResultado(dispositivo, true, Ahora.AddSeconds(5));
        Assert.False(impreso.InformarResultado(dispositivo, true, Ahora.AddSeconds(9)));
        Assert.Equal(Ahora.AddSeconds(5), impreso.ActualizadoEn);

        var fallido = Nuevo();
        fallido.Reclamar(dispositivo, Ahora);
        fallido.InformarResultado(dispositivo, false, Ahora.AddSeconds(5));
        Assert.False(fallido.InformarResultado(dispositivo, false, Ahora.AddSeconds(9)));
        Assert.Equal(Ahora.AddSeconds(5), fallido.ActualizadoEn);
        Assert.Equal(EstadoTrabajoImpresion.Fallido, fallido.Estado);
    }

    [Fact(DisplayName = "021/RF-17: InformarResultado de otro dispositivo o sobre un Pendiente lanza TrabajoNoReclamadoException")]
    public void InformarSinReclamo()
    {
        var pendiente = Nuevo();
        var ex = Assert.Throws<TrabajoNoReclamadoException>(() => pendiente.InformarResultado(Guid.NewGuid(), true, Ahora));
        Assert.Equal("El trabajo no está reclamado por este dispositivo.", ex.Message);

        var t = Nuevo();
        t.Reclamar(Guid.NewGuid(), Ahora);
        Assert.Throws<TrabajoNoReclamadoException>(() => t.InformarResultado(Guid.NewGuid(), true, Ahora.AddSeconds(1)));
        Assert.Equal(EstadoTrabajoImpresion.Enviado, t.Estado);
    }

    [Fact(DisplayName = "021/RF-17: el resultado de un reclamo vencido que nadie retomó se acepta")]
    public void ResultadoDeReclamoVencido()
    {
        var dispositivo = Guid.NewGuid();
        var t = Nuevo();
        t.Reclamar(dispositivo, Ahora);

        var cambio = t.InformarResultado(dispositivo, true, Ahora.AddMinutes(10));

        Assert.True(cambio);
        Assert.Equal(EstadoTrabajoImpresion.Impreso, t.Estado);
    }

    [Fact(DisplayName = "022/RF-12: descartar un trabajo Pendiente o Fallido lo deja Descartado y devuelve true")]
    public void DescartarPendienteOFallido()
    {
        var pendiente = Nuevo();
        var luego = Ahora.AddSeconds(5);

        Assert.True(pendiente.Descartar(luego));
        Assert.Equal(EstadoTrabajoImpresion.Descartado, pendiente.Estado);
        Assert.Equal(luego, pendiente.ActualizadoEn);

        var dispositivo = Guid.NewGuid();
        var fallido = Nuevo();
        fallido.Reclamar(dispositivo, Ahora);
        fallido.InformarResultado(dispositivo, false, Ahora.AddSeconds(1));
        Assert.Equal(EstadoTrabajoImpresion.Fallido, fallido.Estado);

        Assert.True(fallido.Descartar(Ahora.AddSeconds(2)));
        Assert.Equal(EstadoTrabajoImpresion.Descartado, fallido.Estado);
    }

    [Fact(DisplayName = "022/RF-12: descartar un trabajo Enviado con reclamo vencido (más de 2 minutos) lo deja Descartado")]
    public void DescartarEnviadoVencido()
    {
        var t = Nuevo();
        t.Reclamar(Guid.NewGuid(), Ahora);

        Assert.True(t.Descartar(Ahora.AddMinutes(2).AddSeconds(1)));
        Assert.Equal(EstadoTrabajoImpresion.Descartado, t.Estado);
    }

    [Fact(DisplayName = "022/RF-13: descartar un trabajo Impreso o Enviado vigente no lo cambia y devuelve false")]
    public void DescartarImpresoOEnviadoVigenteNoCambia()
    {
        var dispositivo = Guid.NewGuid();
        var impreso = Nuevo();
        impreso.Reclamar(dispositivo, Ahora);
        impreso.InformarResultado(dispositivo, true, Ahora.AddSeconds(1));
        var actualizadoImpreso = impreso.ActualizadoEn;

        Assert.False(impreso.Descartar(Ahora.AddMinutes(10)));
        Assert.Equal(EstadoTrabajoImpresion.Impreso, impreso.Estado);
        Assert.Equal(actualizadoImpreso, impreso.ActualizadoEn);

        var enviado = Nuevo();
        enviado.Reclamar(dispositivo, Ahora);

        Assert.False(enviado.Descartar(Ahora.AddMinutes(2)));
        Assert.Equal(EstadoTrabajoImpresion.Enviado, enviado.Estado);
        Assert.Equal(dispositivo, enviado.DispositivoId);
        Assert.Equal(Ahora, enviado.ActualizadoEn);
    }

    [Fact(DisplayName = "022/RF-12: descartar un trabajo ya Descartado devuelve false")]
    public void DescartarYaDescartado()
    {
        var t = Nuevo();
        t.Descartar(Ahora);

        Assert.False(t.Descartar(Ahora.AddSeconds(1)));
        Assert.Equal(EstadoTrabajoImpresion.Descartado, t.Estado);
        Assert.Equal(Ahora, t.ActualizadoEn);
    }

    [Fact(DisplayName = "022/RF-12: un trabajo Descartado no está disponible (EstaDisponible false)")]
    public void DescartadoNoEstaDisponible()
    {
        var t = Nuevo();
        t.Descartar(Ahora);

        Assert.False(t.EstaDisponible(Ahora));
        Assert.False(t.EstaDisponible(Ahora.AddHours(1)));
    }

    [Fact(DisplayName = "022/RF-12: PedidoCanceladoException expone el mensaje de cancelación")]
    public void MensajeDePedidoCancelado()
    {
        Assert.Equal("El pedido de este trabajo fue cancelado.", PedidoCanceladoException.Mensaje);
        Assert.Equal(PedidoCanceladoException.Mensaje, new PedidoCanceladoException().Message);
    }

    [Fact(DisplayName = "030/RF-01: CrearReimpresion deja el trabajo Pendiente, de ese pedido y estación, con Intentos 0")]
    public void ReimpresionNacePendiente()
    {
        var pedido = UnPedido();

        var t = TrabajoImpresion.CrearReimpresion(pedido, EstacionImpresion.Mostrador, Guid.NewGuid(), Ahora);

        Assert.NotEqual(Guid.Empty, t.Id);
        Assert.Equal(pedido.Id, t.PedidoId);
        Assert.Equal(pedido.Numero, t.NumeroOrden);
        Assert.Equal(pedido.RestauranteId, t.RestauranteId);
        Assert.Equal(pedido.SucursalId, t.SucursalId);
        Assert.Equal(EstacionImpresion.Mostrador, t.Estacion);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, t.Estado);
        Assert.Equal(0, t.Intentos);
        Assert.Equal(Ahora, t.CreadoEn);
    }

    [Fact(DisplayName = "030/RF-10: el original y la reimpresión del mismo pedido y estación se distinguen por EsReimpresion y empiezan Pendiente")]
    public void OriginalYReimpresionSeDistinguen()
    {
        var pedido = UnPedido();

        var original = TrabajoImpresion.Crear(pedido, EstacionImpresion.Cocina, Ahora);
        var reimpresion = TrabajoImpresion.CrearReimpresion(pedido, EstacionImpresion.Cocina, Guid.NewGuid(), Ahora);

        Assert.Equal(original.PedidoId, reimpresion.PedidoId);
        Assert.Equal(original.Estacion, reimpresion.Estacion);
        Assert.False(original.EsReimpresion);
        Assert.True(reimpresion.EsReimpresion);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, original.Estado);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, reimpresion.Estado);
        Assert.True(original.EstaEsperando());
        Assert.True(reimpresion.EstaEsperando());
        Assert.NotEqual(original.Id, reimpresion.Id);
    }

    [Fact(DisplayName = "030/RF-20: CrearReimpresion marca EsReimpresion y guarda SolicitadoPorUsuarioId; Crear deja false y null")]
    public void ReimpresionGuardaQuienLaPidio()
    {
        var usuario = Guid.NewGuid();

        var reimpresion = TrabajoImpresion.CrearReimpresion(UnPedido(), EstacionImpresion.Cocina, usuario, Ahora);
        var original = Nuevo();

        Assert.True(reimpresion.EsReimpresion);
        Assert.Equal(usuario, reimpresion.SolicitadoPorUsuarioId);
        Assert.False(original.EsReimpresion);
        Assert.Null(original.SolicitadoPorUsuarioId);
    }

    [Theory(DisplayName = "030/RF-01: CrearReimpresion rechaza Ninguna y estaciones combinadas")]
    [InlineData(EstacionImpresion.Ninguna)]
    [InlineData(EstacionImpresion.Mostrador | EstacionImpresion.Cocina)]
    public void ReimpresionRechazaEstacionNoUnica(EstacionImpresion estacion)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TrabajoImpresion.CrearReimpresion(UnPedido(), estacion, Guid.NewGuid(), Ahora));
    }

    [Fact(DisplayName = "030/RF-05: EstaEsperando es cierto en Pendiente y en Enviado con el reclamo vigente y vencido")]
    public void EsperandoEnPendienteOEnviado()
    {
        var t = Nuevo();
        Assert.True(t.EstaEsperando());

        t.Reclamar(Guid.NewGuid(), Ahora);
        Assert.False(t.EstaDisponible(Ahora));
        Assert.True(t.EstaEsperando());

        Assert.True(t.EstaDisponible(Ahora + TrabajoImpresion.VigenciaReclamo + TimeSpan.FromSeconds(1)));
        Assert.True(t.EstaEsperando());
    }

    [Fact(DisplayName = "030/RF-06: EstaEsperando es falso en Fallido, Impreso y Descartado")]
    public void NoEsperandoEnFallidoImpresoODescartado()
    {
        var dispositivo = Guid.NewGuid();
        var fallido = Nuevo();
        fallido.Reclamar(dispositivo, Ahora);
        fallido.InformarResultado(dispositivo, false, Ahora.AddSeconds(1));

        var impreso = Nuevo();
        impreso.Reclamar(dispositivo, Ahora);
        impreso.InformarResultado(dispositivo, true, Ahora.AddSeconds(1));

        var descartado = Nuevo();
        descartado.Descartar(Ahora);

        Assert.False(fallido.EstaEsperando());
        Assert.False(impreso.EstaEsperando());
        Assert.False(descartado.EstaEsperando());
    }
}
