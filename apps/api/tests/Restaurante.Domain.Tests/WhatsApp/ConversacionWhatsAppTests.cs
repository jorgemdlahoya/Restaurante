using Restaurante.Domain.WhatsApp;

namespace Restaurante.Domain.Tests.WhatsApp;

public class ConversacionWhatsAppTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static ConversacionWhatsApp Nueva() =>
        ConversacionWhatsApp.Iniciar(Guid.NewGuid(), Guid.NewGuid(), "+525512345678", Inicio);

    [Fact(DisplayName = "023/RF-14: la conversación sigue vigente a los 29:59 y deja de estarlo a los 30:00")]
    public void EstaVigente_Limite()
    {
        var conversacion = Nueva();

        Assert.True(conversacion.EstaVigente(Inicio.AddMinutes(29).AddSeconds(59)));
        Assert.False(conversacion.EstaVigente(Inicio.AddMinutes(30)));
    }

    [Fact(DisplayName = "023/RF-14: Terminar la deja no vigente y Registrar la reactiva")]
    public void Terminar_Y_Registrar()
    {
        var conversacion = Nueva();
        var categoria = Guid.NewGuid();

        conversacion.Terminar();
        Assert.True(conversacion.Terminada);
        Assert.False(conversacion.EstaVigente(Inicio.AddMinutes(1)));

        conversacion.Registrar(Inicio.AddMinutes(5), categoria);
        Assert.False(conversacion.Terminada);
        Assert.Equal(categoria, conversacion.CategoriaId);
        Assert.Equal(Inicio.AddMinutes(5), conversacion.UltimaActividad);
        Assert.True(conversacion.EstaVigente(Inicio.AddMinutes(34)));
        Assert.False(conversacion.EstaVigente(Inicio.AddMinutes(35)));
    }

    [Fact(DisplayName = "023/RF-14: Iniciar deja la conversación vigente, sin categoría, con la actividad de ahora")]
    public void Iniciar_Estado()
    {
        var conversacion = Nueva();

        Assert.False(conversacion.Terminada);
        Assert.Null(conversacion.CategoriaId);
        Assert.Equal(Inicio, conversacion.UltimaActividad);
        Assert.True(conversacion.EstaVigente(Inicio));
    }

    [Fact(DisplayName = "024/RF-05: EsperarCantidad guarda la variante; Terminar y DejarDeEsperar la borran")]
    public void EsperarCantidad_Ciclo()
    {
        var conversacion = Nueva();
        var variante = Guid.NewGuid();
        Assert.Null(conversacion.VarianteEnEspera);

        conversacion.EsperarCantidad(variante);
        Assert.Equal(variante, conversacion.VarianteEnEspera);

        conversacion.DejarDeEsperar();
        Assert.Null(conversacion.VarianteEnEspera);

        conversacion.EsperarCantidad(variante);
        conversacion.Terminar();
        Assert.Null(conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "023/RF-14: iniciar una conversación con un teléfono no E.164 lanza ArgumentException")]
    public void Iniciar_TelefonoInvalido()
    {
        Assert.Throws<ArgumentException>(() =>
            ConversacionWhatsApp.Iniciar(Guid.NewGuid(), Guid.NewGuid(), "55 1234", Inicio));
    }
}
