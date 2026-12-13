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

    public void EsperarCantidad(Guid varianteId) => VarianteEnEspera = varianteId;

    public void DejarDeEsperar() => VarianteEnEspera = null;

    public void Terminar()
    {
        Terminada = true;
        VarianteEnEspera = null;
    }
}
