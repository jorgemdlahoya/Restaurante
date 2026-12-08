using System.Text.RegularExpressions;
using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Pedidos;

/// <summary>Constancia de que el cliente aceptó el Aviso de Privacidad al hacer un pedido (015/RF-09).</summary>
public sealed partial class Consentimiento : IEntidadDeSucursal
{
    [GeneratedRegex(@"^\+52\d{10}$")]
    private static partial Regex TelefonoMexicano();

    // Requerido por EF Core.
    private Consentimiento()
    {
        Telefono = string.Empty;
        VersionAviso = string.Empty;
    }

    private Consentimiento(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, string telefono, string versionAviso,
        CanalPedido canal, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        PedidoId = pedidoId;
        Telefono = telefono;
        VersionAviso = versionAviso;
        Canal = canal;
        OtorgadoEn = ahora;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid PedidoId { get; private set; }
    public string Telefono { get; private set; }
    public string VersionAviso { get; private set; }
    public CanalPedido Canal { get; private set; }
    public DateTimeOffset OtorgadoEn { get; private set; }

    internal static bool EsTelefonoE164(string? telefono) => telefono is not null && TelefonoMexicano().IsMatch(telefono);

    public static Consentimiento Crear(
        Guid restauranteId, Guid sucursalId, Guid pedidoId, string telefono, string versionAviso,
        CanalPedido canal, DateTimeOffset ahora)
    {
        if (!EsTelefonoE164(telefono))
        {
            throw new ArgumentException("El teléfono debe venir normalizado (E.164).", nameof(telefono));
        }

        if (string.IsNullOrWhiteSpace(versionAviso))
        {
            throw new ArgumentException("La versión del aviso es obligatoria.", nameof(versionAviso));
        }

        return new Consentimiento(restauranteId, sucursalId, pedidoId, telefono, versionAviso, canal, ahora);
    }
}
