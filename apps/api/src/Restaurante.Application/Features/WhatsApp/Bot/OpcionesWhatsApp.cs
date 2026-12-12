namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Opciones del bot de WhatsApp; la capa WebApi las llena desde la configuración (singleton).</summary>
/// <param name="UrlWebPublica">Origen público de la web (<c>WEB_PUBLIC_URL</c>), con o sin <c>/</c> final.</param>
public sealed record OpcionesWhatsApp(string UrlWebPublica);
