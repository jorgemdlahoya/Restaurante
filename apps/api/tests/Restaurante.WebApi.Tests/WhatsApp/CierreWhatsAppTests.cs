using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>
/// Cierre del pedido por WhatsApp de punta a punta por la bandeja: agregar, terminar, nombre y confirmar, con el pedido
/// en el tablero de Caja, la impresión, el aviso al tablero y el aviso de orden lista (025/RF-07, RF-09, RF-10, RF-18, RF-20).
/// </summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CierreWhatsAppTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525511112222";
    private const string Nombre = "Ana López";
    private const string NombrePlatillo = "Pozole Rojo Especial";
    private const string RutaCaja = "/api/r/resto-a/s/centro/tablero/caja";

    private readonly NotificadorTableroEspia _tablero = new();
    private readonly NotificadorImpresionEspia _impresion = new();
    private readonly FabricaApi _fabrica;
    private readonly ProcesadorBandejaWhatsApp _procesador;
    private readonly Guid _restauranteId;
    private readonly Guid _sucursalId;
    private readonly Variante _variante;
    private int _segundo;

    public CierreWhatsAppTests()
    {
        _fabrica = new FabricaApi
        {
            AjustarServicios = servicios =>
            {
                servicios.RemoveAll<IReloj>();
                servicios.AddSingleton<IReloj>(new RelojFijo(Ahora));
                servicios.RemoveAll<INotificadorTablero>();
                servicios.AddSingleton<INotificadorTablero>(_tablero);
                servicios.RemoveAll<INotificadorImpresion>();
                servicios.AddSingleton<INotificadorImpresion>(_impresion);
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
        var platillo = Platillo.Crear(restaurante.Id, categoria.Id, new DatosPlatillo(NombrePlatillo, null, "De la casa", 1, []), Ahora);
        _fabrica.Platillos.Platillos.Add(platillo);
        _variante = Variante.Crear(restaurante.Id, platillo.Id, new DatosVariante("Regular", 90m, null), Ahora);
        _fabrica.Variantes.Variantes.Add(_variante);
        _fabrica.Impresion.Dispositivos.Add(DispositivoImpresion.Crear(
            restaurante.Id, sucursal.Id, "Barra", AnchoPapel.Mm80,
            EstacionImpresion.Mostrador | EstacionImpresion.Cocina, new string('a', 64), Ahora));
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"), Aviso);
        _procesador = new ProcesadorBandejaWhatsApp(
            _fabrica.Services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            _fabrica.Services.GetRequiredService<ILogger<ProcesadorBandejaWhatsApp>>());
    }

    public void Dispose() => _fabrica.Dispose();

    private void Entrante(string id, TipoMensajeEntrante tipo, string? texto, string? idRespuesta) =>
        _fabrica.WhatsAppAlmacen.Bandeja.Add(MensajeEntranteWhatsApp.Crear(
            _restauranteId, _sucursalId, id, Telefono, Ahora.AddSeconds(_segundo++), tipo, texto, idRespuesta, Ahora));

    /// <summary>Agrega 2 platillos, termina y da el nombre: deja el resumen final mostrado.</summary>
    private async Task LlegarAlResumenAsync()
    {
        Entrante("wamid.1", TipoMensajeEntrante.RespuestaBoton, null, PaginadorListasWhatsApp.IdCantidad(_variante.Id, 2));
        Entrante("wamid.2", TipoMensajeEntrante.Texto, "terminar", null);
        Entrante("wamid.3", TipoMensajeEntrante.Texto, Nombre, null);
        Assert.Equal(3, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
    }

    private void EntranteConfirmar(string idMensaje)
    {
        var carrito = Assert.Single(_fabrica.WhatsAppAlmacen.Carritos);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        // El id sale del carrito guardado, el mismo que llevó el botón del resumen final.
        Entrante(idMensaje, TipoMensajeEntrante.RespuestaBoton, null,
            PaginadorListasWhatsApp.IdConfirmar(carrito.Id, carrito.VersionResumen));
    }

    private async Task<Pedido> ConfirmarAsync()
    {
        await LlegarAlResumenAsync();
        EntranteConfirmar("wamid.4");
        Assert.Equal(1, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
        return Assert.Single(_fabrica.Pedidos.Pedidos);
    }

    [Fact(DisplayName = "025/RF-07: por la bandeja, agregar → terminar → «Ana López» → confirmar deja en el buzón la petición, el resumen final y el ticket con el número 1, y un pedido Confirmada WhatsAppBot con su consentimiento")]
    public async Task Flujo_completo_por_la_bandeja()
    {
        var pedido = await ConfirmarAsync();

        var buzon = _fabrica.WhatsAppAlmacen.Buzon.Select(Cuerpos).ToList();
        var peticion = buzon.FindIndex(c => c.Contains("Para identificar tu pedido al recogerlo, por favor escribe tu nombre."));
        var resumen = buzon.FindIndex(c => c.Any(t => t.StartsWith("🧾 Tu pedido en Centro:")
            && t.Contains($"2x {NombrePlatillo} · $180.00") && t.Contains("A nombre de: Ana López")));
        var ticket = buzon.FindIndex(c => c.Any(t => t.StartsWith("✅ Pedido #1 confirmado")
            && t.Contains("A nombre de: Ana López") && t.Contains($"2x {NombrePlatillo} · $180.00") && t.Contains("Total: $180.00")));
        Assert.True(peticion >= 0, "falta la petición del nombre");
        Assert.True(resumen > peticion, "el resumen final va después de la petición");
        Assert.True(ticket > resumen, "el ticket va después del resumen final");
        // Los botones van en el mensaje siguiente al texto del resumen.
        Assert.Contains(buzon[resumen + 1], t => t == "Confirmar pedido");
        Assert.Contains(buzon[resumen + 1], t => t == "Agregar más");

        Assert.Equal(1, pedido.Numero);
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
        Assert.Equal(CanalPedido.WhatsAppBot, pedido.Canal);
        Assert.Equal(Nombre, pedido.NombreCliente);
        Assert.Equal(Telefono, pedido.TelefonoCliente);
        var consentimiento = Assert.Single(_fabrica.Pedidos.Consentimientos);
        Assert.Equal(pedido.Id, consentimiento.PedidoId);
        Assert.Equal(Telefono, consentimiento.Telefono);
        Assert.Equal(CanalPedido.WhatsAppBot, consentimiento.Canal);
        Assert.Equal("2026-11-10", consentimiento.VersionAviso);
        Assert.Empty(_fabrica.WhatsAppAlmacen.Carritos);
    }

    [Fact(DisplayName = "025/RF-18: el pedido aparece en el tablero de Caja (GET del tablero) con canal WhatsAppBot y crea sus trabajos de impresión")]
    public async Task Pedido_en_el_tablero_de_caja_y_con_trabajos_de_impresion()
    {
        var pedido = await ConfirmarAsync();

        var json = await LeerAsync(await ClienteCaja().GetAsync(RutaCaja));
        var enTablero = json.GetProperty("pedidos").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == pedido.Id);
        Assert.Equal("WhatsAppBot", enTablero.GetProperty("canal").GetString());
        Assert.Equal("Confirmada", enTablero.GetProperty("estado").GetString());
        Assert.Equal(1, enTablero.GetProperty("numero").GetInt32());

        var trabajos = _fabrica.Impresion.Trabajos.Where(t => t.PedidoId == pedido.Id).ToList();
        Assert.Equal(2, trabajos.Count);
        Assert.Equal(
            [EstacionImpresion.Mostrador, EstacionImpresion.Cocina],
            trabajos.Select(t => t.Estacion).Order().ToArray());
        Assert.Equal([pedido.Id], _impresion.Pedidos.ToArray());
    }

    [Fact(DisplayName = "025/RF-09: el notificador del tablero recibe Nuevo para el pedido")]
    public async Task El_tablero_recibe_nuevo()
    {
        await LlegarAlResumenAsync();
        Assert.Empty(_tablero.Avisos);

        EntranteConfirmar("wamid.4");
        await _procesador.ProcesarVueltaAsync(CancellationToken.None);

        var pedido = Assert.Single(_fabrica.Pedidos.Pedidos);
        var aviso = Assert.Single(_tablero.Avisos);
        Assert.Equal((_restauranteId, _sucursalId, pedido.Id, TipoCambioTablero.Nuevo), aviso);
    }

    [Fact(DisplayName = "025/RF-10: el mismo «Confirmar» procesado dos veces (reintento tras un fallo del envío del ticket) deja un solo pedido y reenvía el ticket")]
    public async Task Reintento_tras_fallo_del_ticket_deja_un_pedido_y_reenvia_el_ticket()
    {
        await LlegarAlResumenAsync();
        EntranteConfirmar("wamid.4");
        var buzonAntes = _fabrica.WhatsAppAlmacen.Buzon.Count;

        // El buzón falla al guardar el ticket: el pedido ya se registró y el mensaje queda Pendiente.
        _fabrica.WhatsAppAlmacen.TelefonosQueFallan.Add(Telefono);
        Assert.Equal(0, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        var confirmar = _fabrica.WhatsAppAlmacen.Bandeja.Single(m => m.IdWhatsApp == "wamid.4");
        Assert.Equal(EstadoMensajeEntrante.Pendiente, confirmar.Estado);
        Assert.Equal(1, confirmar.Intentos);
        var pedido = Assert.Single(_fabrica.Pedidos.Pedidos);
        Assert.Equal(buzonAntes, _fabrica.WhatsAppAlmacen.Buzon.Count);
        Assert.DoesNotContain(_fabrica.WhatsAppAlmacen.Buzon, m => Cuerpos(m).Any(c => c.StartsWith("✅ Pedido")));

        // Vuelve el buzón: el procesador reintenta el mismo mensaje.
        _fabrica.WhatsAppAlmacen.TelefonosQueFallan.Clear();
        Assert.Equal(1, await _procesador.ProcesarVueltaAsync(CancellationToken.None));

        Assert.Equal(pedido.Id, Assert.Single(_fabrica.Pedidos.Pedidos).Id);
        Assert.Single(_fabrica.Pedidos.Consentimientos);
        Assert.Equal(2, _fabrica.Impresion.Trabajos.Count);
        Assert.Equal(EstadoMensajeEntrante.Procesado, confirmar.Estado);
        var tickets = _fabrica.WhatsAppAlmacen.Buzon
            .SelectMany(Cuerpos).Where(c => c.StartsWith("✅ Pedido #1 confirmado")).ToList();
        Assert.Single(tickets);
        Assert.Contains("A nombre de: Ana López", tickets[0]);
        Assert.Single(_tablero.Avisos);
    }

    [Fact(DisplayName = "025/RF-20: marcar lista el pedido de WhatsApp desde Caja envía el aviso de la 020 al teléfono del cliente")]
    public async Task Marcar_lista_envia_el_aviso_de_la_020()
    {
        var pedido = await ConfirmarAsync();
        // Confirmada → EnPreparacion → lista, como lo haría el tablero.
        var cocina = ClienteDe(Rol.Cocinero);
        var preparar = await cocina.PostAsync($"/api/r/resto-a/s/centro/tablero/pedidos/{pedido.Id}/preparacion", null);
        Assert.Equal(HttpStatusCode.OK, preparar.StatusCode);
        Assert.Empty(_fabrica.WhatsApp.Mensajes);

        var lista = await cocina.PostAsync($"/api/r/resto-a/s/centro/tablero/pedidos/{pedido.Id}/lista", null);

        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        var mensaje = Assert.Single(_fabrica.WhatsApp.Mensajes);
        Assert.Equal(Telefono, mensaje.TelefonoCliente);
        Assert.Equal("¡Hola Ana López! Tu orden #1 está lista. Ya puedes pasar a recogerla.", mensaje.Texto);
    }

    private HttpClient ClienteCaja() => ClienteDe(Rol.Cajero);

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

    private sealed class NotificadorTableroEspia : INotificadorTablero
    {
        private readonly ConcurrentQueue<(Guid, Guid, Guid, TipoCambioTablero)> _avisos = new();

        public IReadOnlyCollection<(Guid Restaurante, Guid Sucursal, Guid Pedido, TipoCambioTablero Tipo)> Avisos => [.. _avisos];

        public Task PedidoCambioAsync(
            Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct)
        {
            _avisos.Enqueue((restauranteId, sucursalId, pedidoId, tipo));
            return Task.CompletedTask;
        }
    }

    private sealed class NotificadorImpresionEspia : INotificadorImpresion
    {
        private readonly ConcurrentQueue<Guid> _pedidos = new();

        public IReadOnlyCollection<Guid> Pedidos => [.. _pedidos];

        public Task NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, CancellationToken ct)
        {
            _pedidos.Enqueue(pedidoId);
            return Task.CompletedTask;
        }
    }
}
