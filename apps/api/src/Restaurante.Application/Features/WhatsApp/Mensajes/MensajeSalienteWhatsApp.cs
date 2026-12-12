namespace Restaurante.Application.Features.WhatsApp.Mensajes;

/// <summary>Mensaje que el bot manda a un cliente (texto, lista de selección o botones de respuesta).</summary>
public abstract record MensajeSalienteWhatsApp
{
    public sealed record Texto(string Cuerpo) : MensajeSalienteWhatsApp;

    public sealed record Lista(string Cuerpo, string TextoBoton, IReadOnlyList<FilaLista> Filas) : MensajeSalienteWhatsApp;

    public sealed record Botones(string Cuerpo, IReadOnlyList<BotonRespuesta> Opciones) : MensajeSalienteWhatsApp;
}

/// <summary>Fila de una lista: id ≤ 200, título ≤ 24, descripción ≤ 72.</summary>
public sealed record FilaLista(string Id, string Titulo, string? Descripcion);

/// <summary>Botón de respuesta: título ≤ 20, máximo 3 por mensaje.</summary>
public sealed record BotonRespuesta(string Id, string Titulo);
