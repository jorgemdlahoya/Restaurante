using FluentValidation;

namespace Restaurante.Application.Features.GruposModificadores;

/// <summary>Regla común de las peticiones de vínculo: el grupo es obligatorio (009/RF-13).</summary>
internal static class VinculoPeticionValidator
{
    public const string GrupoObligatorio = "El grupo es obligatorio";

    /// <summary>Exige un <c>grupoId</c> presente y distinto de <see cref="Guid.Empty"/>.</summary>
    public static IRuleBuilderOptions<T, Guid?> ConGrupoObligatorio<T>(this IRuleBuilder<T, Guid?> regla) =>
        regla.Must(id => id is { } valor && valor != Guid.Empty).WithMessage(GrupoObligatorio);
}
