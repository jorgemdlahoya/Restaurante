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

    [Fact(DisplayName = "026/RF-05: EmpezarEleccion fija variante y grupo sin opciones; ElegirOpcion las añade en orden y no repite")]
    public void EmpezarEleccion_Y_ElegirOpcion()
    {
        var conversacion = Nueva();
        var variante = Guid.NewGuid();
        var grupo = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        conversacion.EmpezarEleccion(variante, grupo);
        Assert.Equal(variante, conversacion.VarianteEnEspera);
        Assert.Equal(grupo, conversacion.GrupoEnCurso);
        Assert.Empty(conversacion.OpcionesElegidas);

        conversacion.ElegirOpcion(b);
        conversacion.ElegirOpcion(a);
        conversacion.ElegirOpcion(b);
        Assert.Equal(new[] { b, a }, conversacion.OpcionesElegidas);

        conversacion.EmpezarEleccion(variante, grupo);
        Assert.Empty(conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-06: AvanzarAGrupo cambia el grupo y conserva las opciones; EsperarCantidad deja GrupoEnCurso null y conserva las opciones")]
    public void AvanzarAGrupo_Y_EsperarCantidad()
    {
        var conversacion = Nueva();
        var variante = Guid.NewGuid();
        var grupo2 = Guid.NewGuid();
        var opcion = Guid.NewGuid();
        conversacion.EmpezarEleccion(variante, Guid.NewGuid());
        conversacion.ElegirOpcion(opcion);

        conversacion.AvanzarAGrupo(grupo2);
        Assert.Equal(grupo2, conversacion.GrupoEnCurso);
        Assert.Equal(new[] { opcion }, conversacion.OpcionesElegidas);

        conversacion.EsperarCantidad(variante);
        Assert.Equal(variante, conversacion.VarianteEnEspera);
        Assert.Null(conversacion.GrupoEnCurso);
        Assert.Equal(new[] { opcion }, conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-08: QuitarOpciones quita sólo las indicadas")]
    public void QuitarOpciones_SoloLasIndicadas()
    {
        var conversacion = Nueva();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        conversacion.EmpezarEleccion(Guid.NewGuid(), Guid.NewGuid());
        conversacion.ElegirOpcion(a);
        conversacion.ElegirOpcion(b);
        conversacion.ElegirOpcion(c);

        conversacion.QuitarOpciones(new[] { b, Guid.NewGuid() });

        Assert.Equal(new[] { a, c }, conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-11: DejarDeEsperar y Terminar borran variante, grupo y opciones")]
    public void DejarDeEsperar_Y_Terminar_BorranLaEleccion()
    {
        var conversacion = Nueva();
        conversacion.EmpezarEleccion(Guid.NewGuid(), Guid.NewGuid());
        conversacion.ElegirOpcion(Guid.NewGuid());

        conversacion.DejarDeEsperar();
        Assert.Null(conversacion.VarianteEnEspera);
        Assert.Null(conversacion.GrupoEnCurso);
        Assert.Empty(conversacion.OpcionesElegidas);

        conversacion.EmpezarEleccion(Guid.NewGuid(), Guid.NewGuid());
        conversacion.ElegirOpcion(Guid.NewGuid());
        conversacion.Terminar();
        Assert.Null(conversacion.VarianteEnEspera);
        Assert.Null(conversacion.GrupoEnCurso);
        Assert.Empty(conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "027/RF-07: EsperarCantidadDeLinea fija LineaEnEspera y borra la variante en espera y la elección de opciones")]
    public void EsperarCantidadDeLinea_FijaLineaYBorraLaEleccion()
    {
        var conversacion = Nueva();
        conversacion.EmpezarEleccion(Guid.NewGuid(), Guid.NewGuid());
        conversacion.ElegirOpcion(Guid.NewGuid());
        var linea = Guid.NewGuid();

        conversacion.EsperarCantidadDeLinea(linea);

        Assert.Equal(linea, conversacion.LineaEnEspera);
        Assert.Null(conversacion.VarianteEnEspera);
        Assert.Null(conversacion.GrupoEnCurso);
        Assert.Empty(conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "027/RF-11: DejarDeEsperar, Terminar, EmpezarEleccion y EsperarCantidad borran LineaEnEspera")]
    public void LineaEnEspera_SeBorra()
    {
        var conversacion = Nueva();

        conversacion.EsperarCantidadDeLinea(Guid.NewGuid());
        conversacion.DejarDeEsperar();
        Assert.Null(conversacion.LineaEnEspera);

        conversacion.EsperarCantidadDeLinea(Guid.NewGuid());
        conversacion.Terminar();
        Assert.Null(conversacion.LineaEnEspera);

        conversacion.EsperarCantidadDeLinea(Guid.NewGuid());
        conversacion.EmpezarEleccion(Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(conversacion.LineaEnEspera);

        conversacion.EsperarCantidadDeLinea(Guid.NewGuid());
        conversacion.EsperarCantidad(Guid.NewGuid());
        Assert.Null(conversacion.LineaEnEspera);
    }

    [Fact(DisplayName = "023/RF-14: iniciar una conversación con un teléfono no E.164 lanza ArgumentException")]
    public void Iniciar_TelefonoInvalido()
    {
        Assert.Throws<ArgumentException>(() =>
            ConversacionWhatsApp.Iniciar(Guid.NewGuid(), Guid.NewGuid(), "55 1234", Inicio));
    }
}
