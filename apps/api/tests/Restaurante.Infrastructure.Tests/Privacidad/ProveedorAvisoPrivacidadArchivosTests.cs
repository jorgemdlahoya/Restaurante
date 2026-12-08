using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Restaurante.Domain.Privacidad;
using Restaurante.Infrastructure.Privacidad;

namespace Restaurante.Infrastructure.Tests.Privacidad;

public sealed class ProveedorAvisoPrivacidadArchivosTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "avisos-" + Guid.NewGuid().ToString("N"));
    private readonly string _carpeta;
    private readonly RegistroLogs<ProveedorAvisoPrivacidadArchivos> _log = new();
    private int _marca;

    public ProveedorAvisoPrivacidadArchivosTests()
    {
        _carpeta = Path.Combine(_raiz, "avisos");
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private sealed class RegistroLogs<T> : ILogger<T>
    {
        public ConcurrentQueue<(LogLevel Nivel, string Mensaje)> Entradas { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entradas.Enqueue((logLevel, formatter(state, exception)));
    }

    private ProveedorAvisoPrivacidadArchivos Crear() => new(new OpcionesAvisosPrivacidad(_carpeta), _log);

    private static string Json(string version) => JsonSerializer.Serialize(new
    {
        version,
        fechaActualizacion = "2026-11-10",
        titulo = "Aviso de Privacidad",
        responsable = new
        {
            razonSocial = "Restaurante de Ejemplo S.A. de C.V.",
            domicilio = "Calle Falsa 123, Ciudad de México",
            correoContacto = "privacidad@ejemplo.test",
        },
        secciones = new[] { new { titulo = "Datos que recabamos", parrafos = new[] { "Nombre y número de WhatsApp." } } },
        textoConsentimiento = "Acepto el Aviso de Privacidad.",
        textoBienvenidaWhatsApp = "Consulta nuestro Aviso de Privacidad en {url}",
    });

    // Cada escritura recibe una fecha de modificación distinta y explícita: no depende de la resolución del reloj.
    private void Escribir(string nombre, string contenido)
    {
        var ruta = Path.Combine(_carpeta, nombre);
        File.WriteAllText(ruta, contenido);
        File.SetLastWriteTimeUtc(ruta, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(++_marca));
    }

    [Fact(DisplayName = "014/RF-01: usa el archivo del restaurante y si falta el predeterminado")]
    public async Task Usa_el_archivo_propio_y_si_falta_el_predeterminado()
    {
        Escribir("_predeterminado.json", Json("predeterminado"));
        Escribir("mi-resto.json", Json("propio"));
        var proveedor = Crear();

        var propio = await proveedor.ObtenerAsync("mi-resto", CancellationToken.None);
        var otro = await proveedor.ObtenerAsync("otro-resto", CancellationToken.None);

        Assert.Equal("propio", propio?.Version);
        Assert.Equal("predeterminado", otro?.Version);
        Assert.Equal("Restaurante de Ejemplo S.A. de C.V.", propio?.Responsable?.RazonSocial);
        Assert.Equal("Datos que recabamos", propio?.Secciones?[0]?.Titulo);
    }

    [Fact(DisplayName = "014/RF-01: sin archivo propio ni predeterminado devuelve null")]
    public async Task Sin_ningun_archivo_devuelve_null()
    {
        var proveedor = Crear();

        Assert.Null(await proveedor.ObtenerAsync("mi-resto", CancellationToken.None));
    }

    [Fact(DisplayName = "014/RF-01: la carpeta inexistente no falla, devuelve null")]
    public async Task Carpeta_inexistente_devuelve_null()
    {
        var proveedor = new ProveedorAvisoPrivacidadArchivos(
            new OpcionesAvisosPrivacidad(Path.Combine(_raiz, "no-existe")), _log);

        Assert.Null(await proveedor.ObtenerAsync("mi-resto", CancellationToken.None));
    }

    [Fact(DisplayName = "014/RF-03: un cambio en el archivo se usa en la siguiente consulta")]
    public async Task Un_cambio_en_el_archivo_se_usa_en_la_siguiente_consulta()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var proveedor = Crear();
        Assert.Equal("1.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);

        Escribir("mi-resto.json", Json("2.0"));

        Assert.Equal("2.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);
    }

    [Fact(DisplayName = "014/RF-04: un archivo nuevo inválido conserva la versión anterior y registra una alerta")]
    public async Task Archivo_invalido_conserva_la_version_anterior_y_registra_alerta()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var proveedor = Crear();
        Assert.Equal("1.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);

        Escribir("mi-resto.json", "{ esto no es json");
        var tras = await proveedor.ObtenerAsync("mi-resto", CancellationToken.None);
        var otraVez = await proveedor.ObtenerAsync("mi-resto", CancellationToken.None);

        Assert.Equal("1.0", tras?.Version);
        Assert.Equal("1.0", otraVez?.Version);
        var alerta = Assert.Single(_log.Entradas, e => e.Nivel == LogLevel.Warning);
        Assert.Contains("mi-resto.json", alerta.Mensaje);

        Escribir("mi-resto.json", Json("2.0"));
        Assert.Equal("2.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);
    }

    [Fact(DisplayName = "014/RF-04: un archivo con campos inválidos conserva la anterior y lista los errores")]
    public async Task Archivo_con_campos_invalidos_lista_los_errores()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var proveedor = Crear();
        await proveedor.ObtenerAsync("mi-resto", CancellationToken.None);

        Escribir("mi-resto.json", Json("2.0").Replace("2026-11-10", "10/11/2026"));
        var aviso = await proveedor.ObtenerAsync("mi-resto", CancellationToken.None);

        Assert.Equal("1.0", aviso?.Version);
        var alerta = Assert.Single(_log.Entradas, e => e.Nivel == LogLevel.Warning);
        Assert.Contains("fechaActualizacion", alerta.Mensaje);
    }

    [Fact(DisplayName = "014/RF-04: sin versión válida previa un archivo inválido devuelve null y registra un error")]
    public async Task Sin_version_previa_un_archivo_invalido_devuelve_null_y_registra_error()
    {
        Escribir("mi-resto.json", "{ roto");
        var proveedor = Crear();

        Assert.Null(await proveedor.ObtenerAsync("mi-resto", CancellationToken.None));
        Assert.Null(await proveedor.ObtenerAsync("mi-resto", CancellationToken.None));
        var error = Assert.Single(_log.Entradas, e => e.Nivel == LogLevel.Error);
        Assert.Contains("mi-resto.json", error.Mensaje);

        Escribir("mi-resto.json", Json("1.0"));
        Assert.Equal("1.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);
    }

    [Fact(DisplayName = "014/RF-04: tras un error de lectura transitorio se reintenta en la siguiente consulta")]
    public async Task Tras_un_error_de_lectura_transitorio_se_reintenta()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var proveedor = Crear();
        Assert.Equal("1.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);

        Escribir("mi-resto.json", Json("2.0"));
        var ruta = Path.Combine(_carpeta, "mi-resto.json");
        AvisoPrivacidad? durante;
        using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            durante = await Leer(proveedor);
        }

        Assert.Equal("1.0", durante?.Version);
        Assert.Equal("2.0", (await Leer(proveedor))?.Version);
    }

    [Fact(DisplayName = "014/RF-04: sin versión previa un error de lectura transitorio se reintenta")]
    public async Task Sin_version_previa_un_error_de_lectura_transitorio_se_reintenta()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var ruta = Path.Combine(_carpeta, "mi-resto.json");
        var proveedor = Crear();
        using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(await Leer(proveedor));
        }

        Assert.Equal("1.0", (await Leer(proveedor))?.Version);
    }

    [Fact(DisplayName = "014/RF-03: un cambio de longitud con la misma fecha se relee")]
    public async Task Un_cambio_de_longitud_con_la_misma_fecha_se_relee()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var ruta = Path.Combine(_carpeta, "mi-resto.json");
        var proveedor = Crear();
        Assert.Equal("1.0", (await Leer(proveedor))?.Version);

        var fecha = File.GetLastWriteTimeUtc(ruta);
        File.WriteAllText(ruta, Json("2.0.1"));
        File.SetLastWriteTimeUtc(ruta, fecha);

        Assert.Equal("2.0.1", (await Leer(proveedor))?.Version);
    }

    private static Task<AvisoPrivacidad?> Leer(ProveedorAvisoPrivacidadArchivos proveedor) =>
        proveedor.ObtenerAsync("mi-resto", CancellationToken.None);

    [Fact(DisplayName = "014/RNF-02: sin cambios no relee el archivo")]
    public async Task Sin_cambios_no_relee_el_archivo()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var ruta = Path.Combine(_carpeta, "mi-resto.json");
        var proveedor = Crear();
        Assert.Equal("1.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);

        // Se destruye el contenido conservando fecha y longitud: si se releyera, quedaría la alerta.
        var fecha = File.GetLastWriteTimeUtc(ruta);
        File.WriteAllText(ruta, "{ roto" + new string(' ', (int)new FileInfo(ruta).Length - 6));
        File.SetLastWriteTimeUtc(ruta, fecha);

        Assert.Equal("1.0", (await proveedor.ObtenerAsync("mi-resto", CancellationToken.None))?.Version);
        Assert.Empty(_log.Entradas);
    }

    [Theory(DisplayName = "014/RNF-01: un slug con '..' no sale de la carpeta")]
    [InlineData("../secreto")]
    [InlineData("..\\secreto")]
    [InlineData("../../secreto")]
    [InlineData("sub/../../secreto")]
    [InlineData("/secreto")]
    [InlineData("")]
    public async Task Un_slug_con_puntos_no_sale_de_la_carpeta(string slug)
    {
        // Archivo válido fuera de la carpeta de avisos, con el nombre al que apuntaría el slug.
        File.WriteAllText(Path.Combine(_raiz, "secreto.json"), Json("fuera"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(_raiz)!, "secreto.json"), Json("fuera"));
        try
        {
            var proveedor = Crear();

            Assert.Null(await proveedor.ObtenerAsync(slug, CancellationToken.None));
        }
        finally
        {
            File.Delete(Path.Combine(Path.GetDirectoryName(_raiz)!, "secreto.json"));
        }
    }

    [Fact(DisplayName = "014/RF-07: muchas consultas simultáneas tras un cambio devuelven la versión nueva")]
    public async Task Muchas_consultas_simultaneas_tras_un_cambio_devuelven_la_version_nueva()
    {
        Escribir("mi-resto.json", Json("1.0"));
        var proveedor = Crear();
        await proveedor.ObtenerAsync("mi-resto", CancellationToken.None);

        Escribir("mi-resto.json", Json("2.0"));
        var consultas = Enumerable.Range(0, 200)
            .Select(_ => Task.Run(() => proveedor.ObtenerAsync("mi-resto", CancellationToken.None)));
        var avisos = await Task.WhenAll(consultas);

        Assert.All(avisos, a => Assert.Equal("2.0", a?.Version));
        Assert.Empty(_log.Entradas);
    }
}
