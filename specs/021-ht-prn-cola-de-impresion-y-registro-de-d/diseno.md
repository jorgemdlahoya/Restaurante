---
feature: 021-ht-prn-cola-de-impresion-y-registro-de-d
estado: borrador
---
# Diseño: HT-PRN: Cola de impresión y registro de dispositivos

## Enfoque elegido y alternativas descartadas

**Elegido: la tabla de trabajos es la cola y el outbox; el teléfono la consulta (pull) y un hub SignalR le da un
empujón (push) cuando hay trabajo nuevo.** Al confirmar un pedido, el mismo `SaveChanges` guarda la confirmación y
sus trabajos (RN1.2 del backlog: nada se pierde aunque el aviso falle). Después se avisa por el hub. El teléfono
siempre lee la cola por HTTP, reclama con control de concurrencia `xmin` y avisa el resultado. Al reconectarse
consulta la cola y encuentra lo pendiente (RN2.1). El teléfono se autentica con un código de vinculación propio
(opción A del usuario), validado por un esquema de autenticación aparte del JWT.

Descartadas:
- **Outbox con despachador en segundo plano** (un `BackgroundService` que lee trabajos sin publicar y los empuja por
  SignalR hasta recibir `ack`): duplica lo que la consulta del teléfono ya resuelve y añade estado ("publicado") y
  reintentos del lado servidor. La tabla de trabajos, consultada por el teléfono, cumple el mismo papel.
- **Sólo push, sin cola consultable:** un teléfono desconectado perdería los pedidos que entraron mientras tanto.
- **Teléfono con sesión de usuario (opción B):** descartada por el usuario; dejaría credenciales personales en el
  teléfono.
- **Ajuste por sucursal de "qué estaciones imprimen"** (en vez de deducirlo de las impresoras): descartado por el
  usuario; dos lugares que configurar y trabajos huérfanos para estaciones sin teléfono.

## Arquitectura

- **Domain** (`Impresion/`, nuevo):
  - `DispositivoImpresion`: impresora de una sucursal (`RestauranteId`, `SucursalId`, nombre, ancho, estaciones,
    huella del código, `DeletedAt`).
  - `TrabajoImpresion`: un ticket por imprimir (`RestauranteId`, `SucursalId`, `PedidoId`, número de orden,
    estación, estado, intentos, dispositivo y hora del reclamo).
  - Enums `EstacionImpresion` (`Mostrador`, `Cocina`; como `[Flags]` en el dispositivo), `AnchoPapel` (`Mm58`,
    `Mm80`) y `EstadoTrabajoImpresion` (`Pendiente`, `Enviado`, `Impreso`, `Fallido`).
- **Application** (`Features/Impresoras/` para el backoffice, `Features/Impresion/` para el teléfono):
  - Comandos y consultas MediatR con validadores FluentValidation (Art. 7).
  - Puertos nuevos: `IDispositivoImpresionRepository`, `ITrabajoImpresionRepository`, `IGeneradorCodigoVinculacion`
    (genera el código y su huella) y `INotificadorImpresion` (aviso en tiempo real).
  - `CreadorTrabajosImpresion`: servicio que, dado un pedido recién confirmado, agrega sus trabajos al repositorio sin
    guardar; lo usa `ConfirmarPedidoWebHandler` antes de su `GuardarCambiosAsync` (todos los repositorios comparten el
    `DbContext`, así que es una sola transacción).
- **Infrastructure:** configuraciones EF Core de las dos tablas, migración, repositorios con los filtros globales por
  restaurante y sucursal (Art. 12.3), `GeneradorCodigoVinculacion` (`RandomNumberGenerator` + `SHA256`).
- **WebApi:**
  - `ImpresorasController` (`/api/r/{slug}/s/{sucursal}/impresoras`), con `[RequiereRol]` de los dos administradores.
  - `ImpresionController` (`/api/r/{slug}/s/{sucursal}/impresion/trabajos`) e `ImpresionHub`
    (`/api/r/{slug}/s/{sucursal}/impresion/tiempo-real`), ambos con
    `[Authorize(AuthenticationSchemes = "Dispositivo")]`.
  - `AutenticacionDispositivo`: `AuthenticationHandler` del esquema `Dispositivo`. Lee `X-Codigo-Dispositivo`, calcula
    la huella y busca una impresora activa con esa huella **en la sucursal fijada por `MiddlewareContextoSucursal`**
    (lee `SucursalFijada` de `Items`). Si la encuentra, emite un principal con el id del dispositivo y sus estaciones.
    Si no, falla y el desafío responde 401 `ProblemDetails` "Dispositivo no autorizado". El esquema por defecto sigue
    siendo el JWT, así que el código no sirve en ningún otro endpoint, y un JWT no sirve en los del teléfono.
  - `NotificadorImpresionSignalR`: envía `NuevoPedidoGuardado` `{ pedidoId }` al grupo
    `"impresion:{restauranteId}:{sucursalId}"`, al que `ImpresionHub` une cada conexión al conectarse.
- **Web** (`apps/web/src/impresoras/`, nuevo): `ImpresorasPagina` en `/r/:slug/impresoras`, con su `api.ts`, el mismo
  marco y selector de sucursal que Disponibilidad, y el enlace en `InicioRestaurante`.

Secuencia al confirmar: `pedido.Confirmar()` → `CreadorTrabajosImpresion.AgregarAsync(pedido)` → `GuardarCambiosAsync`
(pedido + verificación + trabajos) → aviso a los tableros (017) → si se crearon trabajos,
`INotificadorImpresion.NuevoPedidoGuardadoAsync` con `CancellationToken.None`, protegido con `try/catch` (RF-20).

## Componentes

- **`DispositivoImpresion`** (Domain): `Crear(restauranteId, sucursalId, nombre, ancho, estaciones, huella)`,
  `Editar(nombre, ancho, estaciones)`, `CambiarCodigo(huella)`, `DarDeBaja(ahora)`. Recorta el nombre y exige al
  menos una estación (las invariantes también las valida el validador para dar 400 por campo).
  Cubre: RF-02, RF-04, RF-05, RF-06
- **`TrabajoImpresion`** (Domain): `Crear(pedido, estacion, ahora)`; `EstaDisponible(ahora)` (`Pendiente`, `Fallido`, o
  `Enviado` con reclamo anterior a `ahora − VigenciaReclamo`, constante de 2 minutos); `Reclamar(dispositivoId, ahora)`
  (si ya es suyo y `Enviado`, no cambia; si no está disponible lanza `ConflictoException` con el mensaje de RF-16; si
  lo está, pasa a `Enviado` y suma 1 a `Intentos`); `InformarResultado(dispositivoId, impreso)` (sólo si está
  `Enviado` a su nombre; repetir el mismo resultado final no cambia nada; si no, `ConflictoException` con el mensaje
  de RF-17).
  Cubre: RF-14, RF-15, RF-16, RF-17
- **Gestión de impresoras** (Application, `Features/Impresoras/`): `ListarImpresorasQuery`,
  `CrearImpresoraCommand`, `EditarImpresoraCommand`, `RegenerarCodigoImpresoraCommand` y `DarDeBajaImpresoraCommand`.
  Validador común: nombre 1–60 tras recortar, ancho `58`/`80` (por defecto `58`), lista de estaciones no vacía con
  valores `Mostrador`/`Cocina`. Nombre repetido entre impresoras activas de la sucursal → `ConflictoException`
  (409). Impresora inexistente, de otra sucursal o dada de baja → `NoEncontradoException` (404). El código en claro
  sólo viaja en el DTO de alta y de regeneración (`ImpresoraConCodigoDto`).
  Cubre: RF-01, RF-02, RF-03, RF-04, RF-05, RF-06, RF-08
- **`GeneradorCodigoVinculacion`** (Infrastructure, puerto `IGeneradorCodigoVinculacion`): `Generar()` devuelve
  `(codigo, huella)`: 32 bytes de `RandomNumberGenerator`, codificados en base64url sin relleno, y la huella SHA-256
  en hexadecimal; `Huella(codigo)` calcula la huella para autenticar. Se usa SHA-256 y no el hasher de contraseñas
  porque el código tiene 256 bits de entropía y debe buscarse por igualdad.
  Cubre: RF-05, RF-07
- **`CreadorTrabajosImpresion`** (Application): obtiene las estaciones que atiende alguna impresora activa de la
  sucursal del pedido y agrega un `TrabajoImpresion` por cada una. Si `Confirmar()` no cambió el pedido, el handler no
  lo llama. Un índice único `(pedido_id, estacion)` en la tabla es la red de seguridad.
  Cubre: RF-10, RF-11, RF-12
- **`ConfirmarPedidoWebHandler`** (modificado): llama al creador tras `pedido.Confirmar()` y, tras guardar y avisar a
  los tableros, avisa por `INotificadorImpresion` sólo si hubo trabajos; si el aviso lanza, registra la advertencia
  con el id del pedido.
  Cubre: RF-10, RF-12, RF-19, RF-20
- **Cola del teléfono** (Application, `Features/Impresion/`): `ListarTrabajosDisponiblesQuery` (estaciones del
  dispositivo, disponibles, orden por creación y desempate por id), `ReclamarTrabajoCommand` e
  `InformarResultadoTrabajoCommand`. Un trabajo de otra sucursal, o de una estación que el dispositivo no atiende,
  responde `NoEncontradoException`. Un `DbUpdateConcurrencyException` al guardar el reclamo se traduce en el 409 de
  RF-16 (el otro ganó). El dispositivo actual llega por un puerto `IDispositivoActual` (id y estaciones) que
  implementa WebApi a partir del principal.
  Cubre: RF-14, RF-15, RF-16, RF-17, RF-18, RNF-01
- **`AutenticacionDispositivo`** (WebApi): esquema `Dispositivo` descrito en Arquitectura; respuesta del desafío 401
  "Dispositivo no autorizado". Nunca registra el código.
  Cubre: RF-13, RNF-02
- **`ImpresorasController` e `ImpresionController`** (WebApi): controladores delgados (Art. 7). El primero con
  `[RequiereRol(AdministradorGeneral, AdministradorSucursal)]`; el segundo con el esquema `Dispositivo`. Ambos con su
  documentación OpenAPI, y `docs/context/http/impresion.http` como ejemplo.
  Cubre: RF-01–RF-06, RF-08, RF-13–RF-18, RNF-04
- **`ImpresionHub` y `NotificadorImpresionSignalR`** (WebApi): el hub no expone métodos; al conectarse une la conexión
  al grupo de su sucursal (lee `SucursalFijada` de los `Items`, como `TableroHub`) y aborta si no hay dispositivo
  autenticado. El notificador envía `NuevoPedidoGuardado` `{ pedidoId }` y no lanza: registra y sigue.
  Cubre: RF-19, RF-20
- **`ImpresorasPagina`** (Web): lista; formulario de alta y edición (nombre; ancho con radios "58 mm"/"80 mm";
  estaciones con casillas "Mostrador"/"Cocina", ambas marcadas por defecto); diálogo del código con botón "Copiar" y
  el aviso exacto de RF-09; confirmaciones "¿Regenerar el código de {nombre}? El teléfono dejará de imprimir hasta que
  captures el nuevo." y "¿Dar de baja {nombre}? El teléfono dejará de imprimir."; errores 400/409 junto al campo o en
  un aviso. Enlace "Impresoras" en `InicioRestaurante` sólo para `administrador_general` y `administrador_sucursal`.
  Cubre: RF-09

## Datos

Migración `AgregarColaImpresion` (Art. 10.1):

- **`dispositivos_impresion`**: `id` uuid PK, `restaurante_id`, `sucursal_id` (FK a sucursal), `nombre` varchar(60),
  `ancho` (`58`/`80`, smallint), `estaciones` (flags, smallint: 1 Mostrador, 2 Cocina), `huella_codigo` char(64)
  con índice único, `creado_en`, `deleted_at` nullable, `xmin`. Filtros globales por restaurante, sucursal y
  `deleted_at IS NULL`. La unicidad del nombre entre activas se valida en la aplicación (sin distinguir mayúsculas).
- **`trabajos_impresion`**: `id` uuid PK, `restaurante_id`, `sucursal_id`, `pedido_id` (FK a pedido), `numero_orden`
  (copia del número del pedido), `estacion` smallint, `estado` varchar, `intentos` int, `dispositivo_id` nullable,
  `reclamado_en` nullable, `creado_en`, `actualizado_en`, `xmin`. Índice único `(pedido_id, estacion)` e índice
  `(sucursal_id, estado, creado_en)` para la consulta del teléfono. Filtros globales por restaurante y sucursal.
  No hay borrado: es un registro operativo.

DTOs:
- `ImpresoraDto { id, nombre, ancho: 58|80, estaciones: ["Mostrador","Cocina"] }`.
- `ImpresoraConCodigoDto` = `ImpresoraDto` + `codigoVinculacion`.
- `TrabajoImpresionDto { id, pedidoId, numeroOrden, estacion, estado, intentos }`.

## Manejo de errores

- 400 "Datos inválidos" con errores por campo (validadores; filtro global, Art. 11).
- 401 sin sesión en `/impresoras`; 401 "Dispositivo no autorizado" en `/impresion/…` y en el hub, sin decir si el
  código falta, no existe, está dado de baja o es de otra sucursal.
- 403 para `cajero` y `cocinero` en `/impresoras`.
- 404 para impresoras y trabajos de otra sucursal o restaurante, impresoras dadas de baja y trabajos de estaciones
  que el dispositivo no atiende (Art. 12.5).
- 409 con los mensajes exactos de RF-03, RF-16 y RF-17. El conflicto de concurrencia del reclamo no se reintenta: el
  otro reclamo ganó y la respuesta es 409.
- El aviso en tiempo real nunca cambia la respuesta de la confirmación (RF-20).
- Un fallo al guardar la confirmación revierte también los trabajos (misma transacción); la respuesta es la de 016.

## Estrategia de pruebas

Todas las pruebas se nombran `021/RF-NN: …`.

- **Domain.Tests:** `DispositivoImpresion` (alta, edición, cambio de código, baja) y `TrabajoImpresion`
  (disponibilidad con un reloj fijo justo antes y justo después de los 2 minutos, reclamo propio idempotente, reclamo
  ajeno vigente → conflicto, reclamo de uno vencido, resultado impreso o fallido, resultado repetido, resultado de
  otro dispositivo → conflicto, `Fallido` disponible de nuevo e intentos acumulados).
- **Application.Tests:** handlers de impresoras con dobles en memoria (validaciones, nombre repetido sin distinguir
  mayúsculas, regenerar cambia la huella, baja); `CreadorTrabajosImpresion` (ambas estaciones, sólo Cocina, dos
  impresoras con la misma estación → un trabajo, sin impresoras → ninguno, impresoras dadas de baja no cuentan);
  `ConfirmarPedidoWebHandler` (crea trabajos, confirmación repetida no crea más, el aviso que lanza no cambia la
  respuesta y registra sólo el id).
- **Infrastructure.Tests (Testcontainers, PostgreSQL):** migración y mapeo; índice único `(pedido_id, estacion)`;
  dos reclamos concurrentes del mismo trabajo → sólo uno se guarda (RNF-01); filtros de restaurante y sucursal.
- **WebApi.Tests:** cada endpoint de `/impresoras` (200/201/204, 400, 401, 403, 404, 409); el código sólo aparece en
  alta y regeneración; el código antiguo y el de una impresora dada de baja dan 401; `/impresion/…` con código
  válido, sin código, con JWT de usuario y con código de otra sucursal (401); el código no abre `/impresoras` ni
  `/tablero` (401); reclamo, conflicto y resultado; aislamiento A/B por restaurante y sucursal (RNF-03); el hub
  recibe `NuevoPedidoGuardado` al confirmar y rechaza conexiones sin código; los logs de la prueba no contienen el
  código (RNF-02).
- **Vitest:** `ImpresorasPagina` (lista, alta con el diálogo del código, edición, regenerar y baja con confirmación,
  errores 400/409, enlace sólo para administradores).
- **Playwright simulado (`apps/web/e2e/impresoras.spec.ts`, `UI: sí`):** alta → diálogo con el código → aparece en la
  lista; editar; regenerar; dar de baja; cajero sin enlace.
- **Playwright completo (`apps/web/e2e-stack/impresion.spec.ts`):** el administrador registra una impresora en la UI
  y copia el código; un pedido web se confirma; el "teléfono" (peticiones HTTP con el código) ve 2 trabajos, reclama
  uno, un segundo reclamo con otro código responde 409, informa "impreso" y el trabajo ya no aparece en la cola.
