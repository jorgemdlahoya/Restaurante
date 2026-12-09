namespace Restaurante.Application.Comun.Excepciones;

/// <summary>Se superó un límite de uso (p. ej. códigos por teléfono, 016/RF-11); se traduce a 429.</summary>
public sealed class DemasiadasSolicitudesException(string mensaje) : Exception(mensaje);
