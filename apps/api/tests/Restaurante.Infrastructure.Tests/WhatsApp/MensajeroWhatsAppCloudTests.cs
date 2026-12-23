using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Sucursales;
using Restaurante.Infrastructure.WhatsApp;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

public sealed class MensajeroWhatsAppCloudTests
{
    private const string Token = "token-de-prueba";
    private const string PhoneNumberId = "109876543210";
    private const string Cliente = "+525512345678";
    private const string TextoPrivado = "Tu código secreto es 987654";

    private static readonly Guid RestauranteId = Guid.NewGuid();

    private readonly ManejadorHttpFalso _manejador = new();
    private readonly RegistroLogs<MensajeroWhatsAppCloud> _log = new();
    private readonly SucursalUnica _sucursales = new();
    private readonly MensajeroWhatsAppCloud _mensajero;

    public MensajeroWhatsAppCloudTests()
    {
        _sucursales.Sucursal = CrearSucursal(PhoneNumberId);
        _mensajero = new(_sucursales, new ClienteCloudApiWhatsApp(new HttpClient(_manejador), Token), _log);
    }

    private static Sucursal CrearSucursal(string? phoneNumberId) => Sucursal.Crear(
        RestauranteId, "centro",
        new DatosSucursal(
            "Centro", "Calle 1", "+525500001111", "+525500002222", phoneNumberId, "A", "America/Mexico_City"),
        new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));

    private Task EnviarAsync(MensajeSalienteWhatsApp mensaje, Guid? sucursalId = null, CancellationToken ct = default) =>
        _mensajero.EnviarAsync(RestauranteId, sucursalId ?? _sucursales.Sucursal!.Id, Cliente, mensaje, ct);

    public static TheoryData<string> Tipos => new() { "text", "list", "button" };

    private static MensajeSalienteWhatsApp Mensaje(string tipo) => tipo switch
    {
        "text" => new MensajeSalienteWhatsApp.Texto(TextoPrivado),
        "list" => new MensajeSalienteWhatsApp.Lista(
            TextoPrivado, "Ver categorías",
            [new FilaLista("cat:1", "Tacos", null), new FilaLista("cat:2", "Postres", "$85.00 · Dulce")]),
        _ => new MensajeSalienteWhatsApp.Botones(TextoPrivado, [new BotonRespuesta("volver:cats", "Ver categorías")]),
    };

    private void SeEnvioElJsonDelSerializador(MensajeSalienteWhatsApp mensaje)
    {
        Assert.Equal(1, _manejador.Peticiones);
        Assert.Equal(HttpMethod.Post, _manejador.UltimaPeticion!.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/109876543210/messages",
            _manejador.UltimaPeticion.RequestUri!.AbsoluteUri);
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(SerializadorMensajeWhatsApp.Serializar(Cliente, mensaje)),
                JsonNode.Parse(_manejador.UltimoCuerpo!)),
            _manejador.UltimoCuerpo);
    }

    [Theory(DisplayName = "031/RF-08: envía texto, lista y botones con el mismo JSON que el serializador, al PhoneNumberId de la sucursal")]
    [MemberData(nameof(Tipos))]
    public async Task Envia_el_json_del_serializador_al_phone_number_id(string tipo)
    {
        var mensaje = Mensaje(tipo);

        await EnviarAsync(mensaje);

        SeEnvioElJsonDelSerializador(mensaje);
        Assert.Equal(tipo, SerializadorMensajeWhatsApp.Tipo(mensaje));
        Assert.Empty(_log.Entradas);
    }

    [Fact(DisplayName = "031/RF-08: no escribe en el buzón")]
    public async Task No_escribe_en_el_buzon()
    {
        var dependencias = Assert.Single(typeof(MensajeroWhatsAppCloud).GetConstructors())
            .GetParameters().Select(p => p.ParameterType);
        Assert.DoesNotContain(typeof(IBuzonWhatsAppRepository), dependencias);

        await EnviarAsync(Mensaje("text"));

        SeEnvioElJsonDelSerializador(Mensaje("text"));
    }

    [Theory(DisplayName = "031/RF-09: sucursal sin PhoneNumberId o inexistente registra el fallo y no lanza ni hace petición")]
    [InlineData(true, null)]
    [InlineData(false, PhoneNumberId)]
    public async Task Sin_sucursal_o_sin_phone_number_id_no_hace_peticion(bool existe, string? phoneNumberId)
    {
        _sucursales.Sucursal = CrearSucursal(phoneNumberId);
        var sucursalId = existe ? _sucursales.Sucursal.Id : Guid.NewGuid();

        await EnviarAsync(Mensaje("list"), sucursalId);

        Assert.Equal(0, _manejador.Peticiones);
        ElFalloSeRegistro(sucursalId, "list", null);
    }

    [Theory(DisplayName = "031/RF-09: fallo del cliente registra sucursal, teléfono enmascarado, tipo de mensaje y código de Meta, sin lanzar")]
    [MemberData(nameof(Tipos))]
    public async Task Un_fallo_del_cliente_se_registra_sin_lanzar(string tipo)
    {
        _manejador.Responder(HttpStatusCode.BadRequest, """{"error":{"code":131047}}""");

        await EnviarAsync(Mensaje(tipo));

        ElFalloSeRegistro(_sucursales.Sucursal!.Id, tipo, 131047);
    }

    [Fact(DisplayName = "031/RF-09: una excepción inesperada del cliente o de la sucursal no se propaga")]
    public async Task Una_excepcion_inesperada_no_se_propaga()
    {
        _manejador.Lanzar(new InvalidOperationException(TextoPrivado));
        await EnviarAsync(Mensaje("text"));
        ElFalloSeRegistro(_sucursales.Sucursal!.Id, "text", null);

        _log.Entradas.Clear();
        _sucursales.Excepcion = new InvalidOperationException(TextoPrivado);
        await EnviarAsync(Mensaje("button"));
        ElFalloSeRegistro(_sucursales.Sucursal.Id, "button", null);
        SinDatosSensibles();
    }

    [Fact(DisplayName = "031/RF-09: una cancelación pedida en ct se propaga")]
    public async Task La_cancelacion_pedida_se_propaga()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => EnviarAsync(Mensaje("text"), ct: cancelacion.Token));
        Assert.Empty(_log.Entradas);
    }

    [Theory(DisplayName = "031/RNF-01: el log no contiene el token, el teléfono completo ni el texto")]
    [InlineData(null)]
    [InlineData(PhoneNumberId)]
    public async Task El_log_no_contiene_datos_sensibles(string? phoneNumberId)
    {
        _sucursales.Sucursal = CrearSucursal(phoneNumberId);
        _manejador.Responder(HttpStatusCode.BadRequest,
            """{"error":{"message":"Tu código secreto es 987654 para +525512345678","code":131047}}""");

        await EnviarAsync(Mensaje("text"));

        SinDatosSensibles();
    }

    private void SinDatosSensibles()
    {
        Assert.NotEmpty(_log.Entradas);
        var textos = _log.Entradas
            .SelectMany(e => e.Estado.Select(p => p.Value?.ToString() ?? "").Append(e.Mensaje))
            .ToList();
        foreach (var prohibido in new[] { Token, Cliente, "5512345678", TextoPrivado, "987654" })
            Assert.DoesNotContain(textos, t => t.Contains(prohibido, StringComparison.Ordinal));
    }

    private void ElFalloSeRegistro(Guid sucursalId, string tipo, int? codigo)
    {
        var entrada = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, entrada.Nivel);
        var estado = entrada.Estado.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(sucursalId, estado["SucursalId"]);
        Assert.Equal("•••5678", estado["TelefonoEnmascarado"]);
        Assert.Equal(tipo, estado["TipoMensaje"]);
        Assert.Equal(codigo, estado["CodigoErrorMeta"]);
    }

    /// <summary>Sólo implementa <see cref="ISucursalRepository.ObtenerPorIdAsync"/>, lo único que usa el mensajero.</summary>
    private sealed class SucursalUnica : ISucursalRepository
    {
        public Sucursal? Sucursal { get; set; }

        public Exception? Excepcion { get; set; }

        public Task<Sucursal?> ObtenerPorIdAsync(Guid id, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Excepcion is not null) throw Excepcion;
            return Task.FromResult(Sucursal?.Id == id ? Sucursal : null);
        }

        public Task<Sucursal?> ObtenerPorSlugAsync(string slug, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<Sucursal>> ListarAsync(CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> ExisteNombreAsync(string nombre, Guid? excluirId, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> ExisteSlugAsync(string slug, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> ExistePrefijoAsync(string prefijo, Guid? excluirId, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> ExisteWhatsAppAsync(string whatsApp, Guid? excluirId, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> ExistePhoneNumberIdAsync(string phoneNumberId, Guid? excluirId, CancellationToken ct) => throw new NotImplementedException();
        public Task<SucursalDeWhatsApp?> ObtenerPorPhoneNumberIdAsync(string phoneNumberId, CancellationToken ct) => throw new NotImplementedException();
        public void Agregar(Sucursal sucursal, IReadOnlyList<HorarioDia> horario) => throw new NotImplementedException();
        public Task<IReadOnlyList<HorarioDia>> ObtenerHorarioAsync(CancellationToken ct) => throw new NotImplementedException();
        public Task GuardarCambiosAsync(CancellationToken ct) => throw new NotImplementedException();
    }
}
