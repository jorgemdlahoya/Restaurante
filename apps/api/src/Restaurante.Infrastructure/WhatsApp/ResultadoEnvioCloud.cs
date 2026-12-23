namespace Restaurante.Infrastructure.WhatsApp;

/// <summary>
/// Resultado de un envío por la Cloud API. <paramref name="CodigoErrorMeta"/> es el <c>error.code</c> numérico de Meta,
/// lo único de la respuesta que puede registrarse (031/RF-06).
/// </summary>
public sealed record ResultadoEnvioCloud(bool Exito, int? CodigoErrorMeta);
