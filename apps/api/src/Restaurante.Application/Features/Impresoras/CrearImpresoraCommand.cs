using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Features.Impresoras;

public sealed record CrearImpresoraCommand(string Nombre, int? Ancho, IReadOnlyList<string> Estaciones)
    : IRequest<ImpresoraConCodigoDto>, IDatosImpresora;

public sealed class CrearImpresoraValidator : ValidadorDatosImpresora<CrearImpresoraCommand>;

/// <summary>Registra una impresora: guarda la huella y devuelve el código en claro una sola vez (021/RF-02).</summary>
public sealed class CrearImpresoraHandler(
    IDispositivoImpresionRepository impresoras,
    IGeneradorCodigoVinculacion generador,
    IContextoRestaurante contextoRestaurante,
    IContextoSucursal contextoSucursal,
    IReloj reloj) : IRequestHandler<CrearImpresoraCommand, ImpresoraConCodigoDto>
{
    public async Task<ImpresoraConCodigoDto> Handle(CrearImpresoraCommand request, CancellationToken ct)
    {
        var restauranteId = contextoRestaurante.RestauranteId
            ?? throw new InvalidOperationException("No se puede registrar una impresora fuera del ámbito de un restaurante.");
        var sucursalId = contextoSucursal.SucursalId
            ?? throw new InvalidOperationException("No se puede registrar una impresora fuera del ámbito de una sucursal.");

        var nombre = request.Nombre.Trim();
        if (await impresoras.ExisteNombreAsync(nombre, null, ct))
        {
            throw new ConflictoException(MensajesImpresoras.NombreRepetido);
        }

        var (codigo, huella) = generador.Generar();
        var dispositivo = DispositivoImpresion.Crear(
            restauranteId, sucursalId, nombre, ConversorEstaciones.Ancho(request.Ancho),
            ConversorEstaciones.Unir(request.Estaciones), huella, reloj.Ahora);
        impresoras.Agregar(dispositivo);
        await impresoras.GuardarCambiosAsync(ct);

        return ImpresoraConCodigoDto.Desde(dispositivo, codigo);
    }
}
