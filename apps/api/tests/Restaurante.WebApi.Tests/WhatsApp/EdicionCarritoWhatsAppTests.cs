using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using Restaurante.WebApi.Servicios;
using Restaurante.WebApi.Tests.Infraestructura;

namespace Restaurante.WebApi.Tests.WhatsApp;

/// <summary>
/// Edición del carrito por WhatsApp de punta a punta por la bandeja: «Editar carrito», línea, quitar y cambiar la
/// cantidad, desde el resumen del carrito y desde el resumen final (027/RF-06, RF-08, RF-09, RF-14). Los ids de filas y
/// botones se leen de los mensajes salientes, nunca se construyen a mano.
/// </summary>
[Collection(ColeccionApi.Nombre)]
public sealed class EdicionCarritoWhatsAppTests : IDisposable
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525511112222";
    private const string Nombre = "Ana López";
    private const string Pozole = "Pozole Rojo Especial";
    private const string Tacos = "Tacos de Canasta";

    private readonly FabricaApi _fabrica;
    private readonly ProcesadorBandejaWhatsApp _procesador;
    private readonly Guid _restauranteId;
    private readonly Guid _sucursalId;
    private readonly Variante _variantePozole;
    private readonly Variante _varianteTacos;
    private int _segundo;
    private int _mensaje;

    public EdicionCarritoWhatsAppTests()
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
        var pozole = Platillo.Crear(restaurante.Id, categoria.Id, new DatosPlatillo(Pozole, null, "De la casa", 1, []), Ahora);
        var tacos = Platillo.Crear(restaurante.Id, categoria.Id, new DatosPlatillo(Tacos, null, "Con salsa", 2, []), Ahora);
        _fabrica.Platillos.Platillos.AddRange([pozole, tacos]);
        _variantePozole = Variante.Crear(restaurante.Id, pozole.Id, new DatosVariante("Regular", 90m, null), Ahora);
        _varianteTacos = Variante.Crear(restaurante.Id, tacos.Id, new DatosVariante("Regular", 50m, null), Ahora);
        _fabrica.Variantes.Variantes.AddRange([_variantePozole, _varianteTacos]);
        File.WriteAllText(Path.Combine(_fabrica.CarpetaAvisos, "resto-a.json"), Aviso);
        _procesador = new ProcesadorBandejaWhatsApp(
            _fabrica.Services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            _fabrica.Services.GetRequiredService<ILogger<ProcesadorBandejaWhatsApp>>());
    }

    public void Dispose() => _fabrica.Dispose();

    private async Task EnviarAsync(TipoMensajeEntrante tipo, string? texto, string? idRespuesta)
    {
        _fabrica.WhatsAppAlmacen.Bandeja.Add(MensajeEntranteWhatsApp.Crear(
            _restauranteId, _sucursalId, $"wamid.{_mensaje++}", Telefono, Ahora.AddSeconds(_segundo++), tipo, texto, idRespuesta, Ahora));
        Assert.Equal(1, await _procesador.ProcesarVueltaAsync(CancellationToken.None));
    }

    private Task FilaAsync(string id) => EnviarAsync(TipoMensajeEntrante.RespuestaLista, null, id);

    private Task BotonAsync(string id) => EnviarAsync(TipoMensajeEntrante.RespuestaBoton, null, id);

    private Task TextoAsync(string texto) => EnviarAsync(TipoMensajeEntrante.Texto, texto, null);

    /// <summary>El id del botón con ese título en el último mensaje de botones del buzón.</summary>
    private Task TocarBotonAsync(string titulo)
    {
        var mensaje = _fabrica.WhatsAppAlmacen.Buzon.Last(m => m.Tipo == "button");
        using var json = JsonDocument.Parse(mensaje.Contenido);
        var id = json.RootElement.GetProperty("interactive").GetProperty("action").GetProperty("buttons").EnumerateArray()
            .Select(b => b.GetProperty("reply"))
            .Single(r => r.GetProperty("title").GetString() == titulo)
            .GetProperty("id").GetString()!;
        return BotonAsync(id);
    }

    /// <summary>El id de la fila cuyo título empieza con <paramref name="inicioTitulo"/> en la última lista del buzón.</summary>
    private Task TocarFilaAsync(string inicioTitulo)
    {
        var mensaje = _fabrica.WhatsAppAlmacen.Buzon.Last(m => m.Tipo == "list");
        using var json = JsonDocument.Parse(mensaje.Contenido);
        var id = json.RootElement.GetProperty("interactive").GetProperty("action").GetProperty("sections")[0]
            .GetProperty("rows").EnumerateArray()
            .Single(f => f.GetProperty("title").GetString()!.StartsWith(inicioTitulo, StringComparison.Ordinal))
            .GetProperty("id").GetString()!;
        return FilaAsync(id);
    }

    /// <summary>2 Pozoles y 1 Tacos, y «carrito»: deja el resumen del carrito en el buzón.</summary>
    private async Task AgregarDosPlatillosAsync()
    {
        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_variantePozole.Id, 2));
        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_varianteTacos.Id, 1));
        await TextoAsync("carrito");
    }

    private async Task EditarLineaAsync(string inicioTitulo)
    {
        await TocarBotonAsync("Editar carrito");
        await TocarFilaAsync(inicioTitulo);
    }

    [Fact(DisplayName = "027/RF-08: agregar 2 platillos → CARRITO → Editar carrito → línea → Cambiar cantidad → \"3\" → el resumen muestra 3x y el total recalculado")]
    public async Task Cambiar_la_cantidad_muestra_el_resumen_recalculado()
    {
        await AgregarDosPlatillosAsync();
        Assert.Contains($"2x {Pozole} · $180.00", UltimoTexto());

        await EditarLineaAsync("2x Pozole");
        await TocarBotonAsync("Cambiar cantidad");
        await TextoAsync("3");

        Assert.Contains($"Listo: 3x {Pozole}.", _fabrica.WhatsAppAlmacen.Buzon.SelectMany(Cuerpos));
        var resumen = UltimoTexto();
        Assert.Contains($"3x {Pozole} · $270.00", resumen);
        Assert.Contains($"1x {Tacos} · $50.00", resumen);
        Assert.Contains("Total: $320.00", resumen);
        var carrito = Assert.Single(_fabrica.WhatsAppAlmacen.Carritos);
        Assert.Equal([3, 1], carrito.Lineas.Select(l => l.Cantidad).ToArray());
        Assert.Equal(["Agregar más", "Editar carrito", "Terminar pedido"], TitulosUltimosBotones());
    }

    [Fact(DisplayName = "027/RF-06: Editar carrito → línea → Quitar → el resumen ya no la tiene")]
    public async Task Quitar_una_linea_la_saca_del_resumen()
    {
        await AgregarDosPlatillosAsync();

        await EditarLineaAsync("1x Tacos");
        await TocarBotonAsync("Quitar");

        Assert.Contains($"Quitamos {Tacos} de tu carrito.", _fabrica.WhatsAppAlmacen.Buzon.SelectMany(Cuerpos));
        var resumen = UltimoTexto();
        Assert.Contains($"2x {Pozole} · $180.00", resumen);
        Assert.DoesNotContain(Tacos, resumen);
        Assert.Contains("Total: $180.00", resumen);
        var linea = Assert.Single(Assert.Single(_fabrica.WhatsAppAlmacen.Carritos).Lineas);
        Assert.Equal(_variantePozole.Id, linea.VarianteId);
    }

    [Fact(DisplayName = "027/RF-09: Cambiar cantidad → \"0\" → Sí, quitar → \"Tu carrito está vacío.\" y categorías")]
    public async Task Cantidad_cero_confirmada_con_el_carrito_de_una_linea_lo_deja_vacio()
    {
        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_variantePozole.Id, 2));
        await TextoAsync("carrito");

        await EditarLineaAsync("2x Pozole");
        await TocarBotonAsync("Cambiar cantidad");
        await TextoAsync("0");
        Assert.Contains($"¿Quitar {Pozole} de tu carrito?", Cuerpos(_fabrica.WhatsAppAlmacen.Buzon.Last(m => m.Tipo == "button")));
        Assert.Equal(["Sí, quitar", "No"], TitulosUltimosBotones());
        await TocarBotonAsync("Sí, quitar");

        var buzon = _fabrica.WhatsAppAlmacen.Buzon;
        var vacio = buzon.FindLastIndex(m => Cuerpos(m).Contains("Tu carrito está vacío."));
        Assert.True(vacio >= 0, "falta «Tu carrito está vacío.»");
        var categorias = buzon[(vacio + 1)..].Last(m => m.Tipo == "list");
        Assert.Contains("Caldos", Cuerpos(categorias));
        Assert.Empty(_fabrica.WhatsAppAlmacen.Carritos.SelectMany(c => c.Lineas));
    }

    [Fact(DisplayName = "027/RF-14: TERMINAR → nombre → Editar carrito en el resumen final → Cambiar cantidad → TERMINAR pide el nombre otra vez → confirmar registra el pedido con la cantidad editada")]
    public async Task Editar_desde_el_resumen_final_y_confirmar_registra_la_cantidad_editada()
    {
        await BotonAsync(PaginadorListasWhatsApp.IdCantidad(_variantePozole.Id, 2));
        await TextoAsync("terminar");
        await TextoAsync(Nombre);
        Assert.Equal(["Confirmar pedido", "Agregar más", "Editar carrito"], TitulosUltimosBotones());
        var carrito = Assert.Single(_fabrica.WhatsAppAlmacen.Carritos);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);

        await EditarLineaAsync("2x Pozole");
        await TocarBotonAsync("Cambiar cantidad");
        await TextoAsync("4");

        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Contains($"4x {Pozole} · $360.00", UltimoTexto());
        Assert.Equal(["Agregar más", "Editar carrito", "Terminar pedido"], TitulosUltimosBotones());

        await TextoAsync("terminar");
        Assert.Contains(
            "Para identificar tu pedido al recogerlo, por favor escribe tu nombre.",
            Cuerpos(_fabrica.WhatsAppAlmacen.Buzon.Last()));
        await TextoAsync(Nombre);
        Assert.Contains($"4x {Pozole} · $360.00", UltimoTexto());
        await TocarBotonAsync("Confirmar pedido");

        var pedido = Assert.Single(_fabrica.Pedidos.Pedidos);
        Assert.Equal(360m, pedido.Total);
        var linea = Assert.Single(pedido.Lineas);
        Assert.Equal(4, linea.Cantidad);
        Assert.Equal(360m, linea.Subtotal);
        Assert.Empty(_fabrica.WhatsAppAlmacen.Carritos);
    }

    // ---- lectura del buzón ----

    private string UltimoTexto() =>
        _fabrica.WhatsAppAlmacen.Buzon.Where(m => m.Tipo == "text").SelectMany(Cuerpos)
            .Last(c => c.StartsWith("🛒", StringComparison.Ordinal) || c.StartsWith("🧾", StringComparison.Ordinal));

    private string[] TitulosUltimosBotones()
    {
        var mensaje = _fabrica.WhatsAppAlmacen.Buzon.Last(m => m.Tipo == "button");
        using var json = JsonDocument.Parse(mensaje.Contenido);
        return json.RootElement.GetProperty("interactive").GetProperty("action").GetProperty("buttons").EnumerateArray()
            .Select(b => b.GetProperty("reply").GetProperty("title").GetString()!).ToArray();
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
