namespace Restaurante.Application.Comun.Excepciones;

/// <summary>El pedido está en un estado que ya no admite reimprimir su ticket (400, 030/RF-03).</summary>
public sealed class ReimpresionNoPermitidaException(string mensaje) : Exception(mensaje);
