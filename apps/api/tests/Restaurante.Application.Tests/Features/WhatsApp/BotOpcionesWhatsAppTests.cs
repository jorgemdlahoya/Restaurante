using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

/// <summary>Recorrido de los grupos de modificadores por WhatsApp (026/RF-03 a RF-13).</summary>
public class BotOpcionesWhatsAppTests
{
    private const string Telefono = "+525512345678";
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly MensajeroWhatsAppEspia _mensajero = new();
    private readonly BotOpcionesWhatsApp _bot;
    private readonly ConversacionWhatsApp _conversacion = ConversacionWhatsApp.Iniciar(RestauranteId, SucursalId, Telefono, Ahora);
    private readonly Platillo _platillo;
    private readonly Variante _variante;
    private int _mensajes;

    public BotOpcionesWhatsAppTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        _disponibilidad = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(SucursalId));
        _bot = new BotOpcionesWhatsApp(new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones), _mensajero);

        var categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(categoria);
        _platillo = Platillo.Crear(RestauranteId, categoria.Id, new DatosPlatillo("Combinado", null, null, 1, []), Ahora);
        _platillos.Platillos.Add(_platillo);
        _variante = Variante.Crear(RestauranteId, _platillo.Id, new DatosVariante("Regular", 130m, null), Ahora);
        _variantes.Variantes.Add(_variante);
    }

    private GrupoModificadores Grupo(string nombre, int min, int max, params (string Nombre, decimal Extra)[] opciones)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, min, max), Ahora);
        _grupos.Agregar(grupo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, _platillo.Id, Ahora));
        var orden = 1;
        foreach (var (n, extra) in opciones)
        {
            _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador(n, extra, orden++), Ahora));
        }

        return grupo;
    }

    private Guid IdOpcion(GrupoModificadores g, string nombre) =>
        _opciones.ListarActivasDeGruposAsync([g.Id], CancellationToken.None).Result.Single(o => o.Nombre == nombre).Id;

    private MensajeEntranteWhatsApp Mensaje() =>
        MensajeEntranteWhatsApp.Crear(
            RestauranteId, SucursalId, $"wamid.{_mensajes++}", Telefono, Ahora, TipoMensajeEntrante.RespuestaBoton, null, "x", Ahora);

    private MensajeSalienteWhatsApp.Lista UltimaLista => Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[^1]);

    private static string[] Titulos(MensajeSalienteWhatsApp.Lista l) => l.Filas.Select(f => f.Titulo).ToArray();

    private EleccionWhatsApp Eleccion() => EleccionWhatsApp.Desde(_conversacion)!;

    private Task<ResultadoOpciones> Elegir(Guid opcionId) =>
        _bot.ElegirOpcionAsync(Mensaje(), _conversacion, Eleccion(), opcionId, CancellationToken.None);

    private Task<ResultadoOpciones> Listo(Guid? grupoId = null) =>
        _bot.ListoAsync(Mensaje(), _conversacion, Eleccion(), grupoId ?? Eleccion().GrupoEnCurso!.Value, CancellationToken.None);

    private Task<ResultadoOpciones> Rehacer(Guid? grupoId = null) =>
        _bot.VolverAElegirAsync(Mensaje(), _conversacion, Eleccion(), grupoId ?? Eleccion().GrupoEnCurso!.Value, CancellationToken.None);

    private Task<ResultadoOpciones> Pagina(int pagina, Guid? grupoId = null) =>
        _bot.PaginaAsync(Mensaje(), _conversacion, Eleccion(), grupoId ?? Eleccion().GrupoEnCurso!.Value, pagina, CancellationToken.None);

    private Task<bool> Empezar() =>
        _bot.EmpezarAsync(Mensaje(), _conversacion, _variante.Id, CancellationToken.None);

    [Fact(DisplayName = "026/RF-03: variante con grupos → primer grupo; variante sin grupos → EmpezarAsync devuelve false")]
    public async Task Empezar_con_y_sin_grupos()
    {
        Assert.False(await Empezar());
        Assert.Empty(_mensajero.Mensajes);

        var guisos = Grupo("Guisos", 2, 2, ("Tinga", 0m), ("Mole", 0m));
        Assert.True(await Empezar());

        Assert.StartsWith("Guisos:", UltimaLista.Cuerpo);
        var e = Eleccion();
        Assert.Equal(guisos.Id, e.GrupoEnCurso);
        Assert.Empty(e.Opciones);
        Assert.False(e.EsperandoCantidad);
    }

    [Fact(DisplayName = "026/RF-04: cuerpo \"Guisos: Elige 2\", botón \"Ver opciones\", filas con \"+$10.00\" y sin descripción si cuesta 0")]
    public async Task Cuerpo_boton_y_filas()
    {
        var g = Grupo("Guisos", 2, 2, ("Tinga", 0m), ("Mole", 10m));
        await Empezar();

        var lista = UltimaLista;
        Assert.Equal("Guisos: Elige 2", lista.Cuerpo);
        Assert.Equal("Ver opciones", lista.TextoBoton);
        Assert.Equal([$"opc:{IdOpcion(g, "Tinga"):N}", $"opc:{IdOpcion(g, "Mole"):N}"], lista.Filas.Select(f => f.Id));
        Assert.Null(lista.Filas[0].Descripcion);
        Assert.Equal("+$10.00", lista.Filas[1].Descripcion);
    }

    [Fact(DisplayName = "026/RF-05: «Combinado → Elige 2 guisos»: la primera opción reenvía con \"Llevas 1: Tinga\" sin Tinga; la segunda pasa al siguiente grupo")]
    public async Task Elige_dos_y_pasa_al_siguiente_grupo()
    {
        var guisos = Grupo("Guisos", 2, 2, ("Tinga", 0m), ("Mole", 0m), ("Pibil", 0m));
        var salsa = Grupo("Salsa", 1, 1, ("Verde", 0m), ("Roja", 0m));
        await Empezar();

        var r1 = await Elegir(IdOpcion(guisos, "Tinga"));
        Assert.IsType<ResultadoOpciones.Continua>(r1);
        Assert.Equal("Guisos: Elige 2\nLlevas 1: Tinga", UltimaLista.Cuerpo);
        Assert.DoesNotContain("Tinga", Titulos(UltimaLista));
        Assert.Equal([IdOpcion(guisos, "Tinga")], Eleccion().Opciones);

        var r2 = await Elegir(IdOpcion(guisos, "Pibil"));
        Assert.IsType<ResultadoOpciones.Continua>(r2);
        Assert.Equal("Salsa: Elige 1", UltimaLista.Cuerpo);
        Assert.Equal(salsa.Id, Eleccion().GrupoEnCurso);
        Assert.Equal([IdOpcion(guisos, "Tinga"), IdOpcion(guisos, "Pibil")], Eleccion().Opciones);
    }

    [Fact(DisplayName = "026/RF-05: al llegar al máximo del último grupo devuelve PedirCantidad y la conversación espera la cantidad con las opciones")]
    public async Task Ultimo_grupo_pide_cantidad()
    {
        var g = Grupo("Salsa", 1, 1, ("Verde", 0m), ("Roja", 0m));
        await Empezar();

        var r = await Elegir(IdOpcion(g, "Roja"));

        Assert.Equal(new ResultadoOpciones.PedirCantidad(_variante.Id), r);
        Assert.Equal(_variante.Id, _conversacion.VarianteEnEspera);
        Assert.Null(_conversacion.GrupoEnCurso);
        Assert.Equal([IdOpcion(g, "Roja")], _conversacion.OpcionesElegidas);
        Assert.True(Eleccion().EsperandoCantidad);
    }

    [Fact(DisplayName = "026/RF-06: con menos del mínimo no hay \"✅ Listo\"; un grupo opcional muestra \"Ninguno\"; Listo y Ninguno avanzan")]
    public async Task Listo_y_ninguno()
    {
        var extras = Grupo("Extras", 1, 3, ("Queso", 0m), ("Crema", 0m), ("Aguacate", 0m));
        var salsa = Grupo("Salsa", 0, 2, ("Verde", 0m), ("Roja", 0m));
        // Orden de grupos: por nombre → Extras, Salsa.
        await Empezar();
        Assert.DoesNotContain("✅ Listo", Titulos(UltimaLista));
        Assert.DoesNotContain("Ninguno", Titulos(UltimaLista));

        await Elegir(IdOpcion(extras, "Queso"));
        Assert.Contains("✅ Listo", Titulos(UltimaLista));
        Assert.Contains("↩️ Volver a elegir", Titulos(UltimaLista));
        Assert.DoesNotContain("Ninguno", Titulos(UltimaLista));

        await Listo();
        Assert.Equal("Salsa: Hasta 2", UltimaLista.Cuerpo);
        Assert.Contains("Ninguno", Titulos(UltimaLista));
        Assert.DoesNotContain("✅ Listo", Titulos(UltimaLista));
        Assert.Equal(
            PaginadorListasWhatsApp.IdListo(salsa.Id), UltimaLista.Filas.Single(f => f.Titulo == "Ninguno").Id);

        var r = await Listo();
        Assert.Equal(new ResultadoOpciones.PedirCantidad(_variante.Id), r);
        Assert.Equal([IdOpcion(extras, "Queso")], _conversacion.OpcionesElegidas);
        Assert.Equal(_variante.Id, _conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "026/RF-06: grupo \"Hasta 3\" con 2 opciones: tras elegir ambas quedan sólo \"✅ Listo\" y \"↩️ Volver a elegir\"")]
    public async Task Grupo_con_menos_opciones_que_su_maximo()
    {
        var g = Grupo("Extras", 0, 3, ("Queso", 0m), ("Crema", 0m));
        await Empezar();

        await Elegir(IdOpcion(g, "Queso"));
        var r = await Elegir(IdOpcion(g, "Crema"));

        Assert.IsType<ResultadoOpciones.Continua>(r);
        Assert.Equal(["✅ Listo", "↩️ Volver a elegir"], Titulos(UltimaLista));
        Assert.Equal("Extras: Hasta 3\nLlevas 2: Queso, Crema", UltimaLista.Cuerpo);

        var fin = await Listo();
        Assert.IsType<ResultadoOpciones.PedirCantidad>(fin);
    }

    [Fact(DisplayName = "026/RF-08: Volver a elegir borra las del grupo en curso y conserva las de grupos anteriores")]
    public async Task Volver_a_elegir()
    {
        var extras = Grupo("Extras", 1, 1, ("Queso", 0m), ("Crema", 0m));
        var guisos = Grupo("Guisos", 2, 2, ("Tinga", 0m), ("Mole", 0m), ("Pibil", 0m));
        await Empezar();
        await Elegir(IdOpcion(extras, "Queso"));
        await Elegir(IdOpcion(guisos, "Tinga"));
        Assert.Equal("Guisos: Elige 2\nLlevas 1: Tinga", UltimaLista.Cuerpo);

        var r = await Rehacer();

        Assert.IsType<ResultadoOpciones.Continua>(r);
        Assert.Equal("Guisos: Elige 2", UltimaLista.Cuerpo);
        Assert.Equal([IdOpcion(extras, "Queso")], Eleccion().Opciones);
        Assert.Equal(guisos.Id, Eleccion().GrupoEnCurso);
        Assert.Contains("Tinga", Titulos(UltimaLista));
    }

    [Fact(DisplayName = "026/RF-09: Ver más envía la página 2 sin cambiar lo elegido")]
    public async Task Ver_mas_envia_pagina_dos()
    {
        var g = Grupo("Extras", 1, 3, Enumerable.Range(1, 14).Select(i => ($"Opcion {i:00}", 0m)).ToArray());
        await Empezar();
        await Elegir(IdOpcion(g, "Opcion 01"));
        var antes = Eleccion().Opciones.ToList();

        var r = await Pagina(2, g.Id);

        Assert.IsType<ResultadoOpciones.Continua>(r);
        var lista = UltimaLista;
        Assert.Contains("Opcion 14", Titulos(lista));
        Assert.DoesNotContain("Opcion 02", Titulos(lista));
        Assert.Contains("⬅ Volver al inicio", Titulos(lista));
        Assert.True(lista.Filas.Count <= 10);
        Assert.Equal(antes, Eleccion().Opciones);
        Assert.Contains("Llevas 1: Opcion 01", lista.Cuerpo);
    }

    [Fact(DisplayName = "026/RF-10: tocar una opción ya elegida o de otro grupo reenvía la página 1 sin cambios")]
    public async Task Toque_duplicado_o_ajeno_reenvia()
    {
        var extras = Grupo("Extras", 2, 2, ("Queso", 0m), ("Crema", 0m), ("Chile", 0m));
        var salsa = Grupo("Salsa", 1, 1, ("Verde", 0m), ("Roja", 0m));
        await Empezar();
        await Elegir(IdOpcion(extras, "Queso"));
        var enviados = _mensajero.Mensajes.Count;

        var r1 = await Elegir(IdOpcion(extras, "Queso"));
        Assert.IsType<ResultadoOpciones.Continua>(r1);
        Assert.Equal(enviados + 1, _mensajero.Mensajes.Count);
        Assert.Equal("Extras: Elige 2\nLlevas 1: Queso", UltimaLista.Cuerpo);
        Assert.Equal([IdOpcion(extras, "Queso")], Eleccion().Opciones);

        var r2 = await Elegir(IdOpcion(salsa, "Verde"));
        Assert.IsType<ResultadoOpciones.Continua>(r2);
        Assert.Equal("Extras: Elige 2\nLlevas 1: Queso", UltimaLista.Cuerpo);
        Assert.Equal([IdOpcion(extras, "Queso")], Eleccion().Opciones);
        Assert.Equal(extras.Id, Eleccion().GrupoEnCurso);
    }

    [Fact(DisplayName = "026/RF-06: «✅ Listo» y «Ninguno» del grupo en curso siguen avanzando")]
    public async Task Listo_y_ninguno_del_grupo_en_curso_avanzan()
    {
        var extras = Grupo("Extras", 0, 2, ("Queso", 0m), ("Crema", 0m));
        var salsa = Grupo("Salsa", 1, 2, ("Verde", 0m), ("Roja", 0m));
        await Empezar();

        await Listo(extras.Id);
        Assert.Equal(salsa.Id, Eleccion().GrupoEnCurso);

        await Elegir(IdOpcion(salsa, "Verde"));
        var r = await Listo(salsa.Id);
        Assert.Equal(new ResultadoOpciones.PedirCantidad(_variante.Id), r);
        Assert.Equal([IdOpcion(salsa, "Verde")], _conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-10: un «Ninguno» de una lista anterior (doble toque en un grupo opcional) reenvía el grupo opcional en curso sin cerrarlo y sin pedir la cantidad")]
    public async Task Ninguno_de_lista_anterior_reenvia_el_grupo_en_curso()
    {
        var extras = Grupo("Extras", 0, 2, ("Queso", 0m), ("Crema", 0m));
        var salsa = Grupo("Salsa", 0, 2, ("Verde", 0m), ("Roja", 0m));
        await Empezar();
        await Listo(extras.Id);
        Assert.Equal(salsa.Id, Eleccion().GrupoEnCurso);
        var enviados = _mensajero.Mensajes.Count;

        var r = await Listo(extras.Id);

        Assert.IsType<ResultadoOpciones.Continua>(r);
        Assert.Equal(enviados + 1, _mensajero.Mensajes.Count);
        Assert.Equal("Salsa: Hasta 2", UltimaLista.Cuerpo);
        Assert.Equal(PaginadorListasWhatsApp.IdListo(salsa.Id), UltimaLista.Filas.Single(f => f.Titulo == "Ninguno").Id);
        Assert.Equal(salsa.Id, Eleccion().GrupoEnCurso);
        Assert.False(Eleccion().EsperandoCantidad);
        Assert.Empty(_conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-10: un «↩️ Volver a elegir» de una lista anterior no borra lo elegido en el grupo en curso y lo reenvía")]
    public async Task Rehacer_de_lista_anterior_conserva_lo_elegido()
    {
        var extras = Grupo("Extras", 1, 1, ("Queso", 0m), ("Crema", 0m));
        var guisos = Grupo("Guisos", 2, 2, ("Tinga", 0m), ("Mole", 0m), ("Pibil", 0m));
        await Empezar();
        await Elegir(IdOpcion(extras, "Queso"));
        await Elegir(IdOpcion(guisos, "Tinga"));
        var enviados = _mensajero.Mensajes.Count;

        // «Volver a elegir» de la lista de Extras, que ya fue reemplazada por la de Guisos.
        var r = await Rehacer(extras.Id);

        Assert.IsType<ResultadoOpciones.Continua>(r);
        Assert.Equal(enviados + 1, _mensajero.Mensajes.Count);
        Assert.Equal("Guisos: Elige 2\nLlevas 1: Tinga", UltimaLista.Cuerpo);
        Assert.Equal([IdOpcion(extras, "Queso"), IdOpcion(guisos, "Tinga")], Eleccion().Opciones);
        Assert.Equal(guisos.Id, Eleccion().GrupoEnCurso);
    }

    [Fact(DisplayName = "026/RF-10: una página de una lista anterior reenvía la página 1 del grupo en curso")]
    public async Task Pagina_de_lista_anterior_reenvia_pagina_uno()
    {
        var extras = Grupo("Extras", 1, 1, ("Queso", 0m), ("Crema", 0m));
        var guisos = Grupo("Guisos", 1, 3, Enumerable.Range(1, 14).Select(i => ($"Guiso {i:00}", 0m)).ToArray());
        await Empezar();
        await Elegir(IdOpcion(extras, "Queso"));
        var enviados = _mensajero.Mensajes.Count;

        var r = await Pagina(2, extras.Id);

        Assert.IsType<ResultadoOpciones.Continua>(r);
        Assert.Equal(enviados + 1, _mensajero.Mensajes.Count);
        Assert.StartsWith("Guisos:", UltimaLista.Cuerpo);
        Assert.Contains("Guiso 01", Titulos(UltimaLista));
        Assert.DoesNotContain("⬅ Volver al inicio", Titulos(UltimaLista));
        Assert.Equal([IdOpcion(extras, "Queso")], Eleccion().Opciones);
        Assert.Equal(guisos.Id, Eleccion().GrupoEnCurso);
    }

    [Fact(DisplayName = "026/RF-10: con la elección esperando la cantidad, un Listo, Volver a elegir o página de cualquier grupo la vuelve a pedir y conserva las opciones")]
    public async Task Eleccion_esperando_cantidad_con_grupo_viejo_repregunta()
    {
        var g = Grupo("Salsa", 1, 1, ("Verde", 0m), ("Roja", 0m));
        await Empezar();
        await Elegir(IdOpcion(g, "Roja"));

        foreach (var paso in new Func<Task<ResultadoOpciones>>[]
                 {
                     () => _bot.ListoAsync(Mensaje(), _conversacion, Eleccion(), g.Id, CancellationToken.None),
                     () => _bot.VolverAElegirAsync(Mensaje(), _conversacion, Eleccion(), g.Id, CancellationToken.None),
                     () => _bot.PaginaAsync(Mensaje(), _conversacion, Eleccion(), g.Id, 2, CancellationToken.None),
                 })
        {
            Assert.Equal(new ResultadoOpciones.PedirCantidad(_variante.Id), await paso());
            Assert.Equal([IdOpcion(g, "Roja")], _conversacion.OpcionesElegidas);
            Assert.True(Eleccion().EsperandoCantidad);
        }
    }

    [Fact(DisplayName = "026/RF-13: opción elegida que dejó de ofrecerse → \"Eso ya no está disponible.\" y primer grupo con elección vacía; variante fuera del menú → NoDisponible")]
    public async Task Menu_cambiado()
    {
        var extras = Grupo("Extras", 1, 1, ("Queso", 0m), ("Crema", 0m));
        var guisos = Grupo("Guisos", 2, 2, ("Tinga", 0m), ("Mole", 0m), ("Pibil", 0m));
        await Empezar();
        await Elegir(IdOpcion(extras, "Queso"));
        var eleccion = Eleccion();

        // La opción ya elegida se desactiva.
        (await _opciones.ListarActivasDeGruposAsync([extras.Id], CancellationToken.None))
            .Single(o => o.Nombre == "Queso").Desactivar();
        var r = await _bot.ElegirOpcionAsync(Mensaje(), _conversacion, eleccion, IdOpcion(guisos, "Tinga"), CancellationToken.None);

        Assert.IsType<ResultadoOpciones.Continua>(r);
        var ultimos = _mensajero.Mensajes.TakeLast(2).ToList();
        Assert.Equal(new MensajeSalienteWhatsApp.Texto("Eso ya no está disponible."), ultimos[0]);
        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(ultimos[1]);
        Assert.Equal("Extras: Elige 1", lista.Cuerpo);
        Assert.Empty(_conversacion.OpcionesElegidas);
        Assert.Equal(extras.Id, _conversacion.GrupoEnCurso);

        // La variante sale del menú.
        var enviados = _mensajero.Mensajes.Count;
        _variantes.Variantes.Remove(_variante);
        var fuera = await Listo(extras.Id);
        Assert.IsType<ResultadoOpciones.NoDisponible>(fuera);
        Assert.Equal(enviados, _mensajero.Mensajes.Count);
    }
}
