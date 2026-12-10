---
feature: 017-web-05-tablero-de-caja-y-cocina-en-tiemp
estado: borrador
---
# Diseño: WEB-05: Tablero de Caja y Cocina en tiempo real

## Enfoque elegido y alternativas descartadas

**Alcance (decisión del usuario, A):** el tablero lleva el ciclo completo salvo cancelar. Descartadas: B (sólo
"Iniciar preparación", "Pagado" y "Entregada", que deja los pedidos atascados en `EnPreparacion` hasta WEB-04) y C
(incluir la cancelación sin aviso, que vacía WEB-06).

**Pago antes de entregar (decisión del usuario):** `Entregar()` exige `Pagado`. Descartado: pago y entrega
independientes, que permite entregar sin cobrar por descuido.

**Tiempo real (decisión del usuario): SignalR** con avisos "sin datos": el servidor manda `{ pedidoId, tipo }` al
grupo de la sucursal y el cliente vuelve a pedir la lista por HTTP (TanStack Query invalida la consulta). Así la
lista siempre sale de la misma consulta autorizada, los avisos no llevan datos personales (RNF-03) y una
reconexión se resuelve recargando. Descartados: consultar cada 5 s (latencia de hasta 5 s y tráfico constante; se
aparta del backlog) y Server-Sent Events (reconexión y autenticación a mano, sin ventaja frente a SignalR).

**Conexión por sucursal en la ruta (decisión mía):** el hub se publica en
`/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`, dentro del patrón que ya atienden `MiddlewareContextoRestaurante`
y `MiddlewareContextoSucursal`. Esos middlewares validan restaurante, sucursal y acceso del usuario en la
negociación y en la conexión, igual que en cualquier endpoint de sucursal, y el hub sólo añade la conexión al grupo
de la sucursal ya fijada. Descartado: un hub único con un método `Unirse(sucursal)`, que duplicaría la regla de
acceso de 004/RF-15 dentro del hub.

**Dos consultas en lugar de una (decisión mía):** Cocina no necesita nombre, teléfono, total ni pago, y Caja no
necesita las líneas. Dos queries con su DTO mantienen cada respuesta mínima y la autorización por rol simple.

**Contexto de sucursal en el hub (decisión mía):** `ContextoRestaurante` y `ContextoSucursal` son servicios
*scoped* que los middlewares rellenan en el *scope* de la petición HTTP; SignalR crea otro *scope* por invocación.
Por eso `TableroHub.OnConnectedAsync` los lee de `Context.GetHttpContext()!.RequestServices` (el *scope* de la
petición de conexión, donde ya corrieron los middlewares), no por inyección en el constructor. Como defensa, si no
hay restaurante o sucursal fijados, o el rol del claim no es de los tableros, aborta la conexión
(`Context.Abort()`). El rol se valida con el mismo claim `role` que usa `[RequiereRol]`, para que HTTP y hub
coincidan.

**Reconexión de un tablero abierto todo el día (decisión mía):** política de reintento propia que no se rinde:
0 s, 2 s, 5 s, 10 s y luego cada 30 s indefinidamente; si la conexión termina cerrada (p. ej. reinicio del
servidor), el hook vuelve a llamar a `start()` con la misma pauta. Si la negociación responde 401 (token vencido o
sesión revocada), se trata como sesión terminada con el mecanismo existente (`sesionTerminada`) y se lleva al
login. Una conexión ya abierta no se corta al vencer el token: los avisos no llevan datos (RNF-03) y la siguiente
carga HTTP de la lista ya responde 401.

**Hora de la sucursal (decisión mía):** las respuestas de las dos consultas son
`{ zonaHoraria, pedidos: [...] }`, con la `ZonaHoraria` IANA de la sucursal; la pantalla formatea `CreadoEn` con
`Intl.DateTimeFormat` en esa zona.

**Pruebas del tiempo real en el navegador (decisión mía):** sin costuras de prueba en el código de producción. Vitest
sustituye el módulo `@microsoft/signalr` con `vi.mock`; la suite Playwright simulada responde la negociación con
`page.route` y simula el servidor con `page.routeWebSocket` hablando el protocolo JSON de SignalR (handshake `{}`
y mensajes de invocación separados por `\x1e`), mediante un ayudante `apps/web/e2e/hubSimulado.ts` que permite
emitir `PedidoCambio` y cortar/restaurar la conexión.

**Tiempo de espera desde la creación (decisión mía):** "hace {n} min" se calcula desde `CreadoEn`; no se añade una
fecha de confirmación (el pedido web se confirma en menos de 15 minutos y el de WhatsApp nace confirmado).

## Arquitectura

Clean Architecture (Art. 6) y CQRS (Art. 7), sobre lo existente:

- **Domain**: `Pedido` gana `Pagado`, `PagadoEn` y las transiciones `IniciarPreparacion()`, `MarcarLista()`,
  `MarcarPagado(DateTimeOffset)` y `Entregar()`; nuevas `PedidoSinPagarException` y `PedidoNoCobrableException`. Las transiciones siguen el patrón
  de `Confirmar()`: idempotentes hacia el mismo estado y `TransicionInvalidaException` en otro caso.
- **Application** (`Features/Tablero/`): queries `ObtenerTableroCocinaQuery` y `ObtenerTableroCajaQuery`; commands
  `IniciarPreparacionCommand`, `MarcarListaCommand`, `MarcarPagadoCommand` y `EntregarPedidoCommand`, con un
  ejecutor común `AccionTablero` (cargar, aplicar, guardar con reintento ante conflicto, notificar). Nueva interfaz
  `INotificadorTablero`. `ConfirmarPedidoWebHandler` (016) también notifica `nuevo` al confirmar.
- **Infrastructure**: `IPedidoRepository` gana `ListarActivosAsync(estados, ct)`; `GuardarCambiosAsync` traduce
  `DbUpdateConcurrencyException` a `ConflictoConcurrenciaException`. Migración `PagoPedido` con las dos columnas.
- **Web API**: `TableroController` (rutas de sucursal, `[RequiereRol]`), `TableroHub` (SignalR) y
  `NotificadorTableroSignalR : INotificadorTablero`. `FiltroExcepciones` traduce `TransicionInvalidaException`,
  `PedidoSinPagarException` y `PedidoNoCobrableException` a 400. El JWT se acepta también en `access_token` sólo para la ruta del hub.
- **nginx / Vite**: el `location /api/` reenvía `Upgrade`/`Connection` para WebSocket; el proxy de desarrollo de
  Vite activa `ws: true`.
- **Frontend** (`apps/web/src/tablero/`): páginas `TableroCocinaPagina` y `TableroCajaPagina`, hook
  `useTiempoRealTablero` (cliente `@microsoft/signalr`), hook `useAlertaSonora` (Web Audio, sin archivos) y
  selector de sucursal reutilizando el patrón de `DisponibilidadPagina`.

Flujo de un cambio:

```
Cocinero pulsa "Lista" ──POST …/tablero/pedidos/{id}/lista──► MarcarListaHandler
   Pedido.MarcarLista() → GuardarCambiosAsync (xmin) → INotificadorTablero.PedidoCambioAsync(sucursal, id, actualizado)
                                                           └─► TableroHub grupo "{restauranteId}:{sucursalId}"
Tableros de la sucursal ◄── "PedidoCambio" {pedidoId, tipo} ── invalidan ['tablero', vista, slug, sucursal] → GET
```

## Componentes

- **Pedido (dominio, ampliado)**: `bool Pagado`, `DateTimeOffset? PagadoEn`.
  - `IniciarPreparacion()`: `Confirmada → EnPreparacion`; en `EnPreparacion` no hace nada; otro estado →
    `TransicionInvalidaException(Estado, EnPreparacion)`.
  - `MarcarLista()`: `EnPreparacion → ListaParaEntrega`; idempotente en `ListaParaEntrega`.
  - `MarcarPagado(ahora)`: en `Confirmada`/`EnPreparacion`/`ListaParaEntrega` sin pagar fija `Pagado` y `PagadoEn`;
    ya pagado no cambia nada; otro estado → `PedidoNoCobrableException` ("Este pedido ya no se puede cobrar").
  - `Entregar()`: `ListaParaEntrega` y pagado → `Entregada`; idempotente en `Entregada`; `ListaParaEntrega` sin
    pagar → `PedidoSinPagarException` ("Cobra el pedido antes de entregarlo"); otro estado →
    `TransicionInvalidaException`.
  Cubre: RF-06, RF-07, RF-08, RF-13, RF-14, RF-15
- **NombresEstado (dominio)**: nombre visible de cada `EstadoPedido` ("Pendiente de confirmación", "Nuevo",
  "En preparación", "Lista para entregar", "Entregada", "Expirada", "Cancelada"), usado por el mensaje de
  `TransicionInvalidaException` del tablero: "El pedido no se puede pasar de {desde} a {hacia}". El mensaje actual
  de la excepción (016) se sustituye por éste; 016 no lo expone al cliente. Cubre: RF-08
- **ObtenerTableroCocinaQuery / Handler**: `ListarActivosAsync([Confirmada, EnPreparacion])` en la sucursal del
  contexto, orden por `CreadoEn` ascendente; DTO `PedidoCocinaDto(Id, Numero, Canal, Estado, CreadoEn,
  Lineas[Cantidad, NombrePlatillo, NombreVariante, Opciones[NombreGrupo, NombreOpcion]])`. Cubre: RF-01
- **ObtenerTableroCajaQuery / Handler**: `ListarActivosAsync([Confirmada, EnPreparacion, ListaParaEntrega])`;
  DTO `PedidoCajaDto(Id, Numero, Canal, Estado, CreadoEn, NombreCliente, TelefonoCliente, Total, Pagado,
  PagadoEn)`. Cubre: RF-10
- **AccionTablero (Application)**: ejecutor de los cuatro commands: `ObtenerPorIdAsync` (filtro de restaurante y
  sucursal; inexistente → `NoEncontradoException` 404), aplica la transición, guarda y, si guardar lanza
  `ConflictoConcurrenciaException`, descarta los cambios en seguimiento (`IPedidoRepository.DescartarCambios()`,
  que limpia el *change tracker*), vuelve a cargar con `ObtenerPorIdAsync` y reaplica una vez (la idempotencia da el resultado correcto); un
  segundo conflicto → 409 "El pedido cambió. Actualiza el tablero". Si el estado o el pago cambiaron, llama a
  `INotificadorTablero` después de guardar. Devuelve `AccionTableroDto(Id, Estado, Pagado, PagadoEn)`.
  Cubre: RF-03, RF-06, RF-07, RF-13, RF-14, RF-18, RNF-05
- **IniciarPreparacionCommand, MarcarListaCommand, MarcarPagadoCommand, EntregarPedidoCommand** (+ validadores:
  id no vacío): cada uno invoca `AccionTablero` con su transición; `MarcarPagado` usa `TimeProvider`.
  Cubre: RF-06, RF-07, RF-13, RF-14
- **INotificadorTablero (Application)**: `Task PedidoCambioAsync(Guid restauranteId, Guid sucursalId, Guid
  pedidoId, TipoCambioTablero tipo, CancellationToken ct)`, `TipoCambioTablero { Nuevo, Actualizado }`. Las
  implementaciones nunca lanzan: registran el fallo (id del pedido, sin datos del cliente) y vuelven. Las pruebas
  de Application usan un doble que registra las llamadas. Cubre: RF-18, RF-20
- **ConfirmarPedidoWebHandler (016, ampliado)**: tras confirmar y guardar un pedido que estaba
  `PendienteConfirmacion` (el `GuardarCambiosAsync` de la verificación, sin transacción envolvente), notifica
  `Nuevo` con el `RestauranteId` y `SucursalId` del propio pedido; la confirmación repetida (ya `Confirmada`) no
  notifica.
  Cubre: RF-18
- **IPedidoRepository.ListarActivosAsync / GuardarCambiosAsync / DescartarCambios**: lista con líneas y opciones
  (los nombres de platillo, variante, grupo y opción ya están guardados como copia en `LineaPedido` y
  `OpcionLineaPedido`, Art. 13.2), sin seguimiento, filtrada por restaurante y sucursal del contexto;
  `GuardarCambiosAsync` lanza `ConflictoConcurrenciaException` ante `DbUpdateConcurrencyException` (además de lo
  que ya hace); `DescartarCambios()` limpia el seguimiento para el reintento. Las consultas también devuelven la
  `ZonaHoraria` de la sucursal del contexto. Cubre: RF-01, RF-10, RNF-05
- **TableroController** (`api/r/{slug}/s/{sucursal}/tablero`): `GET cocina` y `POST pedidos/{id}/preparacion`,
  `POST pedidos/{id}/lista` con `[RequiereRol(AdministradorGeneral, AdministradorSucursal, Cocinero)]`;
  `GET caja`, `POST pedidos/{id}/pago`, `POST pedidos/{id}/entrega` con `[RequiereRol(AdministradorGeneral,
  AdministradorSucursal, Cajero)]`. Delgado: envía a MediatR. Cubre: RF-01, RF-02, RF-06, RF-07, RF-10, RF-11,
  RF-13, RF-14
- **FiltroExcepciones (ampliado)**: `TransicionInvalidaException`, `PedidoSinPagarException` y
  `PedidoNoCobrableException` → 400 ProblemDetails con el mensaje en `detail`; `ConflictoConcurrenciaException`
  → 409. Cubre: RF-08, RF-13, RF-15, RNF-05
- **TableroHub** (`/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`, `[Authorize]` con los roles de RF-02 ∪ RF-11):
  los middlewares de contexto ya validaron restaurante, sucursal y acceso (404 si no). `OnConnectedAsync` añade la
  conexión al grupo `"{restauranteId}:{sucursalId}"` del `ContextoSucursal` de la petición; sin contexto, aborta
  la conexión. No expone métodos al cliente. Evento al cliente: `PedidoCambio` con `{ pedidoId, tipo }` (`"nuevo"`
  / `"actualizado"`). Cubre: RF-18, RF-19, RNF-02, RNF-03
- **NotificadorTableroSignalR** (Web API): `IHubContext<TableroHub>` → `Clients.Group(...).SendAsync`; captura y
  registra cualquier excepción. Cubre: RF-18, RF-20
- **Autenticación del hub**: en `AddJwtBearer`, `OnMessageReceived` toma `access_token` de la query sólo si la
  ruta termina en `/tablero/tiempo-real` (y su `/negotiate`). Cubre: RF-19, RNF-02
- **nginx.conf / vite.config.ts**: `proxy_http_version 1.1`, `Upgrade $http_upgrade`, `Connection` por `map` en
  `/api/`; `ws: true` en el proxy de `/api` de Vite. Cubre: RNF-01, RNF-02
- **apiTablero.ts (frontend)**: `obtenerCocina`, `obtenerCaja`, `iniciarPreparacion`, `marcarLista`,
  `marcarPagado`, `entregar`, con los tipos de los DTO. Cubre: RF-01, RF-06, RF-07, RF-10, RF-13, RF-14
- **useTiempoRealTablero(slug, sucursal, alAvisar)**: conexión `HubConnectionBuilder` a la URL del hub con
  `accessTokenFactory` desde la sesión y la política de reintento indefinida descrita en el enfoque (401 en la
  negociación → sesión terminada); en `PedidoCambio` invalida la consulta de la
  vista y llama a `alAvisar(tipo)`; en `onreconnected` invalida; expone `conectado` para el aviso "Sin conexión en
  tiempo real. Reconectando…". Se cierra al desmontar o cambiar de sucursal. Cubre: RF-21
- **useAlertaSonora()**: estado `activado` en `sessionStorage` (`tablero.sonido`), `alternar()` (el clic crea o
  reanuda el `AudioContext`), `sonar()` (dos tonos cortos con `OscillatorNode`). Botón "Activar sonido" /
  "Silenciar". Cubre: RF-22
- **SelectorSucursalTablero**: lista las sucursales accesibles (como `DisponibilidadPagina`: el general, todas las
  activas; el resto, las de su sesión); recuerda la elegida en `sessionStorage` (`tablero.sucursal.{slug}`); con
  una sola sucursal no se muestra. Cubre: RF-05
- **TableroCocinaPagina** (`/r/:slug/tablero/cocina`, `RutaProtegida` con los roles de RF-02): tarjetas según
  RF-04, botones "Iniciar preparación" / "Lista" según RF-09, mensaje de error por tarjeta, estado vacío "No hay
  pedidos por preparar"; reloj de 30 s para refrescar "hace {n} min". Cubre: RF-04, RF-05, RF-09, RF-21, RF-22
- **TableroCajaPagina** (`/r/:slug/tablero/caja`, roles de RF-11): filas/tarjetas según RF-12, "Pagado" con
  diálogo de confirmación (RF-16), "Entregada" habilitado/deshabilitado según RF-17, estado vacío "No hay pedidos
  activos". Cubre: RF-12, RF-16, RF-17, RF-21, RF-22
- **InicioRestaurante (ampliado)**: enlaces "Cocina" y "Caja" según rol. Cubre: RF-23

## Datos

- Tabla `pedidos`: nuevas columnas `pagado boolean not null default false` y `pagado_en timestamptz null`
  (migración EF Core `PagoPedido`, Art. 10.1). Los pedidos existentes quedan sin pagar.
- Índice `ix_pedidos_sucursal_estado (sucursal_id, estado)` para las consultas del tablero (sólo pedidos activos).
- Sin tablas nuevas. SignalR no persiste nada; los grupos viven en memoria de la única instancia de la API.
- DTO del tablero: estados y canal como cadenas del enum (`"Confirmada"`, `"Web"`), como el resto de la API; la
  pantalla traduce a los nombres visibles.

## Manejo de errores

| Situación | Respuesta |
|---|---|
| Sin sesión / token inválido | 401 (también en la negociación del hub) |
| Rol sin permiso para la vista o la acción | 403 |
| Sucursal ajena, inexistente o sin acceso; pedido de otra sucursal o restaurante | 404 "Sucursal no disponible" / "No encontrado" |
| Transición no permitida | 400 `detail` "El pedido no se puede pasar de {desde} a {hacia}" |
| Entregar sin pagar | 400 `detail` "Cobra el pedido antes de entregarlo" |
| Cobrar un pedido entregado, cancelado, expirado o pendiente | 400 `detail` "Este pedido ya no se puede cobrar" |
| Acción repetida hacia el mismo estado / pago repetido | 200 sin cambios ni aviso |
| Conflicto de concurrencia que persiste tras un reintento | 409 "El pedido cambió. Actualiza el tablero" |
| Fallo al enviar el aviso SignalR | La acción responde 200; log de advertencia con el id del pedido |
| Conexión de tiempo real caída (cliente) | Aviso "Sin conexión en tiempo real. Reconectando…"; al reconectar, recarga |

Ningún error devuelve trazas ni mensajes internos (Art. 11); los mensajes de dominio de esta tabla son los únicos
textos de excepción que llegan al cliente.

## Estrategia de pruebas

Todas las pruebas se nombran `017/RF-NN: …`.

- **Dominio (xUnit)**: cada transición desde cada estado (válida, idempotente, inválida con su mensaje);
  `MarcarPagado` fija `PagadoEn` y no la cambia al repetir; `Entregar` sin pagar lanza `PedidoSinPagarException`.
- **Application (xUnit + dobles)**: queries filtran estados y ordenan; commands notifican tras guardar con el tipo
  correcto, no notifican si no hubo cambio, reintentan una vez ante conflicto, 409 al segundo; el fallo del
  notificador no rompe la acción; `ConfirmarPedidoWeb` notifica `Nuevo` sólo la primera vez.
- **Web API (WebApplicationFactory, como las features previas)**: 401/403 por rol en cada endpoint; 404 restaurante
  A/B y sucursal A/B (Art. 12.5); 400 con los textos exactos; contrato de los DTO. Hub: un cliente
  `Microsoft.AspNetCore.SignalR.Client` de prueba se conecta con token de cocinero de la sucursal A, recibe
  `PedidoCambio` al confirmar un pedido de A y no al de B; la conexión a la sucursal B se rechaza.
- **Integración PostgreSQL (Testcontainers)**: migración `PagoPedido`; dos `MarcarPagado` / `Entregar`
  concurrentes sobre el mismo pedido terminan en un estado coherente sin 500 (RNF-05).
- **Vitest + Testing Library**: render de tarjetas y filas con los textos exactos, estados vacíos, diálogo de
  pago, botón "Entregada" deshabilitado, `useAlertaSonora` (sessionStorage y alternar), `useTiempoRealTablero`
  con un doble de `HubConnection` (invalida en aviso y en reconexión, aviso de desconexión).
- **Playwright simulada (`apps/web/e2e/`)**: API simulada con `page.route` y un doble del hub inyectado en la
  página (el cliente SignalR se obtiene de una fábrica reemplazable en pruebas): flujo Cocina (iniciar → lista →
  sale), flujo Caja (pagado con confirmación → entregada → sale), "Cobra antes de entregar", aviso `nuevo` hace
  aparecer un pedido sin recargar, selector de sucursal, aviso de desconexión; escritorio 1440 y tableta 768.
- **Playwright completa (`apps/web/e2e-stack/`)**: con el sistema real y `WHATSAPP_MODO_PRUEBAS=true`, se registra
  y confirma un pedido web; el tablero de Cocina abierto lo muestra sin recargar; se inicia, se marca lista; en
  Caja se cobra y se entrega y desaparece.
- **Documentación (Art. 5)**: `docs/context/http/tablero.http`, glosarios (`TableroHub`, `PedidoCambio`,
  `Pagado`), ONBOARDING (WebSocket por nginx) y mapa de arquitectura, en la tarea que crea cada pieza.
