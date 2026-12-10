using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class VerificacionPedidoTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Limite = Inicio.AddMinutes(15);

    private static VerificacionPedido Nueva(string codigo = "1234") =>
        VerificacionPedido.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), codigo, Inicio, Limite);

    [Fact(DisplayName = "016/RF-01: el código vence a los 10 minutos sin pasar del límite del pedido")]
    public void VenceSinPasarDelLimite()
    {
        var normal = Nueva();
        Assert.Equal(Inicio, normal.GeneradoEn);
        Assert.Equal(Inicio.AddMinutes(10), normal.VenceEn);
        Assert.Equal(3, normal.IntentosRestantes);
        Assert.Equal(3, normal.ReenviosRestantes);
        Assert.False(normal.UltimoEnvioFallido);

        var tarde = VerificacionPedido.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "1234",
            Inicio.AddMinutes(12), Limite);
        Assert.Equal(Limite, tarde.VenceEn);
    }

    [Fact(DisplayName = "016/RF-07: un código incorrecto descuenta un intento y el tercero lo agota")]
    public void IncorrectoDescuentaYSeAgota()
    {
        var v = Nueva();
        var r1 = v.Verificar("0000", Inicio.AddMinutes(1));
        Assert.Equal(TipoResultadoVerificacion.Incorrecto, r1.Tipo);
        Assert.Equal(2, r1.IntentosRestantes);
        var r2 = v.Verificar("0000", Inicio.AddMinutes(1));
        Assert.Equal(TipoResultadoVerificacion.Incorrecto, r2.Tipo);
        Assert.Equal(1, r2.IntentosRestantes);
        var r3 = v.Verificar("0000", Inicio.AddMinutes(1));
        Assert.Equal(TipoResultadoVerificacion.Agotado, r3.Tipo);
        Assert.True(v.Agotado);
        Assert.Equal(0, v.IntentosRestantes);

        var r4 = v.Verificar("1234", Inicio.AddMinutes(1));
        Assert.Equal(TipoResultadoVerificacion.Agotado, r4.Tipo);
    }

    [Fact(DisplayName = "016/RF-07: el código correcto da Correcto")]
    public void CorrectoDaCorrecto()
    {
        var v = Nueva();
        Assert.Equal(TipoResultadoVerificacion.Correcto, v.Verificar("1234", Inicio.AddMinutes(1)).Tipo);
    }

    [Fact(DisplayName = "016/RF-08: un código vencido no descuenta intentos")]
    public void VencidoNoDescuenta()
    {
        var v = Nueva();
        var r = v.Verificar("0000", Inicio.AddMinutes(10).AddSeconds(1));
        Assert.Equal(TipoResultadoVerificacion.Vencido, r.Tipo);
        Assert.Equal(3, v.IntentosRestantes);
        Assert.Equal(TipoResultadoVerificacion.Correcto, v.Verificar("1234", Inicio.AddMinutes(10)).Tipo);
    }

    [Fact(DisplayName = "016/RF-09: renovar invalida el código anterior y reinicia intentos y vencimiento")]
    public void RenovarReinicia()
    {
        var v = Nueva("1111");
        v.Verificar("0000", Inicio.AddMinutes(1));
        var ahora = Inicio.AddMinutes(8);
        v.Renovar("2222", ahora, Limite);

        Assert.Equal(3, v.IntentosRestantes);
        Assert.Equal(ahora, v.GeneradoEn);
        Assert.Equal(Limite, v.VenceEn);
        Assert.Equal(2, v.ReenviosRestantes);
        Assert.Equal(TipoResultadoVerificacion.Incorrecto, v.Verificar("1111", ahora).Tipo);
        Assert.Equal(TipoResultadoVerificacion.Correcto, v.Verificar("2222", ahora).Tipo);
    }

    [Fact(DisplayName = "016/RF-10: hay 3 reenvíos y uno tras un envío fallido no se descuenta")]
    public void ReenviosYEnvioFallido()
    {
        var v = Nueva();
        v.RegistrarEnvio(false);
        Assert.True(v.UltimoEnvioFallido);
        v.Renovar("1000", Inicio, Limite);
        Assert.Equal(3, v.ReenviosRestantes);

        v.RegistrarEnvio(true);
        Assert.False(v.UltimoEnvioFallido);
        v.Renovar("2000", Inicio, Limite);
        v.Renovar("3000", Inicio, Limite);
        v.Renovar("4000", Inicio, Limite);
        Assert.Equal(0, v.ReenviosRestantes);
        Assert.Throws<ReenviosAgotadosException>(() => v.Renovar("5000", Inicio, Limite));
    }

    [Fact(DisplayName = "016/RF-10: los reenvíos disponibles no cuentan un reenvío cuyo envío falló")]
    public void ReenviosDisponiblesNoCuentanElFallido()
    {
        var v = Nueva();
        Assert.Equal(3, v.ReenviosDisponibles);

        // Un fallo del primer envío no regala un cuarto reenvío.
        v.RegistrarEnvio(false);
        Assert.Equal(3, v.ReenviosDisponibles);
        v.Renovar("1000", Inicio, Limite);
        v.RegistrarEnvio(true);
        Assert.Equal(3, v.ReenviosDisponibles);

        // Un reenvío fallido no se descuenta.
        v.Renovar("2000", Inicio, Limite);
        v.RegistrarEnvio(false);
        Assert.Equal(3, v.ReenviosDisponibles);
        v.Renovar("3000", Inicio, Limite);
        v.RegistrarEnvio(true);
        Assert.Equal(2, v.ReenviosDisponibles);

        // Con 1 restante, un reenvío fallido deja 1 disponible (el siguiente es gratis).
        v.Renovar("4000", Inicio, Limite);
        v.RegistrarEnvio(true);
        Assert.Equal(1, v.ReenviosDisponibles);
        v.Renovar("5000", Inicio, Limite);
        v.RegistrarEnvio(false);
        Assert.Equal(0, v.ReenviosRestantes);
        Assert.Equal(1, v.ReenviosDisponibles);
        v.Renovar("6000", Inicio, Limite);
        v.RegistrarEnvio(true);
        Assert.Equal(0, v.ReenviosDisponibles);
        Assert.Throws<ReenviosAgotadosException>(() => v.Renovar("7000", Inicio, Limite));
    }
}
