using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>
/// Elección de opciones por WhatsApp de punta a punta por la bandeja: tamaño, grupos, cantidad, carrito, cierre, pedido
/// con opciones y ticket (026/RF-07, RF-15, RF-17, RF-19). Los ids de las filas se leen de los mensajes salientes.
/// </summary>
[Collection(ColeccionApi.Nombre)]
public sealed class OpcionesWhatsAppTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525511112222";
    private const string Nombre = "Ana López";
    private const string NombrePlatillo = "Pozole Rojo Especial";

    private readonly FabricaApi _fabrica;
    private readonly ProcesadorBandejaWhatsApp _procesador;
    private readonly Guid _restauranteId;
    private readonly Guid _sucursalId;
    private readonly Platillo _platillo;
    private readonly Variante _grande;
    private readonly OpcionModificador _pollo;
    private readonly OpcionModificador _cerdo;
    private readonly OpcionModificador _res;
    private readonly OpcionModificador _verde;
    private readonly OpcionModificador _roja;
    private int _segundo;
    private int _mensaje;

    public OpcionesWhatsAppTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(new RelojFijo(Ahora));
            },
        };
        var restaurante = _fabrica.SembrarRestaurante("Resto A", "resto-a");
        var sucursal = _fabrica.SembrarSucursal(restaurante.Id, "centro", "Centro");
        _restauranteId = restaurante.Id;
        _sucursalId = sucursal.Id;
        _fabrica.Sucursales.Horarios.AddRange(Enum.GetValues<DiaSemana>()
            .Select(d => HorarioDia.Crear(restaurante.Id, sucursal.Id, d, new TimeOnly(0, 0), new TimeOnly(23, 59))));
        var categoria = Categoria.Crear(restaurante.Id, new DatosCategoria("Caldos", null, 1), Ahora);
        _fabrica.Categorias.Categorias.Add(categoria);
        _platillo = Platillo.Crear(restaurante.Id, categoria.Id, new DatosPlatillo(NombrePlatillo, null, "De la casa", 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(_platillo);
        var chico = Variante.Crear(restaurante.Id, _platillo.Id, new DatosVariante("Chico", 80m, null), Ahora);
        _grande = Variante.Crear(restaurante.Id, _platillo.Id, new DatosVariante("Grande", 100m, null), Ahora);
        _fabrica.Variantes.Variantes.AddRange([chico, _grande]);

        // «Proteína» (elige 2) va con el platillo; «Salsa» (hasta 1) sólo con la variante Grande.
        var proteina = GrupoModificadores.Crear(restaurante.Id, new DatosGrupoModificadores("Proteína", 2, 2), Ahora);
        var salsa = GrupoModificadores.Crear(restaurante.Id, new DatosGrupoModificadores("Salsa", 0, 1), Ahora);
        _fabrica.Grupos.Grupos.AddRange([proteina, salsa]);
        _pollo = Opcion(restaurante.Id, proteina, "Pollo", 0m, 1);
        _cerdo = Opcion(restaurante.Id, proteina, "Cerdo", 10m, 2);
        _res = Opcion(restaurante.Id, proteina, "Res", 15m, 3);
        _verde = Opcion(restaurante.Id, salsa, "Verde", 0m, 1);
        _roja = Opcion(restaurante.Id, salsa, "Roja", 5m, 2);
        _fabrica.Grupos.VinculosPlatillo.Add(GrupoPlatillo.Crear(restaurante.Id, proteina.Id, _platillo.Id, Ahora));
        _fabrica.Grupos.VinculosVariante.Add(GrupoVariante.Crear(restaurante.Id, salsa.Id, _grande.Id, Ahora));

        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"), Aviso);
        _procesador = new ProcesadorBandejaWhatsApp(
            _fabrica.Services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            _fabrica.Services.GetRequiredService<ILogger<ProcesadorBandejaWhatsApp>>());
    }

    public void Dispose() => _fabrica.Dispose();

    private OpcionModificador Opcion(Guid restauranteId, GrupoModificadores grupo, string nombre, decimal extra, int orden)
    {
        var opcion = OpcionModificador.Crear(restauranteId, grupo.Id, new DatosOpcionModificador(nombre, extra, orden), Ahora);
        _fabrica.Opciones.Opciones.Add(opcion);
        return opcion;
    }

    private async Task EnviarAsync(TipoMensajeEntrante tipo, string? texto, string? idRespuesta)
    {
        _fabrica.WhatsAppAlmacen.Bandeja.Add(MensajeEntranteWhatsApp.Crear(
            _restauranteId, _sucursalId, $"wamid.{_mensaje++}", Telefono, Ahora.AddSeconds(_segundo++), tipo, texto, idRespuesta, Ahora));
        Assert.Equal(1, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
    }

    private Task FilaAsync(string id) => EnviarAsync(TipoMensajeEntrante.RespuestaLista, null, id);

    private Task BotonAsync(string id) => EnviarAsync(TipoMensajeEntrante.RespuestaBoton, null, id);

    private Task TextoAsync(string texto) => EnviarAsync(TipoMensajeEntrante.Texto, texto, null);

    /// <summary>Agregar → Grande → «Proteína» (dos opciones) → «Salsa» (la dada, o «Ninguno») → cantidad.</summary>
    private async Task AgregarAsync(int cantidad, OpcionModificador[] proteinas, OpcionModificador? salsa)
    {
        await FilaAsync(PaginadorListasWhatsApp.IdAgregar(_platillo.Id));
        await FilaAsync(PaginadorListasWhatsApp.IdVariante(_grande.Id));
        foreach (var proteina in proteinas)
        {
            await FilaAsync(PaginadorListasWhatsApp.IdOpcion(proteina.Id));
        }

        await FilaAsync(salsa is null ? PaginadorListasWhatsApp.IdListo(_roja.GrupoId) :PaginadorListasWhatsApp.IdOpcion(salsa.Id));
        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_grande.Id, cantidad));
    }

    private async Task<Pedido> ConfirmarAsync()
    {
        await AgregarAsync(2, [_res, _pollo], _roja);
        await TextoAsync("terminar");
        await TextoAsync(Nombre);
        var carrito = Assert.Single(_fabrica.WhatsAppAlmacen.Carritos);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        await BotonAsync(PaginadorListasWhatsApp.IdConfirmar(carrito.Id, carrito.VersionResumen));
        return Assert.Single(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "026/RF-07: Agregar → tamaño → grupo obligatorio «Elige 2» → grupo opcional «Ninguno» → cantidad 2 agrega la línea con sus 2 opciones")]
    public async Task Agregar_con_grupo_obligatorio_y_grupo_opcional_agrega_la_linea_con_sus_opciones()
    {
        await FilaAsync(PaginadorListasWhatsApp.IdAgregar(_platillo.Id));
        await FilaAsync(PaginadorListasWhatsApp.IdVariante(_grande.Id));

        var proteina = UltimaLista();
        Assert.Equal("Proteína: Elige 2", proteina.Cuerpo);
        Assert.Equal("Ver opciones", proteina.Boton);
        Assert.Equal(
            [PaginadorListasWhatsApp.IdOpcion(_pollo.Id), PaginadorListasWhatsApp.IdOpcion(_cerdo.Id), PaginadorListasWhatsApp.IdOpcion(_res.Id)],
            proteina.Filas.Select(f => f.Id).ToArray());

        // Una sola elegida: la lista sigue en el grupo y muestra lo elegido.
        await FilaAsync(PaginadorListasWhatsApp.IdOpcion(_res.Id));
        var parcial = UltimaLista();
        Assert.Equal("Proteína: Elige 2\nLlevas 1: Res", parcial.Cuerpo);
        Assert.Equal(
            [PaginadorListasWhatsApp.IdOpcion(_pollo.Id), PaginadorListasWhatsApp.IdOpcion(_cerdo.Id), PaginadorListasWhatsApp.IdRehacer(_pollo.GrupoId)],
            parcial.Filas.Select(f => f.Id).ToArray());

        // Al llegar al máximo el grupo avanza solo al siguiente: «Salsa», opcional.
        await FilaAsync(PaginadorListasWhatsApp.IdOpcion(_pollo.Id));
        var salsa = UltimaLista();
        Assert.Equal("Salsa: Hasta 1", salsa.Cuerpo);
        Assert.Equal(
            [PaginadorListasWhatsApp.IdOpcion(_verde.Id), PaginadorListasWhatsApp.IdOpcion(_roja.Id), PaginadorListasWhatsApp.IdListo(_roja.GrupoId)],
            salsa.Filas.Select(f => f.Id).ToArray());
        Assert.Equal("Ninguno", salsa.Filas[^1].Titulo);

        await FilaAsync(PaginadorListasWhatsApp.IdListo(_roja.GrupoId));
        var botones = UltimoBotones();
        Assert.Contains(PaginadorListasWhatsApp.IdCantidad(_grande.Id, 2), botones);

        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_grande.Id, 2));

        var carrito = Assert.Single(_fabrica.WhatsAppAlmacen.Carritos);
        var linea = Assert.Single(carrito.Lineas);
        Assert.Equal(_grande.Id, linea.VarianteId);
        Assert.Equal(2, linea.Cantidad);
        // En el orden canónico (por Orden), no en el de elección.
        Assert.Equal([_pollo.Id, _res.Id], linea.OpcionIds.ToArray());
        await TextoAsync("carrito");
        var resumen = _fabrica.WhatsAppAlmacen.Buzon.SelectMany(Cuerpos).Last(c => c.Contains("   + Pollo"));
        Assert.Contains("   + Pollo\n   + Res", resumen);
    }

    [Fact(DisplayName = "026/RF-15: repetir la misma elección suma en la misma línea; otra elección crea otra")]
    public async Task Repetir_la_misma_eleccion_suma_y_otra_crea_otra_linea()
    {
        await AgregarAsync(1, [_pollo, _res], _roja);
        await AgregarAsync(2, [_res, _pollo], _roja);

        var carrito = Assert.Single(_fabrica.WhatsAppAlmacen.Carritos);
        var primera = Assert.Single(carrito.Lineas);
        Assert.Equal(3, primera.Cantidad);

        await AgregarAsync(1, [_pollo, _cerdo], _roja);

        Assert.Equal(2, carrito.Lineas.Count);
        Assert.Equal(3, carrito.Lineas.Single(l => l.OpcionIds.Contains(_res.Id)).Cantidad);
        var otra = carrito.Lineas.Single(l => l.OpcionIds.Contains(_cerdo.Id));
        Assert.Equal(1, otra.Cantidad);
        Assert.Equal([_pollo.Id, _cerdo.Id, _roja.Id], otra.OpcionIds.ToArray());
    }

    [Fact(DisplayName = "026/RF-19: terminar → nombre → confirmar registra el pedido con las opciones y el total con extras; el tablero muestra las opciones de la línea")]
    public async Task Confirmar_registra_el_pedido_con_opciones_y_total_con_extras()
    {
        var pedido = await ConfirmarAsync();

        // 2 × (100 + 0 Pollo + 15 Res + 5 Roja).
        Assert.Equal(240m, pedido.Total);
        var linea = Assert.Single(pedido.Lineas);
        Assert.Equal(2, linea.Cantidad);
        Assert.Equal(240m, linea.Subtotal);
        Assert.Equal(
            [("Proteína", "Pollo", 0m), ("Proteína", "Res", 15m), ("Salsa", "Roja", 5m)],
            linea.Opciones.OrderBy(o => o.Orden).Select(o => (o.NombreGrupo, o.NombreOpcion, o.PrecioExtra)).ToArray());
        Assert.Equal(
            [_pollo.Id, _res.Id, _roja.Id],
            linea.Opciones.OrderBy(o => o.Orden).Select(o => o.OpcionId).ToArray());
        Assert.Empty(_fabrica.WhatsAppAlmacen.Carritos);

        // El tablero de Caja lleva el total con extras; el de Cocina, las opciones de la línea.
        var caja = await LeerAsync(await ClienteDe(Rol.Cajero).GetAsync("/api/r/resto-a/s/centro/tablero/caja"));
        var enCaja = caja.GetProperty("pedidos").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == pedido.Id);
        Assert.Equal(240m, enCaja.GetProperty("total").GetDecimal());
        var cocina = await LeerAsync(await ClienteDe(Rol.Cocinero).GetAsync("/api/r/resto-a/s/centro/tablero/cocina"));
        var enCocina = cocina.GetProperty("pedidos").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == pedido.Id);
        var opciones = enCocina.GetProperty("lineas")[0].GetProperty("opciones").EnumerateArray()
            .Select(o => (o.GetProperty("nombreGrupo").GetString(), o.GetProperty("nombreOpcion").GetString())).ToArray();
        Assert.Equal([("Proteína", "Pollo"), ("Proteína", "Res"), ("Salsa", "Roja")], opciones);
    }

    [Fact(DisplayName = "026/RF-17: el ticket de WhatsApp lista las opciones")]
    public async Task El_ticket_lista_las_opciones()
    {
        await ConfirmarAsync();

        var buzon = _fabrica.WhatsAppAlmacen.Buzon.SelectMany(Cuerpos).ToList();
        var resumen = Assert.Single(buzon, c => c.StartsWith("🧾 Tu pedido en Centro:"));
        Assert.Contains($"2x {NombrePlatillo} (Grande) · $240.00\n   + Pollo\n   + Res\n   + Roja", resumen);
        var ticket = Assert.Single(buzon, c => c.StartsWith("✅ Pedido #1 confirmado"));
        Assert.Contains($"2x {NombrePlatillo} (Grande) · $240.00\n   + Pollo\n   + Res\n   + Roja", ticket);
        Assert.Contains("Total: $240.00", ticket);
    }

    [Fact(DisplayName = "026/RF-13: un toque opc: con el id de una opción de otro restaurante no se elige")]
    public async Task Un_toque_con_una_opcion_de_otro_restaurante_no_se_elige()
    {
        var otro = _fabrica.SembrarRestaurante("Resto B", "resto-b");
        var grupoB = GrupoModificadores.Crear(otro.Id, new DatosGrupoModificadores("Extra B", 1, 1), Ahora);
        _fabrica.Grupos.Grupos.Add(grupoB);
        var opcionB = Opcion(otro.Id, grupoB, "Queso B", 0m, 1);

        await FilaAsync(PaginadorListasWhatsApp.IdAgregar(_platillo.Id));
        await FilaAsync(PaginadorListasWhatsApp.IdVariante(_grande.Id));
        var antes = _fabrica.WhatsAppAlmacen.Buzon.Count;

        await FilaAsync(PaginadorListasWhatsApp.IdOpcion(opcionB.Id));

        Assert.Equal(antes + 1, _fabrica.WhatsAppAlmacen.Buzon.Count);
        var lista = UltimaLista();
        Assert.Equal("Proteína: Elige 2", lista.Cuerpo);
        Assert.DoesNotContain(lista.Filas, f => f.Id == PaginadorListasWhatsApp.IdOpcion(opcionB.Id));
        Assert.Empty(_fabrica.WhatsAppAlmacen.Carritos.SelectMany(c => c.Lineas));

        // La opción ajena no quedó en la elección: dos opciones propias cierran «Proteína» y nada de B llega a la línea.
        await FilaAsync(PaginadorListasWhatsApp.IdOpcion(_pollo.Id));
        await FilaAsync(PaginadorListasWhatsApp.IdOpcion(_res.Id));
        await FilaAsync(PaginadorListasWhatsApp.IdListo(_roja.GrupoId));
        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_grande.Id, 1));
        var linea = Assert.Single(Assert.Single(_fabrica.WhatsAppAlmacen.Carritos).Lineas);
        Assert.Equal([_pollo.Id, _res.Id], linea.OpcionIds.ToArray());
    }

    // ---- lectura del buzón ----

    private (string Cuerpo, string Boton, List<(string Id, string Titulo)> Filas) UltimaLista()
    {
        var mensaje = _fabrica.WhatsAppAlmacen.Buzon.Last(m => m.Tipo == "list");
        using var json = JsonDocument.Parse(mensaje.Contenido);
        var interactivo = json.RootElement.GetProperty("interactive");
        var filas = interactivo.GetProperty("action").GetProperty("sections")[0].GetProperty("rows").EnumerateArray()
            .Select(f => (f.GetProperty("id").GetString()!, f.GetProperty("title").GetString()!)).ToList();
        return (
            interactivo.GetProperty("body").GetProperty("text").GetString()!,
            interactivo.GetProperty("action").GetProperty("button").GetString()!,
            filas);
    }

    private string[] UltimoBotones()
    {
        var mensaje = _fabrica.WhatsAppAlmacen.Buzon.Last(m => m.Tipo == "button");
        using var json = JsonDocument.Parse(mensaje.Contenido);
        return json.RootElement.GetProperty("interactive").GetProperty("action").GetProperty("buttons").EnumerateArray()
            .Select(b => b.GetProperty("reply").GetProperty("id").GetString()!).ToArray();
    }

    private static List<string> Cuerpos(MensajeBuzonWhatsApp mensaje)
    {
        using var json = JsonDocument.Parse(mensaje.Contenido);
        return Textos(json.RootElement).ToList();
    }

    private static IEnumerable<string> Textos(JsonElement elemento)
    {
        switch (elemento.ValueKind)
        {
            case JsonValueKind.String:
                yield return elemento.GetString()!;
                break;
            case JsonValueKind.Object:
                foreach (var propiedad in elemento.EnumerateObject())
                {
                    foreach (var texto in Textos(propiedad.Value))
                    {
                        yield return texto;
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in elemento.EnumerateArray())
                {
                    foreach (var texto in Textos(item))
                    {
                        yield return texto;
                    }
                }

                break;
        }
    }

    private HttpClient ClienteDe(Rol rol)
    {
        var usuario = Usuario.Crear(
            _restauranteId, $"u-{Guid.NewGuid():N}", "sin-hash", rol,
            Usuario.CardinalidadValida(rol, 0) ? [] : [_sucursalId], DateTimeOffset.UtcNow);
        _fabrica.Usuarios.Agregar(usuario);
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", _fabrica.EmitirToken(rol, usuarioId: usuario.Id, restauranteId: _restauranteId));
        return cliente;
    }

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private const string Aviso = """
        {
          "version": "2026-11-10",
          "fechaActualizacion": "2026-11-10",
          "titulo": "Aviso de privacidad",
          "responsable": { "razonSocial": "Resto A SA", "domicilio": "Calle 1", "correoContacto": "p@resto-a.mx" },
          "secciones": [ { "titulo": "Datos", "parrafos": ["Uno"] } ],
          "textoConsentimiento": "Acepto",
          "textoBienvenidaWhatsApp": "Hola"
        }
        """;
}
