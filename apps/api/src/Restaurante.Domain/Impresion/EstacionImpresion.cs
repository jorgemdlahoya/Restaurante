namespace Restaurante.Domain.Impresion;

/// <summary>Estación a la que sirve una impresora: el mostrador (comprobante) o la cocina (comanda).</summary>
[Flags]
public enum EstacionImpresion
{
    Ninguna = 0,
    Mostrador = 1,
    Cocina = 2,
}
