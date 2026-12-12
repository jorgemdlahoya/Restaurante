---
feature: 023-us-01-consultar-el-menu-por-whatsapp
estado: borrador
---
# Diseño: US-01: Consultar el menú por WhatsApp

## Enfoque elegido y alternativas descartadas

**Elegido (A): bandeja de entrada en la base de datos y un proceso en segundo plano.** El webhook sólo valida la firma,
guarda cada mensaje en la tabla `mensajes_entrantes_whatsapp` (índice único por el id de WhatsApp, que descarta los
reenvíos de Meta) y responde 200. Un `BackgroundService` atiende los pendientes cada 2 s, en orden por conversación,
con hasta 3 intentos. Es la única opción que cumple lo que exige Meta (responder rápido y tolerar reenvíos) sin perder
mensajes si el servidor se reinicia.

Descartadas:
- **B. Atender el mensaje dentro de la petición del webhook**: más simple, pero si algo tarda Meta reintenta y el
  cliente recibe la respuesta dos veces; contradice «200 inmediata y procesamiento asíncrono» del backlog.
- **C. Cola en memoria (`Channel`) y proceso en segundo plano**: rápida, pero un reinicio pierde los mensajes en cola
  sin rastro.

Otras decisiones tomadas en el análisis:
- Sin credenciales de Meta: las respuestas del bot van a un **buzón simulado** en la base de datos, con el formato de
  la Cloud API; las pruebas lo leen por un endpoint que sólo existe con `WHATSAPP_MODO_PRUEBAS=true` (opción A de
  pruebas, sin pantalla de simulador).
- Una sola feature (base de recepción + menú), no dos: sin credenciales, la base sola no tendría nada que aceptar.
- «BAJA»: el código de confirmación se envía siempre; «orden lista» y «cancelación» no se envían con la baja activa,
  aunque el pedido ya estuviera en curso.

## Arquitectura

Sigue la Clean Architecture del proyecto (Domain → Application → Infrastructure → WebApi), MediatR y EF Core.

```
Meta ──POST /api/whatsapp/webhook──▶ WebhookWhatsAppController
                                        │ valida X-Hub-Signature-256 (HMAC-SHA256, secreto de la app)
                                        │ LectorNotificacionWhatsApp → mensajes
                                        ▼
                         RecibirMensajesWhatsAppCommand ──▶ mensajes_entrantes_whatsapp (Pendiente)
                                                                 │
ServicioBandejaWhatsApp (cada 2 s) ──ProcesarBandejaWhatsAppCommand──┘
   por mensaje: ámbito DI con ContextoRestauranteFijo / ContextoSucursalFijo de la sucursal destino
        ▼
   ConversacionWhatsApp (sesión)  +  InterpreteMensajeCliente  →  intención
        ▼
   BotMenuWhatsApp  ──lee──▶ menú a la venta (IDisponibilidadRepository, sin caché)
        │          ──usa──▶ CalculadoraEstadoAtencion (horario), BajaAvisos
        ▼
   IMensajeroWhatsApp.EnviarAsync(MensajeSalienteWhatsApp)
        ▼
   MensajeroWhatsAppBuzon ──▶ mensajes_salientes_whatsapp (buzón simulado)
                                   ▲
GET /api/pruebas/whatsapp/mensajes?telefono=… (sólo WHATSAPP_MODO_PRUEBAS=true)
```

- **Webhook** (WebApi, anónimo): `GET` y `POST /api/whatsapp/webhook`. El `POST` lee el cuerpo crudo (se necesita
  byte a byte para la firma) con un límite de 1 MB; la comparación de la firma es de tiempo constante
  (`CryptographicOperations.FixedTimeEquals`).
- **Ruteo por sucursal**: `metadata.phone_number_id` → `Sucursal.PhoneNumberId` (ya existe, con índice único
  filtrado). La búsqueda ignora los filtros por restaurante (es la única forma de saber de quién es el número) y
  devuelve `RestauranteId` y `SucursalId`.
- **Proceso en segundo plano**: `ServicioBandejaWhatsApp`, mismo patrón que `ServicioExpiracionPedidos` (periodo 2 s,
  ámbito por vuelta, una vuelta fallida se registra y no detiene el servicio; `FabricaApi` lo quita en las pruebas de
  la API y el comando se envía a mano). Cada mensaje se procesa en su propio ámbito con el contexto fijo de su
  restaurante y sucursal, para que los filtros globales del `DbContext` apliquen como en una petición normal.
- **Envío**: nueva abstracción `IMensajeroWhatsApp` (texto, lista, botones). La única implementación por ahora es
  `MensajeroWhatsAppBuzon`. La futura implementación de la Cloud API recibe el mismo `MensajeSalienteWhatsApp`.
  `IEnviadorWhatsApp` (código, orden lista, cancelación) no cambia.

## Componentes

- **WebhookWhatsAppController** (WebApi): `GET` responde el `hub.challenge` (texto plano) si `hub.mode=subscribe` y el
  token coincide; si no, 403. `POST` valida la firma (401 si falta o no coincide) y envía
  `RecibirMensajesWhatsAppCommand`; responde 200 con cuerpo vacío. Si `WHATSAPP_VERIFY_TOKEN` o
  `WHATSAPP_APP_SECRET` no están configurados, las dos operaciones responden 404. Cubre: RF-01, RF-02, RF-03, RF-08
- **VerificadorFirmaWhatsApp** (Infrastructure, detrás de `IVerificadorFirmaWhatsApp`): HMAC-SHA256 del cuerpo con el
  secreto; formato `sha256=<hex minúsculas>`. Cubre: RF-02
- **LectorNotificacionWhatsApp** (Application): convierte el JSON de Meta (`entry[].changes[].value`) en una lista de
  `MensajeRecibidoWhatsApp(IdWhatsApp, PhoneNumberId, WaId, FechaEnvio, Tipo, Texto?, IdRespuesta?)`. `Tipo`: `Texto`
  (`text.body`), `RespuestaLista` (`interactive.list_reply.id`), `RespuestaBoton` (`interactive.button_reply.id`) u
  `Otro` (cualquier otro tipo). Ignora `statuses`. Un JSON mal formado produce lista vacía (200, nada guardado).
  Cubre: RF-03
- **RecibirMensajesWhatsAppHandler** (Application): por cada mensaje resuelve la sucursal por `PhoneNumberId` (RF-05),
  normaliza el `wa_id` con `TelefonoWhatsApp.Normalizar` (RF-06) y lo guarda como `Pendiente`; un id repetido se
  descarta (consulta previa + índice único como red; la violación del índice se trata como repetido). La petición del
  webhook es anónima y no tiene contexto de restaurante: la entidad recibe `RestauranteId` y `SucursalId` en su
  fábrica (como `Consentimiento.Crear`) y el repositorio de la bandeja inserta y consulta pendientes con
  `IgnoreQueryFilters`; el aislamiento se recupera al procesar, en el ámbito fijo de cada mensaje. Cubre: RF-03,
  RF-04, RF-05, RF-06
- **TelefonoWhatsApp** (Domain): `Normalizar(string waId) → string?`: `521` + 10 dígitos o `52` + 10 dígitos →
  `+52` + 10 dígitos; cualquier otra cosa → `null`. Cubre: RF-06
- **ServicioBandejaWhatsApp** (WebApi) y **ProcesarBandejaWhatsAppHandler** (Application): toma hasta 50 pendientes
  ordenados por (`SucursalId`, `Telefono`, `FechaEnvio`, `RecibidoEn`); procesa en orden los de cada conversación;
  ante una excepción incrementa `Intentos` y, al llegar a 3, marca `Fallido` y registra sólo el id del mensaje.
  Dentro de una vuelta, si un mensaje de una conversación falla, los posteriores de esa conversación esperan a la
  siguiente vuelta (así nunca se adelantan al anterior); una vez `Fallido` el anterior, se continúa con ellos.
  Cubre: RF-07
- **ConversacionWhatsApp** (Domain): sesión por (sucursal, teléfono). Guarda `UltimaActividad` y el último contexto de
  navegación (`CategoriaId?`) para el botón «Ver platillos». `EstaVigente(ahora)` = menos de 30 min desde la última
  actividad; `Terminar()` la deja no vigente. Cubre: RF-14, RF-20
- **InterpreteMensajeCliente** (Application): normaliza el texto (minúsculas, sin acentos, sin signos, espacios
  colapsados) y decide la intención: `Baja` («baja»), `Menu` («menu», «inicio»), `Saludo` («hola», «buenas»,
  «buenos dias», «buenas tardes», «buenas noches», «hey», «que tal»), `Seleccion(id)` (respuesta de lista o botón) o
  `NoReconocido`. Cubre: RF-09, RF-13, RF-20
- **BotMenuWhatsApp** (Application): decide la respuesta según intención, vigencia de la conversación y estado de la
  sucursal, en este orden: `Baja` → RF-20; sucursal inactiva → RF-12; conversación no vigente, `Saludo` o `Menu` →
  fuera de horario (RF-11) o bienvenida + categorías (RF-09); `Seleccion` → categoría, página, platillo o volver
  (RF-15 a RF-18), también si la conversación no estaba vigente (RF-14); `NoReconocido` u `Otro` → ayuda (RF-13).
  Toda selección también comprueba el horario: fuera de horario responde RF-11. El horario se evalúa con
  `CalculadoraEstadoAtencion.Calcular` (horario estricto, sin el margen de cierre de los pedidos web) y el texto de
  RF-11 es su mensaje más un punto final. Al terminar actualiza `UltimaActividad`. Cubre: RF-09, RF-11, RF-12, RF-13, RF-15, RF-17,
  RF-18
- **MenuWhatsApp** (Application): arma la vista del menú de la sucursal con las mismas reglas que la web
  (`IDisponibilidadRepository.CargarMenuALaVentaAsync`, agotados por sucursal, `VariantesOfrecidas`), sin caché:
  categorías con al menos un platillo a la venta, en orden (`Orden`, nombre normalizado, id); platillos con sus
  variantes ofrecidas, precio único o «Desde», descripción e ingredientes. Cubre: RF-09, RF-15, RF-17, RF-18
- **PaginadorListasWhatsApp** (Application): reparte categorías y platillos en páginas según RF-10 y RF-16 y genera las
  filas de navegación. Ids de fila (máx. 200 caracteres, sin estado en la sesión): `cat:{id}`, `cats:{pagina}`,
  `pla:{id}`, `plas:{categoriaId}:{pagina}`, `volver:cats`; botones del detalle: `plas:{categoriaId}:1` y `volver:cats`.
  Un id desconocido o mal formado se trata como `NoReconocido`. Cubre: RF-10, RF-16
- **TextoWhatsApp** (Application): recorta títulos (24, reutilizando la regla de `TituloWhatsApp` con nombre corto),
  descripciones (72), texto del botón de lista (20) y títulos de botón (20) con «…», sin partir pares sustitutos ni
  grafemas (`StringInfo`). Formatea precios con `FormatoMonto.Formatear` (feature 022). Cubre: RF-15, RF-19
- **TextosBotWhatsApp** (Application): textos fijos. Bienvenida: «¡Hola! Bienvenido a {restaurante} · {sucursal}.»
  + «Consulta nuestro Aviso de Privacidad: {url}» + cuerpo de la lista «Elige una categoría para ver sus platillos.»,
  botón «Ver categorías». Lista de platillos: cuerpo «{categoría}: elige un platillo.», botón «Ver platillos».
  Ayuda: «No entendí tu mensaje. Escribe MENÚ para ver el menú o BAJA para dejar de recibir avisos.» Más los de RF-11,
  RF-12, RF-18 y RF-20 tal como están en el requerimiento. La URL del aviso es
  `{WEB_PUBLIC_URL}/r/{slugRestaurante}/aviso-de-privacidad`. Cubre: RF-09, RF-11, RF-12, RF-13, RF-18, RF-20
- **DetallePlatilloWhatsApp** (Application): texto del detalle: `*{nombre}*`, descripción completa, «Incluye: a, b, c»
  (si tiene ingredientes) y precio («$85.00» o una línea por variante «Chico: $95.00»); después un mensaje de botones
  «Ver platillos» / «Ver categorías» con cuerpo «¿Qué quieres hacer?». Cubre: RF-17
- **BajaAvisosWhatsApp** (Domain) e **IBajaAvisosRepository**: una fila por (sucursal, teléfono) con `DadaDeBajaEn`;
  `EstaDadoDeBajaAsync(sucursalId, telefono)`, `DarDeBajaAsync` (idempotente) y `QuitarAsync`. Cubre: RF-20, RF-21,
  RF-22, RF-23
- **MarcarListaHandler** (modificado): dentro del `try` de `AvisarClienteAsync`, si la baja está activa no llama a
  `IEnviadorWhatsApp` y devuelve `false`, con lo que se marca `AvisoListaFallido` (Caja ya muestra «vocea al
  cliente»). Un error al consultar la baja también cuenta como no enviado (se prefiere no avisar a avisar a quien se
  dio de baja). `Pedido.TelefonoCliente` ya está en E.164 mexicano (`+52` + 10 dígitos), el mismo formato que la baja.
  Cubre: RF-21
- **CancelarPedidoCajaHandler** (modificado): igual, dentro de su `try` de envío: con la baja activa (o error al
  consultarla) no envía y responde `AvisoEnviado = false` (Caja ya muestra «No se pudo avisar al cliente:
  llámale…»). Cubre: RF-22
- **RegistrarPedidoWebHandler** (modificado): tras registrar el pedido con el consentimiento, quita la baja de ese
  teléfono en esa sucursal. El envío del código no cambia. Cubre: RF-23
- **IMensajeroWhatsApp** / **MensajeroWhatsAppBuzon** (Application / Infrastructure): `EnviarAsync(Guid sucursalId,
  string telefono, MensajeSalienteWhatsApp mensaje)`. `MensajeSalienteWhatsApp` es `Texto(cuerpo)`,
  `Lista(cuerpo, textoBoton, filas[(id, titulo, descripcion?)])` o `Botones(cuerpo, botones[(id, titulo)])`; el buzón
  guarda el JSON como lo enviaría la Cloud API (`messaging_product`, `to`, `type`, `text` / `interactive`). Cubre:
  RF-24
- **PruebasWhatsAppController** (WebApi): `GET /api/pruebas/whatsapp/mensajes?telefono=+52…` → lista de
  `{ fecha, tipo, contenido }` del más antiguo al más reciente, de todas las sucursales; 404 si
  `WHATSAPP_MODO_PRUEBAS` no es `true`; 400 si el teléfono no es E.164 mexicano. Anónimo, igual que el resto del modo
  de pruebas (016). Cubre: RF-25
- **Purga del buzón**: la vuelta de `ServicioBandejaWhatsApp` borra, como máximo una vez por minuto, los mensajes del
  buzón con más de 24 h. Cubre: RF-26
- **Configuración** (`ConfiguracionEntorno`): variables opcionales `WHATSAPP_VERIFY_TOKEN`, `WHATSAPP_APP_SECRET` y
  `WEB_PUBLIC_URL` (si falta, se usa el primer origen de `CORS_ALLOWED_ORIGINS`, que ya es obligatoria, así que
  siempre hay una URL). Se añaden a `.env.example` con
  valores de ejemplo y a `docker-compose.yml`. Cubre: RF-08, RNF-04

## Datos

Migración `WhatsAppEntrante` con tres tablas nuevas (todas con `restaurante_id` y `sucursal_id`, filtradas por
restaurante como el resto, e `IEntidadDeSucursal`):

- `mensajes_entrantes_whatsapp`: `id` (uuid), `restaurante_id`, `sucursal_id`, `id_whatsapp` (varchar 128, **único**),
  `telefono` (varchar 13, E.164), `fecha_envio` (timestamptz, del `timestamp` de Meta), `recibido_en`, `tipo`
  (`Texto` | `RespuestaLista` | `RespuestaBoton` | `Otro`), `texto` (varchar 4096, nulo), `id_respuesta`
  (varchar 200, nulo), `estado` (`Pendiente` | `Procesado` | `Fallido`), `intentos` (int), `procesado_en` (nulo),
  `xmin` como concurrencia. Índice por (`estado`, `sucursal_id`, `telefono`, `fecha_envio`).
- `conversaciones_whatsapp`: `id`, `restaurante_id`, `sucursal_id`, `telefono`, `categoria_id` (nulo),
  `ultima_actividad`, `terminada` (bool), `xmin`. Único (`sucursal_id`, `telefono`).
- `bajas_avisos_whatsapp`: `id`, `restaurante_id`, `sucursal_id`, `telefono`, `dada_de_baja_en`. Único
  (`sucursal_id`, `telefono`).
- `mensajes_salientes_whatsapp` (buzón): `id`, `restaurante_id`, `sucursal_id`, `telefono`, `creado_en`, `tipo`
  (`text` | `list` | `button`), `contenido` (jsonb). Índice por (`telefono`, `creado_en`) y por `creado_en` (purga).

La conversación y los mensajes guardan el teléfono completo en la base de datos (necesario para responder); nunca en el
log. El texto del cliente queda en la bandeja; en un trabajo futuro se puede purgar la bandeja procesada.

## Manejo de errores

- Firma ausente o inválida → 401 sin cuerpo; token de verificación incorrecto → 403; webhook sin configurar → 404.
- Cuerpo mayor a 1 MB → 413. JSON mal formado con firma válida → 200 y nada guardado (Meta no debe reintentar algo que
  nunca será válido); se registra un aviso sin el cuerpo.
- `phone_number_id` desconocido o remitente no mexicano → mensaje ignorado, 200, log con `phone_number_id` e id del
  mensaje (sin teléfono).
- Error al guardar un lote (p. ej. base caída) → 500, para que Meta reintente; los ya guardados se descartan como
  repetidos en el reintento (RF-04).
- Excepción al procesar un mensaje → `Intentos + 1`; con 3, `Fallido`. Log con el id del mensaje y el tipo de excepción,
  nunca su mensaje (puede llevar texto o teléfono, Art. 1.5).
- Fallo del mensajero al guardar en el buzón → cuenta como fallo del procesamiento (se reintenta). Un reintento puede
  duplicar una respuesta ya guardada; se acepta (es preferible a perderla).
- Conflicto de concurrencia (`xmin`) en la conversación → se reintenta el mensaje en la siguiente vuelta.

## Estrategia de pruebas

Los tests se nombran `"023/RF-NN: ..."`.

- **Domain (xUnit)**: `TelefonoWhatsApp.Normalizar` (521…, 52…, otros países, basura); `ConversacionWhatsApp`
  (vigencia a 29:59 y 30:00, `Terminar`).
- **Application (xUnit, con dobles)**: `LectorNotificacionWhatsApp` con cargas reales de Meta (texto, list_reply,
  button_reply, imagen, statuses, varios mensajes, JSON roto); `InterpreteMensajeCliente` (variantes de saludo, «Menú»,
  «MENU!», «Bája», texto libre); `PaginadorListasWhatsApp` (5, 10, 11, 18, 19 y 25 categorías; 9, 10, 17 y 18 platillos; filas de
  navegación y ids); `TextoWhatsApp` (24/72/20, emoji en el corte); `BotMenuWhatsApp` para cada rama (bienvenida,
  fuera de horario con y sin próxima apertura, sucursal inactiva, categoría, platillo con y sin variantes, detalle con y
  sin ingredientes, agotado entre listas, ayuda, expiración, baja); `MarcarListaHandler`, `CancelarPedidoCajaHandler`
  y `RegistrarPedidoWebHandler` con y sin baja.
- **Infrastructure (Testcontainers + PostgreSQL)**: índice único de `id_whatsapp`; búsqueda de sucursal por
  `PhoneNumberId` sin contexto de restaurante; bajas, conversaciones y buzón con aislamiento por restaurante; purga.
- **WebApi (WebApplicationFactory)**: verificación (token correcto, incorrecto, sin configurar); firma válida, inválida,
  ausente; mensaje repetido; número desconocido; procesamiento enviando el comando a mano y leyendo el buzón por el
  endpoint de pruebas; endpoint de pruebas con el modo apagado (404); cambio de precio y agotado reflejados en la
  siguiente respuesta (RNF-03); log sin teléfono ni texto (RNF-01).
- **Playwright e2e-stack** (`apps/web/e2e-stack/whatsappMenu.spec.ts`, contra el sistema real con
  `WHATSAPP_MODO_PRUEBAS=true` y un secreto de prueba): arma un menú por la interfaz como las pruebas existentes, asigna
  un `phone_number_id` a la sucursal, envía mensajes firmados al webhook con `request` de Playwright y espera (reintentos
  cortos) las respuestas en el buzón: saludo → bienvenida con enlace y categorías; categoría → platillos con precio;
  platillo → detalle; «BAJA» → confirmación y, al marcar un pedido como listo, Caja ve «vocea al cliente».
- **Ejemplos manuales**: `docs/context/http/whatsapp.http` con la verificación, un mensaje firmado de ejemplo (con la
  instrucción para calcular la firma con `openssl`) y la consulta del buzón. Se actualizan `docs/ONBOARDING.md`
  (variables nuevas), `docs/GLOSSARY.md` y `docs/context/architecture-map.md`.

Sin tareas de interfaz (`UI: sí`): la web no cambia; los avisos no enviados por baja reutilizan los textos que Caja ya
muestra.
