---
feature: 031-ht-wa-envio-real-por-la-cloud-api-de-wha
estado: borrador
---
# Tareas: HT-WA: envío real por la Cloud API de WhatsApp

> **Para quien ejecute:** usa `superpowers:subagent-driven-development` (lo decide `/implementar`). Los pasos usan
> casillas `- [ ]`.

**Objetivo:** que los avisos al cliente (código, orden lista, pedido cancelado) y las respuestas del bot salgan de
verdad por la Cloud API de Meta cuando existe `WHATSAPP_ACCESS_TOKEN`, y sigan simulados cuando no.

**Arquitectura:** `IEnviadorWhatsApp` pasa a recibir un `AvisoWhatsApp` tipado y un `OrigenWhatsApp`. En
Infrastructure, `ClienteCloudApiWhatsApp` (excepción del Art. 8) hace el `POST` a Meta; `EnviadorWhatsAppCloud` arma
las plantillas y `MensajeroWhatsAppCloud` envía el JSON del bot, que se extrae de `MensajeroWhatsAppBuzon` a
`SerializadorMensajeWhatsApp`. `AddInfrastructureServices` elige las piezas reales o las simuladas según el token.

**Stack:** .NET 10 / ASP.NET Core, MediatR, xUnit. Sin dependencias nuevas (`HttpClient` de la BCL).

**Spec:** `specs/031-ht-wa-envio-real-por-la-cloud-api-de-wha/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Constitución: TDD (Art. 2); una responsabilidad por clase e inyección por constructor (Art. 3); el `HttpClient` se
  crea con `new` sólo en Infrastructure, una instancia reutilizable (Art. 8); cero secretos y nada sensible en logs
  (Art. 1.1, 1.2, 1.3, 1.5); Clean Architecture (Art. 6).
- Tests .NET: `[Fact(DisplayName = "031/RF-NN: …")]` (o `RNF-NN`). Ninguna prueba llama a `graph.facebook.com`
  (RNF-04): se usa un `HttpMessageHandler` falso que guarda la petición y devuelve la respuesta configurada.
- Valores exactos:
  - URL: `https://graph.facebook.com/v23.0/{phoneNumberId}/messages`; encabezado `Authorization: Bearer {token}`.
  - Tiempo máximo: 10 segundos (`HttpClient.Timeout`).
  - Plantillas: `codigo_pedido`, `orden_lista`, `pedido_cancelado`; idioma `es_MX`.
  - `to`: teléfono del cliente sin `+` (p. ej. `+525512345678` → `525512345678`).
  - Variable: `WHATSAPP_ACCESS_TOKEN`; vacía o ausente = envío simulado.
  - Texto simulado del código: «{código} es tu código de verificación. Este código caduca en 10 minutos.»
- Logs de envío: sólo sucursal, teléfono enmascarado (`EnviadorWhatsAppRegistro.EnmascararTelefono`), tipo de mensaje
  y `error.code` numérico de Meta. Nunca el token, el teléfono completo, el texto, el código ni cuerpos HTTP.
- No editar `specs/` ni `.claude/`.

## Puntos a vigilar en la revisión

- Un `HttpClient` que agota su tiempo lanza `TaskCanceledException` sin que se haya cancelado el `ct`: es un envío
  fallido, no una cancelación (T-03).
- Respuesta 200 sin `messages` o con `messages[0].id` vacío: fallo (T-03).
- Un motivo «Otro» con saltos de línea o varios espacios (T-02, T-04).
- Sucursal sin `PhoneNumberId`: no hay petición HTTP (T-04, T-05).
- Las pruebas existentes del buzón y de los avisos (016, 018, 020) siguen en verde tras el cambio de contrato (T-01,
  T-05).

---

### T-01 [RF-01, RF-02, RF-03, RF-07]: Aviso tipado en el contrato del enviador

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Avisos/AvisoWhatsApp.cs`,
  `apps/api/src/Restaurante.Application/Features/WhatsApp/Avisos/OrigenWhatsApp.cs`
- Modificar: `Abstracciones/IEnviadorWhatsApp.cs`, `Features/Pedidos/Verificacion/ServicioCodigoPedido.cs`,
  `Features/Tablero/Acciones/MarcarListaHandler.cs`, `Features/Tablero/Cancelacion/CancelarPedidoCajaHandler.cs`,
  `Infrastructure/WhatsApp/EnviadorWhatsAppRegistro.cs`
- Eliminar: `Features/Pedidos/Verificacion/MensajeCodigo.cs`
- Tests: dobles `EnviadorWhatsAppPrueba` de `Restaurante.Application.Tests/Dobles/PedidosEnMemoria.cs` y
  `Restaurante.WebApi.Tests/Infraestructura/PedidosEnMemoria.cs`; `AvisoListaTests`, `CancelarPedidoCajaTests`,
  `RegistrarPedidoWebCodigoTests`, `ReenviarCodigoPedidoTests` (Application); `RegistroPedidoCodigoTests`,
  `ReenviarCodigoTests` (WebApi); `EnviadorWhatsAppRegistroTests`; nuevo `AvisoWhatsAppTests`.

**Interfaces:**
- Produce:
  - `abstract record AvisoWhatsApp { abstract string TextoSimulado(); }` con
    `sealed record CodigoPedido(string Codigo)`, `sealed record OrdenLista(string NombreCliente, int Numero)`,
    `sealed record PedidoCancelado(int Numero, string Motivo)` anidados o hermanos en el mismo archivo.
  - `sealed record OrigenWhatsApp(Guid SucursalId, string NumeroVisible, string? PhoneNumberId)` con
    `static OrigenWhatsApp De(Sucursal sucursal)`.
  - `IEnviadorWhatsApp.EnviarAsync(OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso,
    CancellationToken ct) : Task<bool>`.
- Los dobles `EnviadorWhatsAppPrueba` guardan `Mensajes` como hoy, con `Texto = aviso.TextoSimulado()` y
  `NumeroSucursal = origen.NumeroVisible`, y añaden `Avisos` (lista de `(OrigenWhatsApp, string, AvisoWhatsApp)`).

- [ ] **Paso 1: Tests rojos**
  - `AvisoWhatsAppTests`: `031/RF-01: el texto simulado del código usa el formato de la plantilla de autenticación`
    (`new CodigoPedido("1234").TextoSimulado()` == «1234 es tu código de verificación. Este código caduca en 10
    minutos.»); `031/RF-02: …` (== `MensajeLista.Texto("Ana", 7)`); `031/RF-03: …` (==
    `TextosMotivoCancelacion.Mensaje(7, "Se fue la luz")`).
  - Application: `031/RF-01: el código se envía como aviso CodigoPedido con el origen de la sucursal del pedido`
    (en `RegistrarPedidoWebCodigoTests`), `031/RF-02: …OrdenLista(nombre, número)…` (en `AvisoListaTests`),
    `031/RF-03: …PedidoCancelado(número, motivo)…` (en `CancelarPedidoCajaTests`), y
    `031/RF-07: con baja de avisos no se llama al enviador` para lista y cancelación (asserting `Avisos` vacío).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~031/"` → falla de compilación/aserción.
- [ ] **Paso 3:** cambiar el contrato y los tres emisores; `ServicioCodigoPedido` deja de leer el restaurante para el
  texto (quita `IRestauranteRepository` si ya no se usa). `EnviadorWhatsAppRegistro` registra la longitud de
  `aviso.TextoSimulado()` y `origen.NumeroVisible`. Ajustar las pruebas existentes que comparan el texto completo del
  código (p. ej. `RegistroPedidoCodigoTests` y la expresión `RegexCodigo`, que pasa a `^(\d{4}) es tu código`).
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category!=Integracion"` → todo verde.
- [ ] **Paso 5:** commit `feat(031): aviso tipado en el enviador de WhatsApp`.

### T-02 [RF-04]: Limpieza de parámetros de plantilla

**Archivos:**
- Crear: `apps/api/src/Restaurante.Infrastructure/WhatsApp/LimpiadorParametrosPlantilla.cs`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/LimpiadorParametrosPlantillaTests.cs`

**Interfaces:**
- Produce: `static class LimpiadorParametrosPlantilla { static string Limpiar(string texto); static string
  LimpiarMotivo(string motivo); }`.

- [ ] **Paso 1: Tests rojos** (`[Theory]` con `DisplayName` `031/RF-04: …`):
  - `Limpiar("Ana\nMaría")` == «Ana María»; `Limpiar("  a\t\tb   c  ")` == «a b c»; `Limpiar("a\r\n\r\nb")` == «a b».
  - `LimpiarMotivo("Se fue la luz.")` == «Se fue la luz»; `LimpiarMotivo("Cerramos...\n")` == «Cerramos»;
    `LimpiarMotivo("Sin gas")` == «Sin gas».
- [ ] **Paso 2:** ejecutar → falla.
- [ ] **Paso 3:** implementar con una expresión regular `[\s]+` → `" "` y `Trim()`; `LimpiarMotivo` además
  `TrimEnd('.')` y vuelve a recortar.
- [ ] **Paso 4:** ejecutar → verde.
- [ ] **Paso 5:** commit `feat(031): limpieza de parámetros de plantilla`.

### T-03 [RF-06, RF-09, RF-11]: Cliente de la Cloud API

**Archivos:**
- Crear: `apps/api/src/Restaurante.Infrastructure/WhatsApp/ClienteCloudApiWhatsApp.cs`,
  `apps/api/src/Restaurante.Infrastructure/WhatsApp/ResultadoEnvioCloud.cs`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/ClienteCloudApiWhatsAppTests.cs` y un
  `ManejadorHttpFalso` en `tests/Restaurante.Infrastructure.Tests/WhatsApp/` (guarda la última `HttpRequestMessage` y
  su cuerpo; devuelve una respuesta o lanza lo configurado).

**Interfaces:**
- Produce: `sealed class ClienteCloudApiWhatsApp(HttpClient http, string token)` con
  `const string Version = "v23.0"`, `static HttpClient CrearHttpClient()` (`new HttpClient { Timeout =
  TimeSpan.FromSeconds(10) }`) y `Task<ResultadoEnvioCloud> EnviarAsync(string phoneNumberId, string cuerpoJson,
  CancellationToken ct)`; `sealed record ResultadoEnvioCloud(bool Exito, int? CodigoErrorMeta)`.

- [ ] **Paso 1: Tests rojos**
  - `031/RF-11: hace POST a graph.facebook.com/v23.0/{phoneNumberId}/messages con Bearer y el cuerpo tal cual`
    (método, URL, `Authorization`, `Content-Type: application/json`, cuerpo).
  - `031/RF-06: 200 con messages[0].id es éxito`; `031/RF-06: 200 sin messages es fallo sin código`;
    `031/RF-06: 400 con error.code 131030 devuelve el código`; `031/RF-06: 500 sin JSON es fallo sin código`;
    `031/RF-06: TaskCanceledException sin ct cancelado es fallo`; `031/RF-06: HttpRequestException es fallo`.
  - `031/RF-09: una cancelación pedida en ct se propaga` (`OperationCanceledException`).
- [ ] **Paso 2:** ejecutar → falla.
- [ ] **Paso 3:** implementar; no registra nada (los llamadores registran) y nunca incluye el token en excepciones.
- [ ] **Paso 4:** ejecutar → verde.
- [ ] **Paso 5:** commit `feat(031): cliente de la Cloud API de WhatsApp`.

### T-04 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-06]: Enviador real de avisos por plantilla

**Archivos:**
- Crear: `apps/api/src/Restaurante.Infrastructure/WhatsApp/EnviadorWhatsAppCloud.cs`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/EnviadorWhatsAppCloudTests.cs`

**Interfaces:**
- Consume: `AvisoWhatsApp`, `OrigenWhatsApp` (T-01), `LimpiadorParametrosPlantilla` (T-02),
  `ClienteCloudApiWhatsApp` (T-03).
- Produce: `sealed class EnviadorWhatsAppCloud(ClienteCloudApiWhatsApp cliente, ILogger<EnviadorWhatsAppCloud>
  logger) : IEnviadorWhatsApp`.

- [ ] **Paso 1: Tests rojos** (cliente real sobre `ManejadorHttpFalso`; comparar el JSON parseado):
  - `031/RF-01: el código envía codigo_pedido con el código en body y en el botón url index 0` — cuerpo esperado:
    `{"messaging_product":"whatsapp","recipient_type":"individual","to":"525512345678","type":"template",
    "template":{"name":"codigo_pedido","language":{"code":"es_MX"},"components":[{"type":"body","parameters":
    [{"type":"text","text":"1234"}]},{"type":"button","sub_type":"url","index":"0","parameters":
    [{"type":"text","text":"1234"}]}]}}` y URL con el `PhoneNumberId` del origen.
  - `031/RF-02: orden_lista lleva nombre y número en ese orden` (`"Ana"`, `"7"`).
  - `031/RF-03: pedido_cancelado lleva número y motivo en ese orden`.
  - `031/RF-04: el nombre y el motivo se limpian antes de enviarse` (`"Ana\nMaría"`, `"Se fue\tla luz."` →
    «Ana María», «Se fue la luz»).
  - `031/RF-05: sin PhoneNumberId devuelve false y no hace petición`.
  - `031/RF-06: con fallo del cliente devuelve false y registra sucursal, teléfono enmascarado, tipo y código de Meta`.
  - `031/RNF-01: el log no contiene el token, el teléfono completo ni el código`.
- [ ] **Paso 2:** ejecutar → falla.
- [ ] **Paso 3:** implementar con `Utf8JsonWriter` (mismo estilo que `MensajeroWhatsAppBuzon`).
- [ ] **Paso 4:** ejecutar → verde.
- [ ] **Paso 5:** commit `feat(031): enviador de avisos por plantilla de la Cloud API`.

### T-05 [RF-08, RF-09]: Mensajero real del bot

**Archivos:**
- Crear: `apps/api/src/Restaurante.Infrastructure/WhatsApp/SerializadorMensajeWhatsApp.cs`,
  `apps/api/src/Restaurante.Infrastructure/WhatsApp/MensajeroWhatsAppCloud.cs`
- Modificar: `apps/api/src/Restaurante.Infrastructure/WhatsApp/MensajeroWhatsAppBuzon.cs` (usa el serializador)
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/MensajeroWhatsAppCloudTests.cs`;
  `MensajeroWhatsAppBuzonTests` sin cambios.

**Interfaces:**
- Consume: `ClienteCloudApiWhatsApp` (T-03), `ISucursalRepository.ObtenerPorIdAsync`.
- Produce: `static class SerializadorMensajeWhatsApp { static string Tipo(MensajeSalienteWhatsApp m); static string
  Serializar(string telefono, MensajeSalienteWhatsApp m); }`; `sealed class MensajeroWhatsAppCloud(
  ISucursalRepository sucursales, ClienteCloudApiWhatsApp cliente, ILogger<MensajeroWhatsAppCloud> logger) :
  IMensajeroWhatsApp`.

- [ ] **Paso 1: Refactor en verde:** extraer `SerializadorMensajeWhatsApp` de `MensajeroWhatsAppBuzon`; las pruebas
  del buzón pasan sin cambios.
- [ ] **Paso 2: Tests rojos** (sucursales en memoria o doble existente; `ManejadorHttpFalso`):
  - `031/RF-08: envía texto, lista y botones con el mismo JSON que el serializador, al PhoneNumberId de la sucursal`.
  - `031/RF-08: no escribe en el buzón` (sin dependencia del buzón: se comprueba que el tipo no la recibe o con un
    buzón espía no inyectado; basta afirmar que la única salida es la petición HTTP).
  - `031/RF-09: sucursal sin PhoneNumberId o inexistente registra el fallo y no lanza ni hace petición`.
  - `031/RF-09: fallo del cliente registra sucursal, teléfono enmascarado, tipo de mensaje y código de Meta, sin
    lanzar`.
  - `031/RNF-01: el log no contiene el token, el teléfono completo ni el texto`.
- [ ] **Paso 3:** ejecutar → falla.
- [ ] **Paso 4:** implementar; propaga sólo `OperationCanceledException` con `ct.IsCancellationRequested`.
- [ ] **Paso 5:** ejecutar → verde, incluidas las pruebas del buzón.
- [ ] **Paso 6:** commit `feat(031): mensajero del bot por la Cloud API`.

### T-06 [RF-10]: Encendido con WHATSAPP_ACCESS_TOKEN y guía de Meta

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs` (parámetro `string? tokenWhatsApp =
  null`), `apps/api/src/Restaurante.WebApi/Configuracion/ConfiguracionEntorno.cs`
  (`VariableTokenAccesoWhatsApp = "WHATSAPP_ACCESS_TOKEN"`), `ResultadoConfiguracion.cs` (`TokenAccesoWhatsApp`),
  `Program.cs`, `docker-compose.yml` (`WHATSAPP_ACCESS_TOKEN: ${WHATSAPP_ACCESS_TOKEN:-}` en el servicio del API),
  `.env.example` (variable comentada con explicación, sin valor)
- Crear: `docs/guias/whatsapp-meta.md`
- Modificar docs: `docs/context/architecture-map.md`, `docs/context/glossary.md`, `docs/GLOSSARY.md`
- Tests: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/SeleccionEnviadorWhatsAppTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Configuracion/ConfiguracionEntornoTests.cs`

**Interfaces:**
- Consume: `EnviadorWhatsAppCloud` (T-04), `MensajeroWhatsAppCloud` (T-05), `ClienteCloudApiWhatsApp` (T-03).

- [ ] **Paso 1: Tests rojos**
  - `031/RF-10: con token se resuelven EnviadorWhatsAppCloud y MensajeroWhatsAppCloud` (ServiceCollection con
    `AddInfrastructureServices(cadena ficticia, clave, null, "token")` + logging; resolver en un scope).
  - `031/RF-10: sin token o con token vacío se resuelven EnviadorWhatsAppRegistro y MensajeroWhatsAppBuzon`
    (`null`, `""`, `"   "`).
  - `031/RF-10: ConfiguracionEntorno lee WHATSAPP_ACCESS_TOKEN y lo deja en null si falta`.
- [ ] **Paso 2:** ejecutar → falla.
- [ ] **Paso 3:** implementar el registro condicional (`ClienteCloudApiWhatsApp` singleton creado con
  `ClienteCloudApiWhatsApp.CrearHttpClient()`), el cableado en `Program.cs` y el `docker-compose.yml`.
- [ ] **Paso 4:** escribir la guía `docs/guias/whatsapp-meta.md` en español: (1) portafolio comercial, app de Meta y
  WABA; (2) registrar el número de cada sucursal con su nombre visible y copiar su `PhoneNumberId` al editar la
  sucursal; (3) webhook `https://{dominio}/api/whatsapp/webhook` con `WHATSAPP_VERIFY_TOKEN` y `WHATSAPP_APP_SECRET`,
  suscrito a `messages`; (4) las tres plantillas con la tabla de `diseno.md` (nombre, categoría, `es_MX`, texto
  exacto; variables escritas con doble llave en Meta); (5) usuario del sistema con token permanente y permiso
  `whatsapp_business_messaging`, puesto en `WHATSAPP_ACCESS_TOKEN` del `.env` del servidor y reinicio del API;
  (6) primera prueba con el número de pruebas de Meta; (7) dónde consultar el precio por mensaje. Actualizar
  `.env.example`, el mapa de arquitectura y los glosarios.
- [ ] **Paso 5:** `dotnet test apps/api --filter "Category!=Integracion"` → todo verde.
- [ ] **Paso 6:** commit `feat(031): envío real de WhatsApp con WHATSAPP_ACCESS_TOKEN y guía de Meta`.
