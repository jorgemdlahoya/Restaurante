using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Restaurante.Application.Abstracciones;
using Restaurante.WebApi.Filtros;

namespace Restaurante.WebApi.Seguridad;

/// <summary>
/// Esquema de autenticación <see cref="Esquema"/> de la app de impresión (021/RF-13). Lee el código de vinculación de la
/// cabecera <see cref="Cabecera"/>, calcula su huella y busca una impresora activa con esa huella en la sucursal que
/// fijó <see cref="MiddlewareContextoSucursal"/> (<see cref="SucursalFijada"/> en <c>Items</c>). Si la encuentra, el
/// principal lleva los claims <see cref="ClaimDispositivo"/>, <see cref="ClaimEstaciones"/> y <see cref="ClaimAncho"/>
/// (el ancho del papel, para el ticket de 022); si no, el desafío responde
/// 401 "Dispositivo no autorizado" sin decir el motivo.
/// </summary>
/// <remarks>
/// El esquema por defecto sigue siendo el JWT: éste sólo se evalúa en los endpoints que lo piden con
/// <c>[Authorize(AuthenticationSchemes = "Dispositivo")]</c>, al autorizar (después de los middlewares de contexto). Así
/// el código no abre ningún otro endpoint y un JWT no abre los del teléfono. El código nunca se registra (RNF-02).
/// </remarks>
public sealed class AutenticacionDispositivo(
    IOptionsMonitor<AuthenticationSchemeOptions> opciones,
    ILoggerFactory registros,
    UrlEncoder codificador,
    IDispositivoImpresionRepository dispositivos,
    IGeneradorCodigoVinculacion generador)
    : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, registros, codificador)
{
    public const string Esquema = "Dispositivo";
    public const string Cabecera = "X-Codigo-Dispositivo";
    public const string ClaimDispositivo = "dispositivo_id";
    public const string ClaimEstaciones = "estaciones";
    public const string ClaimAncho = "ancho";
    public const string TituloNoAutorizado = "Dispositivo no autorizado";
    public const string DetalleNoAutorizado = "Captura en la app de impresión el código de vinculación vigente.";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Context.Items[SucursalFijada.Clave] is not SucursalFijada fijada)
        {
            return AuthenticateResult.Fail(TituloNoAutorizado);
        }

        var valores = Request.Headers[Cabecera];
        if (valores.Count != 1 || string.IsNullOrWhiteSpace(valores[0]))
        {
            return AuthenticateResult.NoResult();
        }

        // El repositorio filtra por restaurante, sucursal y bajas del contexto; la comparación con la sucursal fijada
        // es una defensa más. El mensaje de fallo es fijo: nunca incluye el código.
        var dispositivo = await dispositivos.ObtenerPorHuellaAsync(generador.Huella(valores[0]!), Context.RequestAborted);
        if (dispositivo is null
            || dispositivo.RestauranteId != fijada.RestauranteId
            || dispositivo.SucursalId != fijada.SucursalId)
        {
            return AuthenticateResult.Fail(TituloNoAutorizado);
        }

        var identidad = new ClaimsIdentity(
            [
                new Claim(ClaimDispositivo, dispositivo.Id.ToString("D")),
                new Claim(ClaimEstaciones, ((int)dispositivo.Estaciones).ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimAncho, ((int)dispositivo.Ancho).ToString(CultureInfo.InvariantCulture)),
            ],
            Esquema);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidad), Esquema));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        // RFC 9110 §11.6.1: un 401 anuncia el esquema con el que autenticarse.
        Response.Headers.WWWAuthenticate = Esquema;
        return RespuestasProblema.EscribirAsync(
            Context, StatusCodes.Status401Unauthorized, TituloNoAutorizado, DetalleNoAutorizado);
    }
}
