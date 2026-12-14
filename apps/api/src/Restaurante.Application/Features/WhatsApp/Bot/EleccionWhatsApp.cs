using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>
/// Elección de opciones en curso, capturada al inicio de cada mensaje (026/RF-05): la variante, el grupo que se
/// pregunta (o <c>null</c> si ya sólo falta la cantidad) y las opciones elegidas en orden de elección.
/// </summary>
public sealed record EleccionWhatsApp(Guid VarianteId, Guid? GrupoEnCurso, IReadOnlyList<Guid> Opciones)
{
    public bool EsperandoCantidad => GrupoEnCurso is null;

    public static EleccionWhatsApp? Desde(ConversacionWhatsApp conversacion) =>
        conversacion.VarianteEnEspera is { } varianteId
            ? new EleccionWhatsApp(varianteId, conversacion.GrupoEnCurso, conversacion.OpcionesElegidas.ToList())
            : null;
}
