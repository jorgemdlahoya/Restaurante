using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresoras;

/// <summary>Impresora registrada; <c>Ancho</c> es 58 u 80 y <c>Estaciones</c> sale en orden Mostrador, Cocina.</summary>
public sealed record ImpresoraDto(Guid Id, string Nombre, int Ancho, IReadOnlyList<string> Estaciones)
{
    public static ImpresoraDto Desde(DispositivoImpresion d) =>
        new(d.Id, d.Nombre, (int)d.Ancho, NombresEstaciones(d.Estaciones));

    internal static IReadOnlyList<string> NombresEstaciones(EstacionImpresion estaciones)
    {
        var nombres = new List<string>(2);
        if (estaciones.HasFlag(EstacionImpresion.Mostrador)) nombres.Add(nameof(EstacionImpresion.Mostrador));
        if (estaciones.HasFlag(EstacionImpresion.Cocina)) nombres.Add(nameof(EstacionImpresion.Cocina));
        return nombres;
    }
}

/// <summary>Respuesta del alta y la regeneración: incluye el código en claro, que no se vuelve a mostrar.</summary>
public sealed record ImpresoraConCodigoDto(
    Guid Id, string Nombre, int Ancho, IReadOnlyList<string> Estaciones, string CodigoVinculacion)
{
    public static ImpresoraConCodigoDto Desde(DispositivoImpresion d, string codigo) =>
        new(d.Id, d.Nombre, (int)d.Ancho, ImpresoraDto.NombresEstaciones(d.Estaciones), codigo);

    /// <summary>Omite el código de vinculación: un registro accidental del resultado no debe filtrar el secreto (Art. 1.5).</summary>
    public override string ToString() =>
        $"{nameof(ImpresoraConCodigoDto)} {{ Id = {Id}, Nombre = {Nombre}, Ancho = {Ancho} }}";
}
