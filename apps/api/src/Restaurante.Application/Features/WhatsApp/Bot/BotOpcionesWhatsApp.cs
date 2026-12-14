using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Features.WhatsApp.Bot;

/// <summary>Qué sigue tras un paso del recorrido de grupos (026/RF-05).</summary>
public abstract record ResultadoOpciones
{
    /// <summary>Se envió la lista de un grupo y la elección quedó fijada en la conversación.</summary>
    public sealed record Continua : ResultadoOpciones;

    /// <summary>Ya no hay grupos que preguntar: quien llama pregunta la cantidad.</summary>
    public sealed record PedirCantidad(Guid VarianteId) : ResultadoOpciones;

    /// <summary>La variante salió del menú: quien llama responde como la 024/RF-11.</summary>
    public sealed record NoDisponible : ResultadoOpciones;
}

/// <summary>
/// Recorrido de los grupos de modificadores de una variante por WhatsApp (026/RF-03 a RF-10, RF-13). Los métodos no
/// guardan (lo hace quien llama) y nunca registran teléfonos, textos ni nombres de opciones.
/// </summary>
public sealed class BotOpcionesWhatsApp(ConstructorMenuOfrecido constructor, IMensajeroWhatsApp mensajero)
{
    /// <summary>Primer grupo de la variante; <c>false</c> si no tiene grupos que preguntar (quien llama pregunta la cantidad).</summary>
    public async Task<bool> EmpezarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, CancellationToken ct)
    {
        var menu = await constructor.ConstruirAsync(ct);
        if (!menu.Variantes.TryGetValue(varianteId, out var variante))
        {
            return false;
        }

        var grupos = variante.Grupos;
        if (grupos.Count == 0)
        {
            return false;
        }

        await MostrarAsync(mensaje, conversacion, varianteId, grupos[0], [], 1, ct);
        return true;
    }

    /// <summary>
    /// Reinicia el recorrido tras rechazar la línea al dar la cantidad (RF-13): «Eso ya no está disponible.» y el primer
    /// grupo sin opciones elegidas. Variante fuera del menú: <c>NoDisponible</c> sin enviar nada (quien llama responde).
    /// </summary>
    public async Task<ResultadoOpciones> ReiniciarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, CancellationToken ct)
    {
        var menu = await constructor.ConstruirAsync(ct);
        if (!menu.Variantes.TryGetValue(varianteId, out var variante))
        {
            conversacion.DejarDeEsperar();
            return new ResultadoOpciones.NoDisponible();
        }

        await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.NoDisponible), ct);
        var grupos = variante.Grupos;
        if (grupos.Count == 0)
        {
            Fijar(conversacion, varianteId, null, []);
            return new ResultadoOpciones.PedirCantidad(varianteId);
        }

        return await MostrarAsync(mensaje, conversacion, varianteId, grupos[0], [], 1, ct);
    }

    public Task<ResultadoOpciones> ElegirOpcionAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, EleccionWhatsApp eleccion, Guid opcionId, CancellationToken ct) =>
        PasoAsync(mensaje, conversacion, eleccion, null, ct, async (variante, grupos, indice) =>
        {
            var grupo = grupos[indice];
            var elegidas = eleccion.Opciones;
            // Toque duplicado o de otro grupo (RF-10): se reenvía el grupo sin cambios.
            if (elegidas.Contains(opcionId) || grupo.Opciones.All(o => o.Id != opcionId))
            {
                return await MostrarAsync(mensaje, conversacion, variante.Id, grupo, elegidas, 1, ct);
            }

            var nuevas = elegidas.Append(opcionId).ToList();
            return NumeroElegidas(grupo, nuevas) >= grupo.Maximo
                ? await AvanzarAsync(mensaje, conversacion, variante, grupos, indice, nuevas, ct)
                : await MostrarAsync(mensaje, conversacion, variante.Id, grupo, nuevas, 1, ct);
        });

    /// <summary>
    /// «✅ Listo» o «Ninguno» de la lista del grupo <paramref name="grupoId"/>: cierra el grupo en curso si ya cumple su
    /// mínimo. Si la fila es de otra lista (doble toque o reentrega) sólo reenvía el grupo en curso (RF-10).
    /// </summary>
    public Task<ResultadoOpciones> ListoAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, EleccionWhatsApp eleccion, Guid grupoId, CancellationToken ct) =>
        PasoAsync(mensaje, conversacion, eleccion, grupoId, ct, async (variante, grupos, indice) =>
        {
            var grupo = grupos[indice];
            return NumeroElegidas(grupo, eleccion.Opciones) >= grupo.Minimo
                ? await AvanzarAsync(mensaje, conversacion, variante, grupos, indice, eleccion.Opciones, ct)
                : await MostrarAsync(mensaje, conversacion, variante.Id, grupo, eleccion.Opciones, 1, ct);
        });

    /// <summary>
    /// «↩️ Volver a elegir» (RF-08) de la lista del grupo <paramref name="grupoId"/>: borra las opciones del grupo en
    /// curso y conserva las anteriores. Una fila de otra lista sólo reenvía el grupo en curso (RF-10).
    /// </summary>
    public Task<ResultadoOpciones> VolverAElegirAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, EleccionWhatsApp eleccion, Guid grupoId, CancellationToken ct) =>
        PasoAsync(mensaje, conversacion, eleccion, grupoId, ct, (variante, grupos, indice) =>
        {
            var grupo = grupos[indice];
            var propias = grupo.Opciones.Select(o => o.Id).ToHashSet();
            var restantes = eleccion.Opciones.Where(o => !propias.Contains(o)).ToList();
            return MostrarAsync(mensaje, conversacion, variante.Id, grupo, restantes, 1, ct);
        });

    /// <summary>
    /// «Ver más ▸» y «⬅ Volver al inicio» (RF-09) de la lista del grupo <paramref name="grupoId"/>: otra página del grupo
    /// en curso, sin cambiar lo elegido. Una fila de otra lista reenvía la página 1 del grupo en curso (RF-10).
    /// </summary>
    public Task<ResultadoOpciones> PaginaAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, EleccionWhatsApp eleccion, Guid grupoId, int pagina,
        CancellationToken ct) =>
        PasoAsync(mensaje, conversacion, eleccion, grupoId, ct, (variante, grupos, indice) =>
            MostrarAsync(mensaje, conversacion, variante.Id, grupos[indice], eleccion.Opciones, pagina, ct));

    /// <summary>Reenvía el grupo en curso, página 1, sin cambios (RF-10).</summary>
    public Task<ResultadoOpciones> ReenviarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, EleccionWhatsApp eleccion, CancellationToken ct) =>
        PasoAsync(mensaje, conversacion, eleccion, null, ct, (variante, grupos, indice) =>
            MostrarAsync(mensaje, conversacion, variante.Id, grupos[indice], eleccion.Opciones, 1, ct));

    /// <summary>
    /// Valida la elección contra el menú de hoy y ejecuta el paso. Variante fuera del menú: <c>NoDisponible</c>. Opción
    /// elegida o grupo en curso que ya no se ofrecen: se reinicia con «Eso ya no está disponible.» (RF-13). Con un
    /// <paramref name="grupoDelToque"/> distinto del grupo en curso (fila de una lista anterior) no ejecuta el paso: reenvía
    /// la página 1 del grupo en curso sin cambiar la elección (RF-10).
    /// </summary>
    private async Task<ResultadoOpciones> PasoAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, EleccionWhatsApp eleccion, Guid? grupoDelToque,
        CancellationToken ct, Func<VarianteOfrecida, IReadOnlyList<GrupoOfrecido>, int, Task<ResultadoOpciones>> paso)
    {
        var menu = await constructor.ConstruirAsync(ct);
        if (!menu.Variantes.TryGetValue(eleccion.VarianteId, out var variante))
        {
            conversacion.DejarDeEsperar();
            return new ResultadoOpciones.NoDisponible();
        }

        var grupos = variante.Grupos;
        var ofrecidas = grupos.SelectMany(g => g.Opciones).Select(o => o.Id).ToHashSet();
        var indice = eleccion.GrupoEnCurso is { } enCurso ? grupos.ToList().FindIndex(g => g.Id == enCurso) : -1;
        var vigente = eleccion.Opciones.All(ofrecidas.Contains) && (eleccion.EsperandoCantidad || indice >= 0);
        if (!vigente)
        {
            await EnviarAsync(mensaje, new MensajeSalienteWhatsApp.Texto(TextosBotWhatsApp.NoDisponible), ct);
            if (grupos.Count == 0)
            {
                Fijar(conversacion, variante.Id, null, []);
                return new ResultadoOpciones.PedirCantidad(variante.Id);
            }

            return await MostrarAsync(mensaje, conversacion, variante.Id, grupos[0], [], 1, ct);
        }

        if (eleccion.EsperandoCantidad)
        {
            Fijar(conversacion, variante.Id, null, eleccion.Opciones);
            return new ResultadoOpciones.PedirCantidad(variante.Id);
        }

        if (grupoDelToque is { } grupoId && grupoId != grupos[indice].Id)
        {
            return await MostrarAsync(mensaje, conversacion, variante.Id, grupos[indice], eleccion.Opciones, 1, ct);
        }

        return await paso(variante, grupos, indice);
    }

    private async Task<ResultadoOpciones> AvanzarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, VarianteOfrecida variante,
        IReadOnlyList<GrupoOfrecido> grupos, int indice, IReadOnlyList<Guid> opciones, CancellationToken ct)
    {
        if (indice + 1 >= grupos.Count)
        {
            Fijar(conversacion, variante.Id, null, opciones);
            return new ResultadoOpciones.PedirCantidad(variante.Id);
        }

        return await MostrarAsync(mensaje, conversacion, variante.Id, grupos[indice + 1], opciones, 1, ct);
    }

    /// <summary>Fija la elección y envía la lista del grupo. Nunca envía una lista vacía: los grupos sin opciones no se preguntan.</summary>
    private async Task<ResultadoOpciones> MostrarAsync(
        MensajeEntranteWhatsApp mensaje, ConversacionWhatsApp conversacion, Guid varianteId, GrupoOfrecido grupo,
        IReadOnlyList<Guid> opciones, int pagina, CancellationToken ct)
    {
        Fijar(conversacion, varianteId, grupo.Id, opciones);

        var propias = opciones.Where(id => grupo.Opciones.Any(o => o.Id == id)).ToList();
        var k = propias.Count;
        var nombres = propias.Select(id => grupo.Opciones.First(o => o.Id == id).Nombre).ToList();
        var cuerpo = TextosBotWhatsApp.CuerpoGrupo(grupo.Nombre, grupo.Minimo, grupo.Maximo, nombres);

        var libres = grupo.Opciones
            .Where(o => !propias.Contains(o.Id))
            .Select(o => (
                o.Id,
                TextoWhatsApp.TituloFila(o.Nombre, null),
                o.PrecioExtra == 0m ? null : $"+{FormatoMonto.Formatear(o.PrecioExtra)}"))
            .ToList();
        var listo = k > 0 && k >= grupo.Minimo && k < grupo.Maximo;
        var ninguno = k == 0 && grupo.Minimo == 0;
        var filas = PaginadorListasWhatsApp.Opciones(grupo.Id, libres, listo, ninguno, k > 0, pagina);

        await EnviarAsync(
            mensaje,
            new MensajeSalienteWhatsApp.Lista(
                cuerpo, TextoWhatsApp.Recortar(TextosBotWhatsApp.BotonOpciones, TextoWhatsApp.LimiteBotonLista), filas),
            ct);
        return new ResultadoOpciones.Continua();
    }

    /// <summary>Deja en la conversación la elección: grupo en curso (o espera de cantidad si es <c>null</c>) y opciones.</summary>
    private static void Fijar(ConversacionWhatsApp conversacion, Guid varianteId, Guid? grupoId, IReadOnlyList<Guid> opciones)
    {
        conversacion.EmpezarEleccion(varianteId, grupoId ?? Guid.Empty);
        foreach (var opcion in opciones)
        {
            conversacion.ElegirOpcion(opcion);
        }

        if (grupoId is null)
        {
            conversacion.EsperarCantidad(varianteId);
        }
    }

    private static int NumeroElegidas(GrupoOfrecido grupo, IReadOnlyList<Guid> opciones) =>
        opciones.Count(id => grupo.Opciones.Any(o => o.Id == id));

    private Task EnviarAsync(MensajeEntranteWhatsApp mensaje, MensajeSalienteWhatsApp respuesta, CancellationToken ct) =>
        mensajero.EnviarAsync(mensaje.RestauranteId, mensaje.SucursalId, mensaje.Telefono, respuesta, ct);
}
