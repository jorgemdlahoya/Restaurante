using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Privacidad;

namespace Restaurante.Infrastructure.Privacidad;

/// <summary>
/// Lee el aviso de privacidad de <c>{carpeta}/{slug}.json</c> (o <c>_predeterminado.json</c> si el restaurante no
/// tiene archivo). Guarda en caché por ruta la fecha de modificación y la última versión válida: sólo relee cuando la
/// fecha cambia, y un archivo nuevo inválido no reemplaza la versión anterior (014/RF-01, RF-03, RF-04, RF-07).
/// </summary>
public sealed class ProveedorAvisoPrivacidadArchivos : IProveedorAvisoPrivacidad
{
    private const string NombrePredeterminado = "_predeterminado";

    private static readonly JsonSerializerOptions OpcionesJson = new() { PropertyNameCaseInsensitive = true };

    private readonly string _carpeta;
    private readonly ILogger<ProveedorAvisoPrivacidadArchivos> _log;
    private readonly ConcurrentDictionary<string, EntradaCache> _cache = new(StringComparer.Ordinal);

    public ProveedorAvisoPrivacidadArchivos(
        OpcionesAvisosPrivacidad opciones, ILogger<ProveedorAvisoPrivacidadArchivos> log)
    {
        _carpeta = Path.GetFullPath(opciones.Carpeta);
        _log = log;
    }

    // Instantánea inmutable: se publica de una vez para que la lectura sin bloqueo nunca vea un estado a medias.
    private sealed record Estado(DateTime FechaModificacionUtc, AvisoPrivacidad? UltimoValido);

    private sealed class EntradaCache
    {
        public SemaphoreSlim Bloqueo { get; } = new(1, 1);

        public volatile Estado? Estado;
    }

    public async Task<AvisoPrivacidad?> ObtenerAsync(string slugRestaurante, CancellationToken ct)
    {
        var rutaPropia = ResolverRuta(slugRestaurante);
        if (rutaPropia is null)
        {
            return null;
        }

        var ruta = File.Exists(rutaPropia) ? rutaPropia : ResolverRuta(NombrePredeterminado);
        if (ruta is null || !File.Exists(ruta))
        {
            return null;
        }

        return await ObtenerDeArchivoAsync(ruta, ct);
    }

    // La ruta final debe quedar directamente dentro de la carpeta (014/RNF-01).
    private string? ResolverRuta(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug)
            || slug.Contains('/') || slug.Contains('\\') || slug.Contains('\0') || slug.Contains(".."))
        {
            return null;
        }

        var ruta = Path.GetFullPath(Path.Combine(_carpeta, slug + ".json"));
        var prefijo = _carpeta.EndsWith(Path.DirectorySeparatorChar) ? _carpeta : _carpeta + Path.DirectorySeparatorChar;
        return ruta.StartsWith(prefijo, StringComparison.Ordinal) ? ruta : null;
    }

    private async Task<AvisoPrivacidad?> ObtenerDeArchivoAsync(string ruta, CancellationToken ct)
    {
        var entrada = _cache.GetOrAdd(ruta, _ => new EntradaCache());
        var fecha = FechaModificacion(ruta);
        if (fecha is null)
        {
            return entrada.Estado?.UltimoValido;
        }

        var estado = entrada.Estado;
        if (estado is not null && estado.FechaModificacionUtc == fecha)
        {
            return estado.UltimoValido;
        }

        // Una sola relectura por ruta: el resto espera y reutiliza el resultado (014/RF-07).
        await entrada.Bloqueo.WaitAsync(ct);
        try
        {
            fecha = FechaModificacion(ruta);
            estado = entrada.Estado;
            if (fecha is null)
            {
                return estado?.UltimoValido;
            }

            if (estado is not null && estado.FechaModificacionUtc == fecha)
            {
                return estado.UltimoValido;
            }

            var valido = await LeerValidoAsync(ruta, estado?.UltimoValido, ct) ?? estado?.UltimoValido;
            entrada.Estado = new Estado(fecha.Value, valido);
            return valido;
        }
        finally
        {
            entrada.Bloqueo.Release();
        }
    }

    private static DateTime? FechaModificacion(string ruta)
    {
        try
        {
            return File.Exists(ruta) ? File.GetLastWriteTimeUtc(ruta) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Devuelve el aviso si el archivo es legible y válido; si no, registra la alerta y devuelve null.
    private async Task<AvisoPrivacidad?> LeerValidoAsync(string ruta, AvisoPrivacidad? anterior, CancellationToken ct)
    {
        IReadOnlyList<string> errores;
        try
        {
            var texto = await File.ReadAllTextAsync(ruta, ct);
            var aviso = JsonSerializer.Deserialize<AvisoPrivacidad>(texto, OpcionesJson);
            errores = ValidadorAvisoPrivacidad.Errores(aviso);
            if (errores.Count == 0)
            {
                return aviso;
            }
        }
        catch (JsonException ex)
        {
            errores = [$"JSON inválido: {ex.Message}"];
        }
        catch (IOException ex)
        {
            errores = [$"archivo ilegible: {ex.Message}"];
        }
        catch (UnauthorizedAccessException ex)
        {
            errores = [$"archivo ilegible: {ex.Message}"];
        }

        var detalle = string.Join("; ", errores);
        if (anterior is null)
        {
            _log.LogError(
                "Aviso de privacidad inválido en {Ruta} y sin versión válida previa; no se publica. Errores: {Errores}",
                ruta, detalle);
        }
        else
        {
            _log.LogWarning(
                "Aviso de privacidad inválido en {Ruta}; se conserva la versión anterior. Errores: {Errores}",
                ruta, detalle);
        }

        return null;
    }
}
