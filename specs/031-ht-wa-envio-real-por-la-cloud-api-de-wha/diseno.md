---
feature: 031-ht-wa-envio-real-por-la-cloud-api-de-wha
estado: borrador
---
# Diseño: HT-WA: envío real por la Cloud API de WhatsApp

## Enfoque elegido y alternativas descartadas

**Elegido — A. Enviadores reales que se activan con el token.** Se añaden un enviador de avisos y un mensajero del bot
que llaman a la Cloud API, y se eligen al arrancar según exista `WHATSAPP_ACCESS_TOKEN`. El resultado de cada envío
sigue siendo inmediato (`true`/`false`), así que el tablero («vocear al cliente») y el reenvío del código funcionan
igual que hoy. El mensajero real reutiliza el JSON que el buzón simulado ya arma con el formato de la Cloud API.

**Descartado — B. Cola de salida con reintentos.** Más robusta ante caídas breves de Meta, pero el tablero dejaría de
saber al momento si el aviso salió y habría que rediseñar «vocear al cliente» y el reenvío del código. Mucho más
trabajo para un caso que hoy se cubre voceando. Puede agregarse después.

**Descartado — C. Mantener el texto libre y convertirlo en plantilla dentro del enviador.** El enviador tendría que
reconocer el aviso por su redacción; cualquier cambio de texto lo rompería.

## Arquitectura

Clean Architecture (Art. 6) sin cambios de capas:

- **Application**: la abstracción `IEnviadorWhatsApp` deja de recibir texto y recibe un `AvisoWhatsApp` tipado y el
  origen (`OrigenWhatsApp`). Los tres emisores de avisos (`ServicioCodigoPedido`, `MarcarListaHandler`,
  `CancelarPedidoCajaHandler`) sólo cambian lo que le pasan; su manejo de excepciones, BAJA y registro queda igual.
  `IMensajeroWhatsApp` no cambia.
- **Infrastructure**: un cliente HTTP de la Cloud API (`ClienteCloudApiWhatsApp`, excepción del Art. 8: `HttpClient`
  creado con `new`, una instancia reutilizable, sólo en Infrastructure), un enviador real y un mensajero real. El
  armado del JSON del bot sale de `MensajeroWhatsAppBuzon` a una clase compartida.
- **WebApi**: `ConfiguracionEntorno` lee `WHATSAPP_ACCESS_TOKEN` y lo pasa a `AddInfraestructura`, que registra las
  piezas reales o las simuladas.

```
ServicioCodigoPedido ─┐
MarcarListaHandler ───┼─► IEnviadorWhatsApp ─┬─ EnviadorWhatsAppRegistro (sin token: log)
CancelarPedidoCaja ───┘   (AvisoWhatsApp)     └─ EnviadorWhatsAppCloud ──┐
                                                                         ├─► ClienteCloudApiWhatsApp ─► graph.facebook.com
Bot* ─► IMensajeroWhatsApp ─┬─ MensajeroWhatsAppBuzon (sin token: buzón) │
                             └─ MensajeroWhatsAppCloud ──────────────────┘
                    (ambos usan SerializadorMensajeWhatsApp)
```

## Componentes

- **AvisoWhatsApp** (Application, `Abstracciones` o `Features/WhatsApp/Avisos`): record abstracto con tres variantes
  `CodigoPedido(string Codigo)`, `OrdenLista(string NombreCliente, int Numero)` y
  `PedidoCancelado(int Numero, string Motivo)`. Cada variante expone `TextoSimulado()` con el texto equivalente al
  que verá el cliente, para el log del enviador simulado: `MensajeLista.Texto` y `TextosMotivoCancelacion.Mensaje`
  como hoy, y para el código el formato de la plantilla de autenticación («{código} es tu código de verificación. Este
  código caduca en 10 minutos.»), que reemplaza a `MensajeCodigo`. `ServicioCodigoPedido` deja de necesitar el nombre
  del restaurante para armar el mensaje. Cubre: RF-01, RF-02, RF-03
- **OrigenWhatsApp** (Application): record `OrigenWhatsApp(Guid SucursalId, string NumeroVisible, string? PhoneNumberId)`
  construido desde la `Sucursal`. Cubre: RF-05
- **IEnviadorWhatsApp** (Application, cambia): `Task<bool> EnviarAsync(OrigenWhatsApp origen, string telefonoCliente,
  AvisoWhatsApp aviso, CancellationToken ct)`. Los tres emisores construyen el aviso y el origen; la comprobación de
  BAJA de `MarcarListaHandler` y `CancelarPedidoCajaHandler` sigue antes de llamar al enviador. Cubre: RF-01, RF-02,
  RF-03, RF-06, RF-07
- **EnviadorWhatsAppRegistro** (Infrastructure, cambia): mismo log de hoy (sucursal, teléfono enmascarado, longitud de
  `aviso.TextoSimulado()`), siempre `true`. Cubre: RF-10
- **LimpiadorParametrosPlantilla** (Infrastructure): `Limpiar(string)` reemplaza cada secuencia de `\r`, `\n`, `\t` y
  espacios por un espacio y recorta; `LimpiarMotivo(string)` además quita los puntos finales. Cubre: RF-04
- **ClienteCloudApiWhatsApp** (Infrastructure, singleton): recibe un `HttpClient` (en producción
  `new HttpClient { Timeout = 10 s }`, validación TLS por defecto), el token y un `ILogger`.
  `Task<ResultadoEnvioCloud> EnviarAsync(string phoneNumberId, JsonNode/string cuerpo, CancellationToken ct)` hace
  `POST https://graph.facebook.com/{Version}/{phoneNumberId}/messages` con `Authorization: Bearer {token}`;
  `Version` es una constante (`v23.0`). `ResultadoEnvioCloud(bool Exito, int? CodigoErrorMeta)`: éxito sólo con 2xx y
  `messages[0].id` no vacío; con otro estado lee `error.code` si existe; tiempo agotado, `HttpRequestException` o JSON
  inválido → fallo sin código. Nunca registra ni propaga el token, el cuerpo enviado ni el cuerpo recibido. Cubre:
  RF-06, RF-09, RF-11
- **EnviadorWhatsAppCloud** (Infrastructure): sin `PhoneNumberId` devuelve `false` sin llamar al cliente. Arma el
  cuerpo de plantilla (`messaging_product: whatsapp`, `to` sin `+`, `type: template`,
  `template.name`, `template.language.code = es_MX`, `components`):
  - `codigo_pedido`: `body` con un parámetro de texto (código) y `button` `sub_type: url`, `index: "0"` con el mismo
    código.
  - `orden_lista`: `body` con `[nombre, numero]`.
  - `pedido_cancelado`: `body` con `[numero, motivo]`.
  Los parámetros de texto pasan por `LimpiadorParametrosPlantilla`. Ante fallo registra sucursal, teléfono enmascarado,
  tipo de aviso y código de Meta, y devuelve `false`. Cubre: RF-01, RF-02, RF-03, RF-04, RF-05, RF-06, RF-11
- **SerializadorMensajeWhatsApp** (Infrastructure): extracción sin cambio de comportamiento del armado de JSON de
  `MensajeroWhatsAppBuzon` (`Tipo(mensaje)` y `Serializar(telefono, mensaje)`). Las pruebas del buzón existentes deben
  seguir pasando sin cambios. Cubre: RF-08
- **MensajeroWhatsAppCloud** (Infrastructure, scoped): obtiene la sucursal con `ISucursalRepository.ObtenerPorIdAsync`;
  sin sucursal o sin `PhoneNumberId` registra el fallo; si no, envía el JSON de `SerializadorMensajeWhatsApp` con
  `ClienteCloudApiWhatsApp`. Nunca escribe en el buzón ni propaga errores (salvo cancelación pedida por `ct`). Cubre:
  RF-08, RF-09
- **Selección en `AddInfraestructura`** (Infrastructure/WebApi): nuevo parámetro `string? tokenWhatsApp`; con valor no
  vacío registra `ClienteCloudApiWhatsApp` (singleton), `EnviadorWhatsAppCloud` como `IEnviadorWhatsApp` y
  `MensajeroWhatsAppCloud` como `IMensajeroWhatsApp`; si no, los registros de hoy. `ConfiguracionEntorno` añade
  `VariableTokenAccesoWhatsApp = "WHATSAPP_ACCESS_TOKEN"` y `ResultadoConfiguracion` la expone (nunca en logs).
  Cubre: RF-10
- **Documentación**: `docs/guias/whatsapp-meta.md` (guía del trámite), `.env.example` (variable comentada),
  `docs/context/architecture-map.md` y `docs/context/glossary.md` / `docs/GLOSSARY.md` (enviador real, plantillas,
  `PhoneNumberId`). Cubre: RNF-03

Texto de las plantillas que da de alta la guía (Meta exige estos formatos). `[1]` y `[2]` son las variables de la
plantilla; en el administrador de Meta se escriben con doble llave alrededor del número.

| Nombre | Categoría | Idioma | Texto |
|---|---|---|---|
| `codigo_pedido` | Autenticación | `es_MX` | Texto fijo de Meta «*[1]* es tu código de verificación.», con «Este código caduca en 10 minutos» y botón «Copiar código». |
| `orden_lista` | Utilidad | `es_MX` | «¡Hola [1]! Tu orden #[2] está lista. Ya puedes pasar a recogerla.» |
| `pedido_cancelado` | Utilidad | `es_MX` | «Tu pedido #[1] fue cancelado. Motivo: [2].» |

## Datos

Sin cambios de esquema ni migraciones. Se usan `Sucursal.PhoneNumberId` (feature 003) y el teléfono del cliente ya
normalizado como `+52XXXXXXXXXX` (P-36). La única configuración nueva es la variable de entorno
`WHATSAPP_ACCESS_TOKEN` (secreto, Art. 1.2).

## Manejo de errores

| Situación | Avisos (código, lista, cancelado) | Respuestas del bot |
|---|---|---|
| Sucursal sin `PhoneNumberId` | `false`, sin llamar a Meta (RF-05) | log, sin llamar a Meta (RF-09) |
| Meta responde no 2xx o sin `messages[0].id` | `false` + log con `error.code` (RF-06) | log con `error.code` (RF-09) |
| Tiempo agotado (10 s) o error de conexión | `false` + log sin código (RF-06) | log sin código (RF-09) |
| Cliente dado de baja | no se llama al enviador, `false` (RF-07, sin cambios) | — |

Los emisores ya tratan `false` y cualquier excepción como envío fallido (016, 018, 020); se conserva. Una
`OperationCanceledException` por cancelación pedida en `ct` se propaga; la del tiempo agotado del `HttpClient` es un
fallo. Los logs usan `EnviadorWhatsAppRegistro.EnmascararTelefono` y nunca incluyen el token, el texto, el código ni
los cuerpos HTTP (RNF-01).

## Estrategia de pruebas

TDD (Art. 2). Ninguna prueba llama a `graph.facebook.com` (RNF-04): la Cloud API se simula con un
`HttpMessageHandler` falso que guarda la petición y devuelve la respuesta configurada.

- **Infrastructure.Tests**:
  - `031/RF-01`, `RF-02`, `RF-03`: el JSON exacto de cada plantilla (nombre, `es_MX`, componentes y orden de
    parámetros) y la URL/encabezado de `RF-11`.
  - `031/RF-04`: limpieza de parámetros (saltos, tabuladores, espacios repetidos, punto final del motivo).
  - `031/RF-05`: sin `PhoneNumberId` no hay petición y devuelve `false`.
  - `031/RF-06`: 400 con `error.code`, 200 sin `messages`, tiempo agotado y `HttpRequestException` → `false`.
  - `031/RF-08`: el mensajero real envía el mismo JSON que `SerializadorMensajeWhatsApp` y no escribe en el buzón;
    las pruebas existentes del buzón siguen en verde.
  - `031/RF-09`: fallos del mensajero quedan en el log (teléfono enmascarado, código de Meta) y no lanzan.
  - `031/RNF-01`: el token, el teléfono completo y el código no aparecen en los logs capturados.
- **Application.Tests**: `031/RF-01`, `RF-02`, `RF-03`, `RF-07` — los tres emisores pasan el aviso y el origen
  correctos y conservan BAJA y el manejo de fallos; se ajustan las pruebas de 016, 018 y 020 al nuevo contrato.
- **WebApi.Tests**: `031/RF-10` — con `WHATSAPP_ACCESS_TOKEN` se resuelven `EnviadorWhatsAppCloud` y
  `MensajeroWhatsAppCloud`; sin ella o vacía, los simulados. Las pruebas existentes (sin token) siguen pasando.
- **Web (Vitest/Playwright)**: sin cambios; no hay tareas con `UI: sí`. La suite `e2e-stack` del servidor corre sin
  token, con el envío simulado.
- La prueba con un número real de Meta queda fuera (la hace el usuario siguiendo la guía).
