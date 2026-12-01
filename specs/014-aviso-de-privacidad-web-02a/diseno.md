---
feature: 014-aviso-de-privacidad-web-02a
estado: borrador
---
# Diseño: Aviso de privacidad (WEB-02a)

## Enfoque elegido y alternativas descartadas

- **División de WEB-02 (decisión del usuario):** 014 publica el aviso; 015 registrará el pedido y el consentimiento usando la versión vigente del aviso.
- **Elegido (decisión del usuario, A1): un archivo JSON por restaurante** (`{slug}.json`) en una carpeta configurable, con el formato de P-44 y recarga sin reiniciar.
- **Descartado (A2): aviso en base de datos con pantalla de edición**: más cómodo para el restaurante, pero más trabajo y se aleja del archivo versionado del backlog; puede llegar después.
- **Descartado (B): un solo aviso de la plataforma**: todos los restaurantes compartirían responsable y texto, y el responsable de los datos es cada restaurante.
- **Llamadas del agente (aceptadas con la propuesta):**
  - recarga por fecha de modificación en cada consulta, en lugar de `IOptionsMonitor`/`FileSystemWatcher`, que fallan con volúmenes de Docker; cumple el objetivo del backlog (cambiar sin reiniciar);
  - `_predeterminado.json` como respaldo para QA/staging y la suite completa; en producción no se coloca;
  - en Docker Compose se monta `./avisos` del servidor como volumen de sólo lectura en `/app/avisos`;
  - el enlace "Aviso de privacidad" va al pie de las páginas públicas.

## Arquitectura

Sobre la Clean Architecture de 001–013:

- **Domain** (`Privacidad/`): `AvisoPrivacidad` (registro inmutable con `Responsable` y `SeccionAviso`) y `ValidadorAvisoPrivacidad.Errores(...)` (función pura con las reglas de RF-02).
- **Application** (`Features/Privacidad/`): `IProveedorAvisoPrivacidad` (`Task<AvisoPrivacidad?> ObtenerAsync(string slug, CancellationToken ct)`), `ObtenerAvisoPrivacidadQuery` y `AvisoPrivacidadDto`.
- **Infrastructure** (`Privacidad/`): `ProveedorAvisoPrivacidadArchivos` (singleton): resuelve `{slug}.json` o `_predeterminado.json`, compara la fecha de modificación con su caché por archivo, deserializa con `System.Text.Json`, valida y guarda la última versión válida; registra alertas con `ILogger`. Depende de `IAvisosPrivacidadOpciones` (carpeta) y de una abstracción de sistema de archivos (`IArchivosAviso`) para las pruebas.
- **WebApi**: `AvisoPrivacidadController` en `api/r/{slug}` con `[EndpointAnonimo]`; `ConfiguracionEntorno` lee `AVISOS_PRIVACIDAD_DIR` (por defecto `avisos` relativo al directorio de la aplicación).
- **Despliegue**: `docker-compose.yml` monta `./avisos:/app/avisos:ro` en `api` y define `AVISOS_PRIVACIDAD_DIR=/app/avisos`; el repositorio incluye `avisos/_predeterminado.json` (ejemplo del backlog con datos ficticios) y `avisos/README.md`.
- **Frontend** (`apps/web/src/publico/`): `apiAviso.ts`, `AvisoPrivacidadPagina` (ruta `/r/:slug/aviso-de-privacidad`) y `PiePublico` (enlace "Aviso de privacidad") en `DirectorioPagina`, `SucursalPublicaPagina` y `PedidoPagina`.

## Componentes

- **`ValidadorAvisoPrivacidad`** (Domain, puro): lista de errores por campo según RF-02 (texto no vacío tras `Trim`, fecha `AAAA-MM-DD` válida, al menos una sección con título y un párrafo no vacío). Cubre: RF-02
- **`ProveedorAvisoPrivacidadArchivos`** (Infrastructure):
  - archivo `Path.Combine(carpeta, slug + ".json")`, con comprobación de que la ruta resultante queda dentro de la carpeta; si no existe, `_predeterminado.json`;
  - caché por ruta `{ fechaModificacion, aviso válido o null }`; si la fecha no cambió, no relee;
  - si cambió: lee y valida; válido → reemplaza; inválido o ilegible → conserva el anterior y registra `LogWarning` con archivo y motivo (`LogError` si no hay anterior);
  - seguro para varios hilos (`ConcurrentDictionary` + bloqueo por archivo al recargar).
  Cubre: RF-01, RF-03, RF-04, RF-07, RNF-01, RNF-02
- **`ObtenerAvisoPrivacidadHandler`** (Application): usa el slug del contexto del restaurante; `null` → `NoEncontradoException("Aviso de privacidad no disponible")`. Cubre: RF-05, RF-06, RF-07
- **`AvisoPrivacidadController`** (WebApi): `GET aviso-privacidad`, anónimo; el 404 del restaurante viene del middleware existente. Cubre: RF-05, RF-06
- **`AvisoPrivacidadPagina`** (Frontend): `EncabezadoPublico`; título `h1`; "Última actualización: {fecha}" con `Intl.DateTimeFormat('es-MX', { dateStyle: 'long' })` sobre la fecha sin zona; bloque del responsable; una sección (`h2` + párrafos) por cada una; avisos de no disponible y de error. Cubre: RF-08, RF-09
- **`PiePublico`** (Frontend): pie con el enlace "Aviso de privacidad"; se añade a las tres páginas públicas (el directorio ya tiene "Acceso del personal": ambos enlaces conviven). Cubre: RF-10

## Datos

- Sin tablas ni migraciones.
- Archivo (`avisos/{slug}.json` o `avisos/_predeterminado.json`), formato de P-44:
  ```json
  { "version": "1.0", "fechaActualizacion": "2026-11-10", "titulo": "Aviso de Privacidad",
    "responsable": { "razonSocial": "", "nombreComercial": "", "domicilio": "", "correoContacto": "", "telefonoContacto": "" },
    "secciones": [ { "titulo": "Datos personales que recabamos", "parrafos": ["Nombre y número de WhatsApp."] } ],
    "textoConsentimiento": "Acepto el Aviso de Privacidad y autorizo recibir por WhatsApp mensajes relacionados con mi pedido (código de confirmación y aviso de orden lista).",
    "textoBienvenidaWhatsApp": "Consulta nuestro Aviso de Privacidad en {url}" }
  ```
- Respuesta de la API: los mismos campos (`responsable.nombreComercial` y `telefonoContacto` como `null` si faltan o están vacíos).

## Manejo de errores

- 404 `application/problem+json`: "Restaurante no disponible" (middleware) y "Aviso de privacidad no disponible".
- Archivo inválido (JSON roto, campo faltante, fecha mal formada): se conserva la última versión válida; log con archivo y lista de errores. Sin versión válida previa → 404.
- Archivo ilegible (permisos, borrado mientras se lee): igual que inválido.
- Frontend: 404 → "Aviso de privacidad no disponible"; otro error → "No se pudo cargar el aviso de privacidad. Inténtalo de nuevo.".

## Estrategia de pruebas

- **Domain (xUnit)**: `ValidadorAvisoPrivacidad` en tabla: el ejemplo del backlog es válido; falta cada campo obligatorio, texto en blanco, fecha `10/11/2026`, sin secciones, sección sin párrafos → error; opcionales vacíos aceptados (`014/RF-02`).
- **Infrastructure (xUnit, carpeta temporal)**: archivo del restaurante frente a `_predeterminado.json` (`014/RF-01`); cambiar el archivo cambia la versión sin reiniciar (`014/RF-03`); archivo nuevo inválido conserva la versión anterior y registra la alerta (logger de prueba) (`014/RF-04`); sin cambios no relee (contador de lecturas) (RNF-02); un slug con `..` no sale de la carpeta (RNF-01).
- **WebApi (xUnit + `FabricaApi` con carpeta temporal)**: 200 sin token con los campos exactos (`014/RF-05`); 404 de restaurante inexistente o inactivo y de aviso no disponible (`014/RF-06`).
- **Frontend (Vitest)**: formato de "Última actualización" y bloque del responsable con y sin opcionales.
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**: la página con responsable y secciones (`014/RF-08`); no disponible y error (`014/RF-09`); el enlace al pie del directorio, de la sucursal y de "Tu pedido" (`014/RF-10`).
- **Playwright e2e-stack**: con `_predeterminado.json` montado, un restaurante nuevo muestra el aviso de ejemplo en `/r/{slug}/aviso-de-privacidad` y el enlace del directorio lleva a él.
- Todos los nombres llevan el prefijo `014/RF-NN:`.
