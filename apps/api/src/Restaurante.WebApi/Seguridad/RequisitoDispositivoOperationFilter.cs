using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Restaurante.WebApi.Seguridad;

/// <summary>
/// Declara el requisito del código de vinculación (cabecera <c>X-Codigo-Dispositivo</c>) en las operaciones con
/// <c>[Authorize(AuthenticationSchemes = "Dispositivo")]</c>: la cola del teléfono (021/RF-13).
/// </summary>
public sealed class RequisitoDispositivoOperationFilter : IOperationFilter
{
    public const string EsquemaDispositivo = AutenticacionDispositivo.Esquema;

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var protegida = context.ApiDescription.ActionDescriptor.EndpointMetadata
            .OfType<AuthorizeAttribute>()
            .Any(a => a.AuthenticationSchemes == AutenticacionDispositivo.Esquema);
        if (!protegida)
        {
            return;
        }

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(EsquemaDispositivo, context.Document)] = [],
        });
    }
}
