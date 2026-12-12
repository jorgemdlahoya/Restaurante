using System.Text.Json;
using FluentValidation;
using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Comun;

namespace Restaurante.Application.Features.WhatsApp.Buzon;

/// <summary>Mensaje del buzón simulado: <c>contenido</c> es el JSON de la Cloud API como objeto (023/RF-25).</summary>
public sealed record MensajeBuzonWhatsAppDto(DateTimeOffset Fecha, string Tipo, JsonElement Contenido);

/// <summary>Mensajes salientes de un teléfono en el buzón simulado, por fecha ascendente (023/RF-25). Sólo modo de pruebas.</summary>
public sealed record ListarBuzonWhatsAppQuery(string? Telefono) : IRequest<IReadOnlyList<MensajeBuzonWhatsAppDto>>;

public sealed class ListarBuzonWhatsAppValidator : AbstractValidator<ListarBuzonWhatsAppQuery>
{
    public const string MensajeTelefonoInvalido = "El teléfono debe cumplir +52 seguido de 10 dígitos.";

    public ListarBuzonWhatsAppValidator()
    {
        RuleFor(x => x.Telefono)
            .Must(t => t is not null && TelefonoMexico.Normalizar(t) == t)
            .WithMessage(MensajeTelefonoInvalido);
    }
}

public sealed class ListarBuzonWhatsAppHandler(IBuzonWhatsAppRepository buzon)
    : IRequestHandler<ListarBuzonWhatsAppQuery, IReadOnlyList<MensajeBuzonWhatsAppDto>>
{
    public async Task<IReadOnlyList<MensajeBuzonWhatsAppDto>> Handle(
        ListarBuzonWhatsAppQuery request, CancellationToken ct)
    {
        var mensajes = await buzon.ListarPorTelefonoAsync(request.Telefono!, ct);
        return mensajes
            .Select(m => new MensajeBuzonWhatsAppDto(m.CreadoEn, m.Tipo, JsonDocument.Parse(m.Contenido).RootElement.Clone()))
            .ToList();
    }
}
