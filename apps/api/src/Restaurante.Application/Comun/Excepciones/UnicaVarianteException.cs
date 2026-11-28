using Restaurante.Application.Features.Variantes;

namespace Restaurante.Application.Comun.Excepciones;

/// <summary>La variante no se puede eliminar porque es la única no eliminada de su platillo (007/RF-10).</summary>
public sealed class UnicaVarianteException() : Exception(MensajesVariante.UnicaVariante);
