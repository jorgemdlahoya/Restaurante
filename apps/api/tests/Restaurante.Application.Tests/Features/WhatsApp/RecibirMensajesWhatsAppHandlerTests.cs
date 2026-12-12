using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Recepcion;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class RecibirMensajesWhatsAppHandlerTests
{
    private const string WaId = "5215512345678";

    private sealed class RegistroLogs<T> : ILogger<T>
    {
        public ConcurrentQueue<string> Mensajes { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var pares = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
            Mensajes.Enqueue(formatter(state, exception) + " | " + string.Join(";", pares.Select(p => $"{p.Key}={p.Value}")));
        }
    }

    private readonly BandejaWhatsAppEnMemoria _bandeja = new();
    private readonly SucursalRepositoryEnMemoria _sucursales = new();
    private readonly RegistroLogs<RecibirMensajesWhatsAppHandler> _log = new();
    private readonly RelojFijo _reloj = new();
    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Sucursal _sucursal;

    public RecibirMensajesWhatsAppHandlerTests()
    {
        _sucursal = Sucursal.Crear(
            _restauranteId, "centro",
            new DatosSucursal("Centro", "Calle 1", "+525500000000", "+525500000001", "111", "CEN", ZonasHorarias.PorDefecto),
            _reloj.Ahora);
        _sucursales.Sucursales.Add(_sucursal);
    }

    private Task<int> EjecutarAsync(string json, IBandejaWhatsAppRepository? bandeja = null) =>
        new RecibirMensajesWhatsAppHandler(bandeja ?? _bandeja, _sucursales, _reloj, _log)
            .Handle(new RecibirMensajesWhatsAppCommand(json), CancellationToken.None);

    private static (string WaId, string Id, string Timestamp, string Cuerpo) Texto(
        string id, string waId = WaId, string ts = "1893456000") => (waId, id, ts, CargasMeta.CuerpoTexto);

    [Fact(DisplayName = "023/RF-03: el handler guarda cada mensaje Pendiente con el RestauranteId y SucursalId de su número")]
    public async Task Guarda_pendientes_con_sucursal()
    {
        var guardados = await EjecutarAsync(CargasMeta.Lote("111", Texto("wamid.1"), Texto("wamid.2")));

        Assert.Equal(2, guardados);
        Assert.Equal(2, _bandeja.Mensajes.Count);
        Assert.All(_bandeja.Mensajes, m =>
        {
            Assert.Equal(EstadoMensajeEntrante.Pendiente, m.Estado);
            Assert.Equal(_restauranteId, m.RestauranteId);
            Assert.Equal(_sucursal.Id, m.SucursalId);
            Assert.Equal(_reloj.Ahora, m.RecibidoEn);
        });
    }

    [Fact(DisplayName = "023/RF-04: un id ya guardado no se agrega otra vez; reenviar el mismo lote con un mensaje nuevo guarda sólo el nuevo")]
    public async Task Reenvio_no_duplica_y_guarda_el_nuevo()
    {
        await EjecutarAsync(CargasMeta.Lote("111", Texto("wamid.1"), Texto("wamid.2")));

        var guardados = await EjecutarAsync(CargasMeta.Lote("111", Texto("wamid.1"), Texto("wamid.2"), Texto("wamid.3")));

        Assert.Equal(1, guardados);
        Assert.Equal(["wamid.1", "wamid.2", "wamid.3"], _bandeja.Mensajes.Select(m => m.IdWhatsApp));
    }

    [Fact(DisplayName = "023/RF-04: una violación del índice único cuenta como repetido y no pierde los siguientes")]
    public async Task Violacion_unica_no_pierde_los_nuevos()
    {
        _bandeja.Mensajes.Add(MensajeEntranteWhatsApp.Crear(
            _restauranteId, _sucursal.Id, "wamid.1", "+525512345678", _reloj.Ahora, TipoMensajeEntrante.Texto, "x", null, _reloj.Ahora));

        var guardados = await EjecutarAsync(
            CargasMeta.Lote("111", Texto("wamid.1"), Texto("wamid.2")), new BandejaConCarrera(_bandeja, "wamid.1"));

        Assert.Equal(1, guardados);
        Assert.Contains(_bandeja.Mensajes, m => m.IdWhatsApp == "wamid.2");
        Assert.Equal(2, _bandeja.Mensajes.Count);
    }

    [Fact(DisplayName = "023/RF-05: un phone_number_id desconocido no se guarda y el log no contiene el wa_id")]
    public async Task Numero_desconocido_no_se_guarda()
    {
        var guardados = await EjecutarAsync(CargasMeta.Lote("999", Texto("wamid.1")));

        Assert.Equal(0, guardados);
        Assert.Empty(_bandeja.Mensajes);
        var entrada = Assert.Single(_log.Mensajes);
        Assert.Contains("999", entrada);
        Assert.Contains("wamid.1", entrada);
        Assert.DoesNotContain(WaId, entrada);
        Assert.DoesNotContain("5512345678", entrada);
        Assert.DoesNotContain("hola", entrada);
    }

    [Fact(DisplayName = "023/RF-06: un remitente 5215512345678 se guarda como +525512345678; uno de otro país no se guarda")]
    public async Task Normaliza_el_remitente()
    {
        var guardados = await EjecutarAsync(CargasMeta.Lote("111",
            Texto("wamid.1"), Texto("wamid.2", "15551234567"), Texto("wamid.3", "525512345678")));

        Assert.Equal(2, guardados);
        Assert.Equal(["+525512345678", "+525512345678"], _bandeja.Mensajes.Select(m => m.Telefono));
        Assert.DoesNotContain(_bandeja.Mensajes, m => m.IdWhatsApp == "wamid.2");
        Assert.All(_log.Mensajes, e => Assert.DoesNotContain("15551234567", e));
    }

    [Fact(DisplayName = "023/RF-03: el texto se recorta a 4096 y un id de respuesta de más de 200 guarda el mensaje como Otro")]
    public async Task Recorta_texto_y_descarta_id_largo()
    {
        var largo = new string('a', 5000);
        var idLargo = new string('b', 201);
        var textoLargo = $$"""
            "type":"text","text":{"body":"{{largo}}"}
            """;
        var listaLarga = $$$"""
            "type":"interactive","interactive":{"type":"list_reply","list_reply":{"id":"{{{idLargo}}}","title":"x"}}
            """;

        var guardados = await EjecutarAsync(CargasMeta.Lote("111",
            (WaId, "wamid.1", "1893456000", textoLargo), (WaId, "wamid.2", "1893456001", listaLarga)));

        Assert.Equal(2, guardados);
        Assert.Equal(4096, _bandeja.Mensajes[0].Texto!.Length);
        Assert.Equal(TipoMensajeEntrante.Otro, _bandeja.Mensajes[1].Tipo);
        Assert.Null(_bandeja.Mensajes[1].IdRespuesta);
    }

    /// <summary>Simula una carrera: <c>ExisteAsync</c> no ve el id, pero el guardado viola el índice único.</summary>
    private sealed class BandejaConCarrera(BandejaWhatsAppEnMemoria real, string idOculto) : IBandejaWhatsAppRepository
    {
        public Task<bool> ExisteAsync(string idWhatsApp, CancellationToken ct) =>
            idWhatsApp == idOculto ? Task.FromResult(false) : real.ExisteAsync(idWhatsApp, ct);

        public void Agregar(MensajeEntranteWhatsApp mensaje) => real.Agregar(mensaje);

        public Task<bool> GuardarCambiosAsync(CancellationToken ct) => real.GuardarCambiosAsync(ct);

        public Task<IReadOnlyList<MensajeEntranteWhatsApp>> ListarPendientesAsync(int maximo, CancellationToken ct) =>
            real.ListarPendientesAsync(maximo, ct);

        public Task<MensajeEntranteWhatsApp?> ObtenerAsync(Guid id, CancellationToken ct) => real.ObtenerAsync(id, ct);

        public Task RegistrarFalloAsync(Guid id, DateTimeOffset ahora, CancellationToken ct) =>
            real.RegistrarFalloAsync(id, ahora, ct);
    }

    [Fact(DisplayName = "023/RF-03: recortar a 4096 no parte un par sustituto (emoji) y el texto guardado es UTF-8 válido")]
    public async Task Recorte_no_parte_par_sustituto()
    {
        var textoConEmoji = new string('a', 4095) + "😀" + "zzz";
        var cuerpo = $$"""
            "type":"text","text":{"body":"{{textoConEmoji}}"}
            """;

        var guardados = await EjecutarAsync(CargasMeta.Lote("111", (WaId, "wamid.1", "1893456000", cuerpo)));

        Assert.Equal(1, guardados);
        var texto = _bandeja.Mensajes[0].Texto!;
        Assert.Equal(4095, texto.Length);
        Assert.False(char.IsHighSurrogate(texto[^1]));
        _ = new System.Text.UTF8Encoding(false, true).GetBytes(texto);
    }

    [Fact(DisplayName = "023/RF-03: un id de WhatsApp de más de 128 caracteres se descarta sin envenenar el lote y el log no lo contiene")]
    public async Task Id_whatsapp_largo_se_descarta_y_no_envenena_el_lote()
    {
        var idLargo = "wamid." + new string('x', 200);

        var guardados = await EjecutarAsync(
            CargasMeta.Lote("111", Texto(idLargo), Texto("wamid.2")));

        Assert.Equal(1, guardados);
        Assert.Equal(["wamid.2"], _bandeja.Mensajes.Select(m => m.IdWhatsApp));
        var entrada = Assert.Single(_log.Mensajes);
        Assert.Contains("111", entrada);
        Assert.DoesNotContain(idLargo, entrada);
        Assert.DoesNotContain(WaId, entrada);
    }

    [Fact(DisplayName = "023/RF-03: un JSON mal formado registra un aviso sin el contenido y no guarda nada")]
    public async Task Json_mal_formado_registra_aviso_sin_contenido()
    {
        var guardados = await EjecutarAsync("{\"entry\": [ {secreto-del-cuerpo");

        Assert.Equal(0, guardados);
        Assert.Empty(_bandeja.Mensajes);
        var entrada = Assert.Single(_log.Mensajes);
        Assert.DoesNotContain("secreto-del-cuerpo", entrada);
    }
}
