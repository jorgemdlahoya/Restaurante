using Restaurante.Domain.Comun;

namespace Restaurante.Domain.WhatsApp;

/// <summary>Sesión de un cliente con una sucursal por WhatsApp (023/RF-14, RF-20).</summary>
public sealed class ConversacionWhatsApp : IEntidadDeSucursal
{
    public static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(30);

    // Requerido por EF Core.
    private ConversacionWhatsApp()
    {
        Telefono = string.Empty;
    }

    private ConversacionWhatsApp(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        Telefono = telefono;
        UltimaActividad = ahora;
        Terminada = false;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Telefono { get; private set; }
    public Guid? CategoriaId { get; private set; }
    public DateTimeOffset UltimaActividad { get; private set; }
    public bool Terminada { get; private set; }

    public static ConversacionWhatsApp Iniciar(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora)
    {
        TelefonoWhatsApp.ExigirE164(telefono);
        return new ConversacionWhatsApp(restauranteId, sucursalId, telefono, ahora);
    }

    public bool EstaVigente(DateTimeOffset ahora) => !Terminada && ahora - UltimaActividad < Vigencia;

    /// <summary>Anota la actividad y el último contexto de navegación; reactiva la conversación.</summary>
    public void Registrar(DateTimeOffset ahora, Guid? categoriaId)
    {
        UltimaActividad = ahora;
        CategoriaId = categoriaId;
        Terminada = false;
    }

    /// <summary>Variante cuya cantidad se espera como siguiente mensaje (024/RF-05).</summary>
    public Guid? VarianteEnEspera { get; private set; }

    /// <summary>Grupo de opciones que se está preguntando (026/RF-05).</summary>
    public Guid? GrupoEnCurso { get; private set; }

    /// <summary>Opciones elegidas hasta ahora, en orden de elección (026/RF-05).</summary>
    public IReadOnlyList<Guid> OpcionesElegidas { get; private set; } = new List<Guid>();

    /// <summary>Línea del carrito cuya nueva cantidad se espera como siguiente mensaje (027/RF-07).</summary>
    public Guid? LineaEnEspera { get; private set; }

    /// <summary>Pasa a esperar la nueva cantidad de una línea; borra la variante y la elección de opciones.</summary>
    public void EsperarCantidadDeLinea(Guid lineaId)
    {
        LineaEnEspera = lineaId;
        VarianteEnEspera = null;
        GrupoEnCurso = null;
        OpcionesElegidas = new List<Guid>();
    }

    /// <summary>Empieza la elección de opciones de una variante: fija variante y primer grupo, sin opciones.</summary>
    public void EmpezarEleccion(Guid varianteId, Guid primerGrupoId)
    {
        LineaEnEspera = null;
        VarianteEnEspera = varianteId;
        GrupoEnCurso = primerGrupoId;
        OpcionesElegidas = new List<Guid>();
    }

    /// <summary>Añade la opción al final; la ignora si ya estaba elegida.</summary>
    public void ElegirOpcion(Guid opcionId)
    {
        if (OpcionesElegidas.Contains(opcionId)) return;
        OpcionesElegidas = OpcionesElegidas.Append(opcionId).ToList();
    }

    public void AvanzarAGrupo(Guid grupoId) => GrupoEnCurso = grupoId;

    public void QuitarOpciones(IEnumerable<Guid> opcionIds)
    {
        var quitar = opcionIds.ToHashSet();
        OpcionesElegidas = OpcionesElegidas.Where(o => !quitar.Contains(o)).ToList();
    }

    /// <summary>Pasa a esperar la cantidad: conserva las opciones y deja de preguntar grupos.</summary>
    public void EsperarCantidad(Guid varianteId)
    {
        LineaEnEspera = null;
        VarianteEnEspera = varianteId;
        GrupoEnCurso = null;
    }

    public void DejarDeEsperar()
    {
        LineaEnEspera = null;
        VarianteEnEspera = null;
        GrupoEnCurso = null;
        OpcionesElegidas = new List<Guid>();
    }

    public void Terminar()
    {
        Terminada = true;
        DejarDeEsperar();
    }
}
