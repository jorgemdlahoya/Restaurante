using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class BotEdicionCarritoWhatsAppTests
{
    private const string Telefono = "+525512345678";
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly CarritosWhatsAppEnMemoria _carritos = new();
    private readonly MensajeroWhatsAppEspia _mensajero = new();
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly BotEdicionCarritoWhatsApp _bot;
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly Categoria _categoria;
    private int _mensajes;

    public BotEdicionCarritoWhatsAppTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _categorias = new(_contexto);
        _opciones = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes, _opciones);
        var disponibilidad = new DisponibilidadRepositoryEnMemoria(
            _categorias, _platillos, _variantes, _contexto, new ContextoSucursalFalso(SucursalId));
        var constructor = new ConstructorMenuOfrecido(disponibilidad, _grupos, _opciones);
        _categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(_categoria);
        var resumen = new ResumenCarritoWhatsApp(_platillos, _variantes, constructor);
        var carrito = new BotCarritoWhatsApp(
            _carritos, resumen, _mensajero, _reloj, new BotOpcionesWhatsApp(constructor, _mensajero), constructor);
        _bot = new BotEdicionCarritoWhatsApp(_carritos, resumen, carrito, _mensajero, _reloj);
    }

    private (Platillo Platillo, Variante[] Variantes) Crear(string nombre, params (string Variante, decimal Precio)[] variantes)
    {
        var platillo = Platillo.Crear(RestauranteId, _categoria.Id, new DatosPlatillo(nombre, null, "desc", 1, ["sal"]), Ahora);
        _platillos.Platillos.Add(platillo);
        var creadas = variantes.Select(v => Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(v.Variante, v.Precio, null), Ahora)).ToArray();
        _variantes.Variantes.AddRange(creadas);
        return (platillo, creadas);
    }

    private Guid[] Grupo(Platillo platillo, string nombre, int min, int max, params string[] opciones)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, min, max), Ahora);
        _grupos.Agregar(grupo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, Ahora));
        var orden = 1;
        foreach (var n in opciones)
        {
            _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador(n, 0m, orden++), Ahora));
        }

        var activas = _opciones.ListarActivasDeGruposAsync([grupo.Id], CancellationToken.None).Result;
        return opciones.Select(n => activas.Single(o => o.Nombre == n).Id).ToArray();
    }

    private static VistaMenuWhatsApp Menu(params (Platillo Platillo, Variante[] Variantes)[] platillos) =>
        new([new CategoriaWhatsApp(Guid.NewGuid(), "Cat", null,
            platillos.Select(p => new PlatilloWhatsApp(p.Platillo.Id, p.Platillo.CategoriaId, p.Platillo.Nombre, null, null, [],
                p.Variantes.Select(v => new VarianteWhatsApp(v.Id, v.Nombre, v.Precio)).ToList())).ToList())]);

    private CarritoWhatsApp NuevoCarrito(DateTimeOffset? ultimoCambio = null)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, Telefono, ultimoCambio ?? Ahora);
        _carritos.Agregar(carrito);
        return carrito;
    }

    private void Agregar(CarritoWhatsApp carrito, Variante v, int cantidad, params Guid[] opcionIds) =>
        carrito.Agregar(v.Id, opcionIds, cantidad, $"wamid.carrito.{_mensajes++}", carrito.UltimoCambio);

    private MensajeEntranteWhatsApp Mensaje() =>
        MensajeEntranteWhatsApp.Crear(
            RestauranteId, SucursalId, $"wamid.{_mensajes++}", Telefono, Ahora, TipoMensajeEntrante.RespuestaBoton, null, "x", Ahora);

    private MensajeSalienteWhatsApp Ultimo => _mensajero.Mensajes[^1];

    [Fact(DisplayName = "027/RF-03: Editar carrito con 2 líneas envía la lista \"¿Qué platillo quieres cambiar?\" con el botón \"Elegir platillo\" y filas \"2x Taco\" / \"$90.00 · Pastor, Salsa verde\" en el orden del carrito")]
    public async Task ListaConDosLineas()
    {
        var taco = Crear("Taco", ("Unico", 45m));
        var agua = Crear("Agua", ("Unica", 30m));
        var carne = Grupo(taco.Platillo, "Carne", 1, 1, "Pastor");
        var salsa = Grupo(taco.Platillo, "Salsa", 0, 1, "Salsa verde");
        var carrito = NuevoCarrito();
        Agregar(carrito, taco.Variantes[0], 2, carne[0], salsa[0]);
        Agregar(carrito, agua.Variantes[0], 1);

        await _bot.MostrarLineasAsync(Mensaje(), Menu(taco, agua), 1, CancellationToken.None);

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal("¿Qué platillo quieres cambiar?", lista.Cuerpo);
        Assert.Equal("Elegir platillo", lista.TextoBoton);
        Assert.Equal(2, lista.Filas.Count);
        Assert.Equal(PaginadorListasWhatsApp.IdLinea(carrito.Lineas[0].Id), lista.Filas[0].Id);
        Assert.Equal("2x Taco", lista.Filas[0].Titulo);
        Assert.Equal("$90.00 · Pastor, Salsa verde", lista.Filas[0].Descripcion);
        Assert.Equal(PaginadorListasWhatsApp.IdLinea(carrito.Lineas[1].Id), lista.Filas[1].Id);
        Assert.Equal("1x Agua", lista.Filas[1].Titulo);
        Assert.Equal("$30.00", lista.Filas[1].Descripcion);
    }

    [Fact(DisplayName = "027/RF-03: un título de más de 24 y una descripción de más de 72 caracteres se recortan con TextoWhatsApp.Recortar")]
    public async Task RecortaTituloYDescripcion()
    {
        var largo = Crear(new string('P', 40), ("Unico", 45m));
        var nombres = Enumerable.Range(1, 6).Select(i => new string((char)('a' + i), 20)).ToArray();
        var ids = Grupo(largo.Platillo, "Extras", 0, 6, nombres);
        var carrito = NuevoCarrito();
        Agregar(carrito, largo.Variantes[0], 3, ids);

        await _bot.MostrarLineasAsync(Mensaje(), Menu(largo), 1, CancellationToken.None);

        var fila = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo).Filas.Single();
        Assert.Equal(TextoWhatsApp.Recortar($"3x {new string('P', 40)}", 24), fila.Titulo);
        Assert.Equal(24, fila.Titulo.Length);
        Assert.Equal(TextoWhatsApp.Recortar($"$135.00 · {string.Join(", ", nombres)}", 72), fila.Descripcion);
        Assert.Equal(72, fila.Descripcion!.Length);
    }

    [Fact(DisplayName = "027/RF-04: MostrarLineasAsync con la página 2 de un carrito de 12 líneas envía las líneas 10 a 12 con \"⬅ Volver al inicio\"")]
    public async Task PaginaDos()
    {
        var platillos = Enumerable.Range(1, 12).Select(i => Crear($"Plato {i}", ("Unico", 10m + i))).ToArray();
        var carrito = NuevoCarrito();
        foreach (var p in platillos)
        {
            Agregar(carrito, p.Variantes[0], 1);
        }

        await _bot.MostrarLineasAsync(Mensaje(), Menu(platillos), 2, CancellationToken.None);

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal(4, lista.Filas.Count);
        Assert.Equal(
            new[] { carrito.Lineas[9].Id, carrito.Lineas[10].Id, carrito.Lineas[11].Id }.Select(PaginadorListasWhatsApp.IdLinea),
            lista.Filas.Take(3).Select(f => f.Id));
        Assert.Equal("1x Plato 10", lista.Filas[0].Titulo);
        Assert.Equal("⬅ Volver al inicio", lista.Filas[3].Titulo);
        Assert.Equal(PaginadorListasWhatsApp.IdPaginaLineas(1), lista.Filas[3].Id);
    }

    [Fact(DisplayName = "027/RF-05: tocar una línea envía \"2x Combinado (Grande) · $180.00\\n   + Tinga\\n   + Pastor\\n\\n¿Qué quieres hacer?\" con \"Quitar\" (qtl:), \"Cambiar cantidad\" (cql:) y \"Volver al carrito\" (carrito)")]
    public async Task DetalleDeLinea()
    {
        var combinado = Crear("Combinado", ("Regular", 70m), ("Grande", 90m));
        var carnes = Grupo(combinado.Platillo, "Carnes", 1, 2, "Tinga", "Pastor");
        var carrito = NuevoCarrito();
        Agregar(carrito, combinado.Variantes[1], 2, carnes);
        var linea = carrito.Lineas[0];

        await _bot.MostrarLineaAsync(Mensaje(), Menu(combinado), linea.Id, CancellationToken.None);

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(Ultimo);
        Assert.Equal("2x Combinado (Grande) · $180.00\n   + Tinga\n   + Pastor\n\n¿Qué quieres hacer?", botones.Cuerpo);
        Assert.Equal(
            [PaginadorListasWhatsApp.IdQuitarLinea(linea.Id), PaginadorListasWhatsApp.IdCambiarCantidadLinea(linea.Id), "carrito"],
            botones.Opciones.Select(o => o.Id));
        Assert.Equal(["Quitar", "Cambiar cantidad", "Volver al carrito"], botones.Opciones.Select(o => o.Titulo));
    }

    [Fact(DisplayName = "027/RF-16: una línea que ya no está a la venta sale en la lista con la descripción \"ya no disponible\" y su detalle dice \"· ya no disponible\"")]
    public async Task LineaYaNoDisponible()
    {
        var taco = Crear("Taco", ("Unico", 45m));
        var agua = Crear("Agua", ("Unica", 30m));
        var carrito = NuevoCarrito();
        Agregar(carrito, taco.Variantes[0], 2);
        Agregar(carrito, agua.Variantes[0], 1);
        var menu = Menu(agua);

        await _bot.MostrarLineasAsync(Mensaje(), menu, 1, CancellationToken.None);
        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal("2x Taco", lista.Filas[0].Titulo);
        Assert.Equal("ya no disponible", lista.Filas[0].Descripcion);

        await _bot.MostrarLineaAsync(Mensaje(), menu, carrito.Lineas[0].Id, CancellationToken.None);
        Assert.Equal("2x Taco · ya no disponible\n\n¿Qué quieres hacer?", Assert.IsType<MensajeSalienteWhatsApp.Botones>(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "027/RF-13: Editar carrito con el carrito vacío o caducado responde \"Tu carrito está vacío.\" y la lista de categorías")]
    public async Task CarritoVacioOCaducado()
    {
        var taco = Crear("Taco", ("Unico", 45m));
        var menu = Menu(taco);

        // Sin carrito.
        await _bot.MostrarLineasAsync(Mensaje(), menu, 1, CancellationToken.None);
        AssertVacio(_mensajero.Mensajes);

        // Caducado (más de 2 h sin cambios).
        _mensajero.Enviados.Clear();
        var carrito = NuevoCarrito(Ahora.AddHours(-3));
        Agregar(carrito, taco.Variantes[0], 1);
        await _bot.MostrarLineasAsync(Mensaje(), menu, 1, CancellationToken.None);
        AssertVacio(_mensajero.Mensajes);

        _mensajero.Enviados.Clear();
        await _bot.MostrarLineaAsync(Mensaje(), menu, carrito.Lineas[0].Id, CancellationToken.None);
        AssertVacio(_mensajero.Mensajes);
    }

    private static void AssertVacio(IReadOnlyList<MensajeSalienteWhatsApp> mensajes)
    {
        Assert.Equal(2, mensajes.Count);
        Assert.Equal("Tu carrito está vacío.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(mensajes[0]).Cuerpo);
        Assert.IsType<MensajeSalienteWhatsApp.Lista>(mensajes[1]);
    }

    [Fact(DisplayName = "027/RF-12: tocar edl: de una línea que ya no está responde \"Esa línea ya no está en tu carrito.\" y el resumen del carrito")]
    public async Task LineaYaNoEsta()
    {
        var taco = Crear("Taco", ("Unico", 45m));
        var carrito = NuevoCarrito();
        Agregar(carrito, taco.Variantes[0], 2);

        await _bot.MostrarLineaAsync(Mensaje(), Menu(taco), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(3, _mensajero.Mensajes.Count);
        Assert.Equal("Esa línea ya no está en tu carrito.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Contains("🛒 Tu carrito:\n2x Taco · $90.00", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]).Cuerpo);
        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[2]);
        Assert.Equal(["volver:cats", "editar", "terminar"], botones.Opciones.Select(o => o.Id));
    }

    [Fact(DisplayName = "027/RNF-02: ningún botón pasa de 20 caracteres y ninguna lista de 10 filas")]
    public async Task LimitesDeWhatsApp()
    {
        var platillos = Enumerable.Range(1, 20).Select(i => Crear($"{new string('X', 50)} {i}", ("Unico", 10m))).ToArray();
        var carrito = NuevoCarrito();
        foreach (var p in platillos)
        {
            Agregar(carrito, p.Variantes[0], 1);
        }

        var menu = Menu(platillos);
        foreach (var pagina in new[] { 1, 2, 3 })
        {
            await _bot.MostrarLineasAsync(Mensaje(), menu, pagina, CancellationToken.None);
        }

        await _bot.MostrarLineaAsync(Mensaje(), menu, carrito.Lineas[0].Id, CancellationToken.None);

        foreach (var m in _mensajero.Mensajes)
        {
            switch (m)
            {
                case MensajeSalienteWhatsApp.Lista lista:
                    Assert.True(lista.Filas.Count <= 10);
                    Assert.True(lista.TextoBoton.Length <= 20);
                    Assert.All(lista.Filas, f =>
                    {
                        Assert.True(f.Titulo.Length <= 24);
                        Assert.True((f.Descripcion ?? string.Empty).Length <= 72);
                    });
                    break;
                case MensajeSalienteWhatsApp.Botones botones:
                    Assert.True(botones.Opciones.Count <= 3);
                    Assert.All(botones.Opciones, o => Assert.True(o.Titulo.Length <= 20));
                    break;
            }
        }
    }
}
