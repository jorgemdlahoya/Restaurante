---
feature: 017-web-05-tablero-de-caja-y-cocina-en-tiemp
estado: borrador
---
# Tareas: WEB-05: Tablero de Caja y Cocina en tiempo real

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** tablero del backoffice con las vistas Cocina (`/r/{slug}/tablero/cocina`) y Caja
(`/r/{slug}/tablero/caja`) que muestra los pedidos activos de la sucursal, permite "Iniciar preparación", "Lista",
"Pagado" y "Entregada", y se actualiza en tiempo real con SignalR y alerta sonora.

**Arquitectura:**
- Domain `Pedidos/`: `Pedido` gana `Pagado`, `PagadoEn` y cuatro transiciones; `NombresEstado`,
  `PedidoSinPagarException`, `PedidoNoCobrableException`.
- Application:
  - `Abstracciones/INotificadorTablero` (+ `TipoCambioTablero`); `IPedidoRepository` gana `ListarActivosAsync`,
    `ObtenerZonaHorariaSucursalAsync` y `DescartarCambios`;
  - `Features/Tablero/`: `ObtenerTableroCocina`, `ObtenerTableroCaja`, `AccionTablero` y los commands
    `IniciarPreparacion`, `MarcarLista`, `MarcarPagado`, `EntregarPedido`; `ConfirmarPedidoWeb` notifica `Nuevo`.
- Infrastructure: columnas `pagado` / `pagado_en`, índice `ix_pedidos_sucursal_estado`, migración `PagoPedido`.
- WebApi: `TableroController`, `TableroHub`, `NotificadorTableroSignalR`, `access_token` para el hub,
  `FiltroExcepciones` ampliado. `apps/web/nginx.conf` y `vite.config.ts` con WebSocket.
- Frontend `apps/web/src/tablero/`: `apiTablero.ts`, `useTiempoRealTablero`, `useAlertaSonora`,
  `SelectorSucursalTablero`, `TableroCocinaPagina`, `TableroCajaPagina`; enlaces en `InicioRestaurante`.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, ASP.NET Core SignalR, xUnit,
Testcontainers, `Microsoft.AspNetCore.SignalR.Client` (sólo en `Restaurante.WebApi.Tests`); React + TypeScript +
Vite, TanStack Query, `@microsoft/signalr` 8.x, Vitest + Testing Library, Playwright 1.49 (`page.routeWebSocket`).

**Spec:** `specs/017-web-05-tablero-de-caja-y-cocina-en-tiemp/requerimiento.md` y `diseno.md` (incluidas las
"decisiones mías" del enfoque); constitución en `specs/000-constitucion/`. Base de patrones:
- 010: `DisponibilidadController` (rutas de sucursal, `[RequiereRol]`), `DisponibilidadPagina` (selector de
  sucursal, `MarcoRestaurante sinSelectorSucursal`), `e2e/apiSimuladaDisponibilidad.ts`, `e2e/disponibilidad.spec.ts`.
- 016: `Pedido.Confirmar()`, `TransicionInvalidaException`, `ConfirmarPedidoWebHandler`, `PedidoRepository`,
  `PedidoConfiguration` (`xmin`), `FabricaApi` (dobles de repositorio en memoria), `e2e-stack/arranquePedido.ts`.
- `apps/web/src/api/cliente.ts` (`pedirApi`, `alSesionInvalida`), `sesion/ProveedorSesion.tsx`.

## Restricciones globales

- **Nombres de las pruebas:** `017/RF-NN: …` (o `017/RNF-NN: …`) en xUnit (`DisplayName`), Vitest y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`. Migración desde `apps/api`: `dotnet tool run dotnet-ef -- migrations add PagoPedido --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Rutas HTTP** (todas bajo `api/r/{slug}/s/{sucursal}/tablero`):
  - Cocina — `[RequiereRol(AdministradorGeneral, AdministradorSucursal, Cocinero)]`: `GET cocina`, `POST pedidos/{id:guid}/preparacion`, `POST pedidos/{id:guid}/lista`;
  - Caja — `[RequiereRol(AdministradorGeneral, AdministradorSucursal, Cajero)]`: `GET caja`, `POST pedidos/{id:guid}/pago`, `POST pedidos/{id:guid}/entrega`.
- **Hub:** `MapHub<TableroHub>("/api/r/{slug}/s/{sucursal}/tablero/tiempo-real")`; grupo `"{restauranteId}:{sucursalId}"`; evento al cliente `PedidoCambio` con `{ pedidoId, tipo }`, `tipo` ∈ `"nuevo"` | `"actualizado"`; roles admitidos: `administrador_general`, `administrador_sucursal`, `cocinero`, `cajero`.
- **Respuestas:**
  - `GET cocina` → `{ zonaHoraria, pedidos: [{ id, numero, canal, estado, creadoEn, lineas: [{ cantidad, nombrePlatillo, nombreVariante, opciones: [{ nombreGrupo, nombreOpcion }] }] }] }`;
  - `GET caja` → `{ zonaHoraria, pedidos: [{ id, numero, canal, estado, creadoEn, nombreCliente, telefonoCliente, total, pagado, pagadoEn }] }`;
  - acciones → 200 `{ id, estado, pagado, pagadoEn }`;
  - `estado` y `canal` como nombre del enum (`"Confirmada"`, `"Web"`); orden por `creadoEn` ascendente.
- **Mensajes del servidor (exactos, en `detail`):**
  - 400 (`title` `Solicitud inválida`): `El pedido no se puede pasar de {desde} a {hacia}`, `Cobra el pedido antes de entregarlo`, `Este pedido ya no se puede cobrar`;
  - 409 (`title` `Conflicto`): `El pedido cambió. Actualiza el tablero`.
- **Nombres visibles de estado (`NombresEstado`):**
  - `PendienteConfirmacion` → `Pendiente de confirmación`;
  - `Confirmada` → `Nuevo`;
  - `EnPreparacion` → `En preparación`;
  - `ListaParaEntrega` → `Lista para entregar`;
  - `Entregada` → `Entregada`;
  - `Expirada` → `Expirada`;
  - `Cancelada` → `Cancelada`.
- **Textos de pantalla (exactos):**
  - títulos: `Cocina`, `Caja`; vacíos: `No hay pedidos por preparar`, `No hay pedidos activos`;
  - tarjeta: `#{numero}`, hora `HH:mm` en la zona de la sucursal, canal `Web` / `WhatsApp`, `hace {n} min`, línea `{cantidad} × {platillo} {variante}`, opción `{grupo}: {opción}`;
  - botones: `Iniciar preparación`, `Lista`, `Pagado`, `Entregada`;
  - marcas: `Pagado` / `Por cobrar`; `Entregada` deshabilitado con `Cobra antes de entregar`;
  - diálogo: `¿Confirmas que cobraste el pedido #{numero} por {total}?`, botones `Sí, cobrado` y `Cancelar`;
  - sonido: `Activar sonido` / `Silenciar`; conexión: `Sin conexión en tiempo real. Reconectando…`;
  - enlaces de inicio: `Cocina`, `Caja`.
- **Total con formato de moneda:** el mismo formateador que ya usa el backoffice o la web pública (`$1,234.50`, MXN).
- **Almacenamiento del navegador (`sessionStorage`):** `tablero.sonido` (`"1"` activado), `tablero.sucursal.{slug}`.
- **Reconexión:** reintentos a 0, 2, 5 y 10 s y luego cada 30 s sin límite; si la conexión queda cerrada, `start()` con la misma pauta; 401 en la negociación → sesión inválida (mismo mecanismo que `pedirApi`).
- **Art. 5:** `docs/context/http/tablero.http`, glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`), `docs/context/architecture-map.md` y `docs/ONBOARDING.md` en la tarea que cambia cada cosa.
- **Frontend:** sólo variables de tema; botones de acción ≥ 44 px de alto; pruebas en los proyectos `escritorio` (1440) y `movil` (390) más una comprobación a 768 px; `encodeURIComponent` en los segmentos.

## Foco de revisión

1. **Dos cajeros pulsan "Pagado" o "Entregada" a la vez** sobre el mismo pedido: ambos reciben 200 (o el 400 que corresponda), el pedido queda coherente y `PagadoEn` no cambia; nunca 500 (T-02, T-05).
2. **Un cocinero de la sucursal A** intenta conectarse al hub de la B o la consulta de la B: se rechaza con 404 y nunca recibe avisos de la B (T-03, T-04).
3. **Tableta abierta toda la noche** durante un reinicio del servidor o una caída de red larga: vuelve a conectar sola y recarga la lista (T-07).
4. **Pedido confirmado mientras el tablero estaba desconectado:** aparece al recuperar la conexión, sin recargar la página (T-07, T-08).
5. **Pedido activo de un día anterior** (p. ej. olvidado anoche): sigue en Cocina y Caja hasta cerrarlo (T-02, T-03).

---

### T-01 [RF-06, RF-07, RF-08, RF-13, RF-14, RF-15]: Transiciones del tablero y pago en el dominio

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/Pedidos/Pedido.cs`, `TransicionInvalidaException.cs`
- Crear: `apps/api/src/Restaurante.Domain/Pedidos/NombresEstado.cs`, `PedidoSinPagarException.cs`, `PedidoNoCobrableException.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/PedidoTableroTests.cs`

**Interfaces:**
- Produce en `Pedido`: `bool Pagado`, `DateTimeOffset? PagadoEn`; `void IniciarPreparacion()`, `void MarcarLista()`, `void MarcarPagado(DateTimeOffset ahora)`, `void Entregar()` (reglas de diseño, componente "Pedido").
- Produce `NombresEstado.Visible(EstadoPedido) → string`; `TransicionInvalidaException` con mensaje `El pedido no se puede pasar de {Visible(desde)} a {Visible(hacia)}`.
- Produce `PedidoSinPagarException` (mensaje `Cobra el pedido antes de entregarlo`) y `PedidoNoCobrableException` (`Este pedido ya no se puede cobrar`).

- [ ] **Paso 1: Pruebas que fallan** (xUnit):
  - `"017/RF-06: iniciar preparación pasa de Confirmada a EnPreparacion y repetirlo no cambia nada"`;
  - `"017/RF-07: marcar lista pasa de EnPreparacion a ListaParaEntrega y repetirlo no cambia nada"`;
  - `"017/RF-08: las transiciones no permitidas lanzan con el nombre visible de los estados"` (Theory sobre los 7 estados × 3 transiciones de estado; p. ej. `MarcarLista` en `Confirmada` → `El pedido no se puede pasar de Nuevo a Lista para entregar`);
  - `"017/RF-13: cobrar fija Pagado y PagadoEn y repetirlo no cambia la fecha"` (en los 3 estados activos);
  - `"017/RF-13: cobrar un pedido pendiente, entregado, expirado o cancelado lanza PedidoNoCobrableException"`;
  - `"017/RF-14: entregar un pedido lista y pagado lo deja Entregada y repetirlo no cambia nada"`;
  - `"017/RF-15: entregar un pedido lista sin pagar lanza PedidoSinPagarException"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~017/"` → no compila.
- [ ] **Paso 3:** implementar siguiendo el patrón de `Confirmar()`; comprobar que ninguna prueba de la 016 dependa del texto anterior de `TransicionInvalidaException`.
- [ ] **Paso 4:** PASS (Domain completo, incluidas 015 y 016).
- [ ] **Paso 5:** `git commit -m "feat(017): transiciones del tablero y pago en el dominio (T-01)"`.

### T-02 [RF-01, RF-10]: Persistencia del pago y lista de pedidos activos

Cubre también: RNF-05.

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/IPedidoRepository.cs`; `apps/api/src/Restaurante.Infrastructure/Persistencia/PedidoConfiguration.cs`, `PedidoRepository.cs`; migración nueva `PagoPedido`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/PedidoRepositoryTableroTests.cs`

**Interfaces:**
- Produce en `IPedidoRepository`:
  - `Task<IReadOnlyList<Pedido>> ListarActivosAsync(IReadOnlyCollection<EstadoPedido> estados, CancellationToken ct)`: con líneas y opciones (`Orden`), sin seguimiento, restaurante y sucursal del contexto, `CreadoEn` ascendente;
  - `Task<string> ObtenerZonaHorariaSucursalAsync(CancellationToken ct)`: zona de la sucursal del contexto;
  - `void DescartarCambios()`: `ChangeTracker.Clear()`;
  - `GuardarCambiosAsync` además lanza `ConflictoConcurrenciaException` ante `DbUpdateConcurrencyException`.

- [ ] **Paso 1: Pruebas que fallan** (integración):
  - `"017/RF-01: lista los pedidos activos de la sucursal con líneas y opciones en orden"` (incluye un pedido de ayer `Confirmada`, Foco 5; excluye `PendienteConfirmacion`, `Entregada` y uno de otra sucursal y otro restaurante);
  - `"017/RF-10: el pago se guarda y se lee"` (`Pagado`, `PagadoEn` tras guardar y recargar);
  - `"017/RNF-05: guardar un pedido cambiado por otro contexto lanza ConflictoConcurrenciaException y tras descartar se puede reaplicar"` (dos `DbContext`, Foco 1).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~017/"` → no compila.
- [ ] **Paso 3:** implementar; columnas `pagado boolean not null default false`, `pagado_en timestamptz null`, índice `ix_pedidos_sucursal_estado (sucursal_id, estado)`; generar la migración `PagoPedido`.
- [ ] **Paso 4:** PASS (Infrastructure completo, incluidas 015 y 016).
- [ ] **Paso 5:** `git commit -m "feat(017): persistencia del pago y pedidos activos (T-02)"`.

### T-03 [RF-01, RF-02, RF-03, RF-10, RF-11]: Consultas del tablero

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Tablero/ObtenerTableroCocina/` (`ObtenerTableroCocinaQuery.cs`, `ObtenerTableroCocinaHandler.cs`, `TableroCocinaDto.cs`), `Features/Tablero/ObtenerTableroCaja/` (`ObtenerTableroCajaQuery.cs`, `ObtenerTableroCajaHandler.cs`, `TableroCajaDto.cs`); `apps/api/src/Restaurante.WebApi/Controllers/TableroController.cs`; `docs/context/http/tablero.http`
- Modificar: `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/FabricaApi.cs` (el doble de `IPedidoRepository` implementa los métodos de T-02 y permite sembrar pedidos en cualquier estado y fecha); glosarios
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Tablero/ObtenerTableroTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Tablero/ConsultasTableroTests.cs`

**Interfaces:**
- Consume T-01, T-02.
- Produce `TableroCocinaDto(string ZonaHoraria, IReadOnlyList<PedidoCocinaDto> Pedidos)`, `PedidoCocinaDto(Guid Id, int Numero, string Canal, string Estado, DateTimeOffset CreadoEn, IReadOnlyList<LineaCocinaDto> Lineas)`, `LineaCocinaDto(int Cantidad, string NombrePlatillo, string NombreVariante, IReadOnlyList<OpcionCocinaDto> Opciones)`, `OpcionCocinaDto(string NombreGrupo, string NombreOpcion)`.
- Produce `TableroCajaDto(string ZonaHoraria, IReadOnlyList<PedidoCajaDto> Pedidos)`, `PedidoCajaDto(Guid Id, int Numero, string Canal, string Estado, DateTimeOffset CreadoEn, string NombreCliente, string TelefonoCliente, decimal Total, bool Pagado, DateTimeOffset? PagadoEn)`.
- Produce `TableroController` con los dos `GET` (las acciones llegan en T-05).

- [ ] **Paso 1: Pruebas que fallan:**
  - Application: `"017/RF-01: Cocina pide Confirmada y EnPreparacion y mapea líneas y opciones"`; `"017/RF-10: Caja pide los tres estados activos y mapea cliente, total y pago"`.
  - WebApi: `"017/RF-01: GET cocina devuelve el contrato con zonaHoraria"` (el JSON no contiene `nombreCliente`, `telefonoCliente` ni `total`); `"017/RF-10: GET caja devuelve el contrato"` (sin `lineas`); `"017/RF-02: cocina admite cocinero y administradores; cajero 403; sin token 401"`; `"017/RF-11: caja admite cajero y administradores; cocinero 403; sin token 401"`; `"017/RF-03: restaurante A no ve el tablero de B y una sucursal no asignada responde 404"` (Foco 2).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~017/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `tablero.http` con los dos `GET` y token de ejemplo como *placeholder*.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(017): consultas del tablero de Cocina y Caja (T-03)"`.

### T-04 [RF-18, RF-19, RF-20]: Tiempo real con SignalR

Cubre también: RNF-02, RNF-03.

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/INotificadorTablero.cs` (+ `TipoCambioTablero`); `apps/api/src/Restaurante.WebApi/TiempoReal/TableroHub.cs`, `NotificadorTableroSignalR.cs`
- Modificar: `Restaurante.WebApi/DependencyInjection.cs` (`AddSignalR`, notificador, `OnMessageReceived` del JWT), `Program.cs` (`MapHub`), `ConfirmarPedidoWebHandler.cs` (notifica `Nuevo`), `apps/web/nginx.conf`, `apps/web/vite.config.ts`, `FabricaApi.cs`, `Restaurante.WebApi.Tests.csproj` (paquete `Microsoft.AspNetCore.SignalR.Client`), `docs/ONBOARDING.md`, `docs/context/architecture-map.md`, glosarios
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/ConfirmarPedidoWebNotificacionTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Tablero/TableroHubTests.cs`

**Interfaces:**
- Produce `INotificadorTablero.PedidoCambioAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId, TipoCambioTablero tipo, CancellationToken ct) → Task` (nunca lanza); `enum TipoCambioTablero { Nuevo, Actualizado }`.
- Produce `TableroHub : Hub` (sin métodos públicos); `OnConnectedAsync` lee `IContextoRestaurante` / `IContextoSucursal` de `Context.GetHttpContext()!.RequestServices` y el claim `role`; sin contexto o con rol ajeno → `Context.Abort()`; si no, `Groups.AddToGroupAsync(Context.ConnectionId, $"{restauranteId}:{sucursalId}")`.
- Produce `NotificadorTableroSignalR(IHubContext<TableroHub>, ILogger<…>)`: envía `PedidoCambio` con `{ pedidoId, tipo = "nuevo" | "actualizado" }`; captura y registra cualquier excepción (sólo el id del pedido).
- JWT: `OnMessageReceived` toma `access_token` de la query sólo si la ruta contiene `/tablero/tiempo-real`.

- [ ] **Paso 1: Pruebas que fallan:**
  - Application: `"017/RF-18: confirmar un pedido pendiente notifica Nuevo con su restaurante y sucursal"`; `"017/RF-18: confirmar un pedido ya confirmado no notifica"`; `"017/RF-20: si el notificador falla la confirmación responde igual"`.
  - WebApi (`HubConnectionBuilder` contra `FabricaApi.Server.CreateHandler()`, transporte LongPolling o WebSockets del `TestServer`): `"017/RF-18: un cocinero conectado a la sucursal A recibe PedidoCambio nuevo al confirmar un pedido de A"` (el payload sólo tiene `pedidoId` y `tipo`, RNF-03); `"017/RF-18: no recibe avisos de pedidos de la sucursal B"`; `"017/RF-19: conectarse a una sucursal no asignada falla con 404"` (Foco 2); `"017/RF-19: sin token falla con 401 y con rol de plataforma no se une"`; `"017/RNF-02: el token viaja en access_token sólo para la ruta del hub"` (un `GET …/tablero/cocina?access_token=…` sin cabecera responde 401).
- [ ] **Paso 2:** filtro `017/&Category!=Integracion` → FAIL.
- [ ] **Paso 3:** implementar; nginx: `map $http_upgrade $connection_upgrade { default upgrade; '' close; }` en el nivel `http` (o archivo incluido) y en `location /api/` `proxy_http_version 1.1; proxy_set_header Upgrade $http_upgrade; proxy_set_header Connection $connection_upgrade; proxy_read_timeout 1h;`; Vite: `'/api': { target: 'http://localhost:5000', ws: true }`. ONBOARDING: el tablero usa WebSocket a través del mismo proxy.
- [ ] **Paso 4:** PASS (WebApi y Application completos).
- [ ] **Paso 5:** `git commit -m "feat(017): avisos en tiempo real del tablero con SignalR (T-04)"`.

### T-05 [RF-02, RF-03, RF-06, RF-07, RF-08, RF-11, RF-13, RF-14, RF-15, RF-18, RF-20]: Acciones del tablero

Cubre también: RNF-05.

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Tablero/Acciones/` (`AccionTablero.cs`, `AccionTableroDto.cs`, `IniciarPreparacionCommand.cs`, `MarcarListaCommand.cs`, `MarcarPagadoCommand.cs`, `EntregarPedidoCommand.cs`, sus handlers y `ValidadorAccionTablero` por command)
- Modificar: `TableroController.cs` (cuatro `POST`), `FiltroExcepciones.cs` (400 para `TransicionInvalidaException`, `PedidoSinPagarException`, `PedidoNoCobrableException`; 409 `El pedido cambió. Actualiza el tablero` cuando `AccionTablero` agota el reintento), `docs/context/http/tablero.http`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Tablero/AccionesTableroTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Tablero/AccionesTableroTests.cs`, `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/AccionesTableroConcurrenciaTests.cs`

**Interfaces:**
- Consume T-01, T-02, T-04.
- Produce `AccionTablero.EjecutarAsync(Guid pedidoId, Action<Pedido> transicion, CancellationToken ct) → Task<AccionTableroDto>`: `ObtenerPorIdAsync` (null → `NoEncontradoException`) → aplicar → si cambió estado o pago, `GuardarCambiosAsync`; ante `ConflictoConcurrenciaException`, `DescartarCambios()`, recargar y reaplicar una vez; segundo conflicto → excepción que el filtro traduce a 409 → tras guardar, `PedidoCambioAsync(…, Actualizado)`. Sin cambio → no guarda ni notifica.
- Produce `AccionTableroDto(Guid Id, string Estado, bool Pagado, DateTimeOffset? PagadoEn)`; `MarcarPagado` toma la hora de `TimeProvider`.

- [ ] **Paso 1: Pruebas que fallan:**
  - Application: `"017/RF-06: iniciar preparación guarda y notifica Actualizado"`; `"017/RF-07: marcar lista guarda, notifica y no envía nada al cliente"` (el doble de `IEnviadorWhatsApp` no recibe llamadas); `"017/RF-13: cobrar usa la hora del TimeProvider y repetirlo no guarda ni notifica"`; `"017/RF-14: entregar guarda y notifica"`; `"017/RNF-05: un conflicto se reintenta una vez y el segundo responde El pedido cambió"`; `"017/RF-20: si el notificador falla la acción responde 200"`.
  - WebApi: `"017/RF-08: 400 con el mensaje exacto al marcar lista un pedido Nuevo"`; `"017/RF-15: 400 Cobra el pedido antes de entregarlo"`; `"017/RF-13: 400 Este pedido ya no se puede cobrar en un pedido entregado"`; `"017/RF-02: cajero no puede iniciar preparación (403)"`; `"017/RF-11: cocinero no puede cobrar ni entregar (403)"`; `"017/RF-03: acciones sobre un pedido de otra sucursal o restaurante responden 404"`.
  - Integración: `"017/RNF-05: dos cobros y dos entregas simultáneos terminan coherentes sin 500"` (Foco 1; `PagadoEn` del primero se conserva).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~017/"` → FAIL.
- [ ] **Paso 3:** implementar; `tablero.http` con las cuatro acciones.
- [ ] **Paso 4:** PASS (`dotnet test apps/api` completo).
- [ ] **Paso 5:** `git commit -m "feat(017): acciones de Cocina y Caja en el tablero (T-05)"`.

### T-06 [RF-01, RF-06, RF-07, RF-10, RF-13, RF-14]: Cliente del API del tablero

**Archivos:**
- Crear: `apps/web/src/tablero/apiTablero.ts`, `apps/web/src/tablero/apiTablero.test.ts`

**Interfaces:**
- Consume `pedirApi` de `api/cliente.ts`.
- Produce tipos `TableroCocina`, `PedidoCocina`, `LineaCocina`, `TableroCaja`, `PedidoCaja`, `AccionTablero` (camelCase del contrato) y funciones `obtenerCocina(token, slug, sucursal)`, `obtenerCaja(…)`, `iniciarPreparacion(token, slug, sucursal, id)`, `marcarLista(…)`, `marcarPagado(…)`, `entregar(…)` → `Promise<…>`; claves de consulta `claveTablero(vista: 'cocina' | 'caja', slug, sucursal)` = `['tablero', vista, slug, sucursal]`.

- [ ] **Paso 1: Pruebas que fallan** (Vitest, `fetch` simulado): `"017/RF-01: obtenerCocina pide GET …/tablero/cocina con el token"`; `"017/RF-10: obtenerCaja pide GET …/tablero/caja"`; `"017/RF-06: iniciarPreparacion hace POST …/preparacion"` (y análogos `RF-07` lista, `RF-13` pago, `RF-14` entrega); los segmentos van con `encodeURIComponent`.
- [ ] **Paso 2:** `npx vitest run src/tablero` (en `apps/web`) → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(017): cliente del API del tablero (T-06)"`.

### T-07 [RF-21, RF-22]: Conexión en tiempo real y alerta sonora en el cliente

**Archivos:**
- Crear: `apps/web/src/tablero/useTiempoRealTablero.ts`, `useAlertaSonora.ts` y sus `.test.ts(x)`
- Modificar: `apps/web/package.json` (`@microsoft/signalr` 8.x), `apps/web/src/api/cliente.ts` (exportar `notificarSesionInvalida()` si el mecanismo de `alSesionInvalida` no lo expone ya), `docs/context/architecture-map.md`

**Interfaces:**
- Consume T-06 (`claveTablero`), `urlApi`, la sesión (token).
- Produce `useTiempoRealTablero({ slug, sucursal, vista, alAvisar }: { …; alAvisar: (tipo: 'nuevo' | 'actualizado') => void }) → { conectado: boolean }`: crea la conexión con `accessTokenFactory`, la pauta de reintento de "Restricciones globales" (`withAutomaticReconnect` con `nextRetryDelayInMilliseconds` que nunca devuelve `null`, más reinicio de `start()` en `onclose`), en `PedidoCambio` invalida `claveTablero(vista, …)` y llama a `alAvisar`, en `onreconnected` (y tras un `start()` exitoso posterior a un cierre) invalida; 401 en la negociación → `notificarSesionInvalida()`; detiene la conexión al desmontar o al cambiar de sucursal.
- Produce `useAlertaSonora() → { activado: boolean, alternar: () => void, sonar: () => void }` (`sessionStorage` `tablero.sonido`; `alternar` crea/reanuda el `AudioContext`; `sonar` reproduce dos tonos cortos con `OscillatorNode` sólo si está activado; todo acceso a `sessionStorage` y `AudioContext` en `try/catch`).

- [ ] **Paso 1: Pruebas que fallan** (Vitest, `vi.mock('@microsoft/signalr')` con un doble de `HubConnection`): `"017/RF-21: un aviso invalida la consulta de la vista y llama a alAvisar con el tipo"`; `"017/RF-21: al reconectar invalida la consulta"` (Foco 4); `"017/RF-21: conectado es false mientras se reconecta"`; `"017/RF-21: la pauta de reintento sigue cada 30 s sin rendirse y reinicia tras un cierre"` (Foco 3); `"017/RF-21: un 401 en la negociación marca la sesión como inválida"`; `"017/RF-22: el sonido empieza desactivado, se alterna y se recuerda en sessionStorage"`; `"017/RF-22: sonar no reproduce nada con el sonido desactivado"`.
- [ ] **Paso 2:** `npx vitest run src/tablero` → FAIL.
- [ ] **Paso 3:** `npm install @microsoft/signalr@8` (en `apps/web`) e implementar.
- [ ] **Paso 4:** PASS; `npx tsc -b` limpio.
- [ ] **Paso 5:** `git commit -m "feat(017): conexión en tiempo real y alerta sonora del tablero (T-07)"`.

### T-08 [RF-04, RF-05, RF-09, RF-21, RF-22, RF-23]: Pantalla de Cocina
UI: sí

Cubre también: RNF-04.

**Archivos:**
- Crear: `apps/web/src/tablero/SelectorSucursalTablero.tsx`, `TableroCocinaPagina.tsx`, `TarjetaCocina.tsx`, `BarraTablero.tsx` (título, selector, botón de sonido, aviso de conexión) y sus `.module.css` y `.test.tsx`; `apps/web/e2e/apiSimuladaTablero.ts`, `apps/web/e2e/hubSimulado.ts`, `apps/web/e2e/tableroCocina.spec.ts`
- Modificar: `apps/web/src/App.tsx` (ruta `tablero/cocina`), `apps/web/src/restaurante/InicioRestaurante.tsx` (enlace `Cocina` para `cocinero`, `administrador_sucursal`, `administrador_general`)

**Interfaces:**
- Consume T-06, T-07.
- Produce `SelectorSucursalTablero` y `BarraTablero`, reutilizables por T-09; `apiSimuladaTablero.ts` con `simularTableroCocina(page, slug, sucursal, { pedidos, acciones })` y `simularTableroCaja(…)` (colas de respuestas, registro de peticiones), y ayudantes `pedidoCocina()`, `pedidoCaja()`; `hubSimulado.ts` con `simularHub(page, slug, sucursal) → { emitir(pedidoId, tipo), cortar(), restaurar() }` (negociación por `page.route` y servidor por `page.routeWebSocket`, protocolo JSON con separador `\x1e`).

- [ ] **Paso 1: Pruebas Playwright que fallan** (`e2e/tableroCocina.spec.ts`), luego commit de las pruebas solas:
  - `"017/RF-04: la vista Cocina muestra cada pedido con número, hora, canal, minutos, estado, líneas y opciones"`;
  - `"017/RF-04: sin pedidos muestra No hay pedidos por preparar"`;
  - `"017/RF-09: Iniciar preparación pasa la tarjeta a En preparación y Lista la saca de la vista"`;
  - `"017/RF-09: un error del servidor se muestra en la tarjeta y recarga el tablero"` (400 `El pedido no se puede pasar de …`);
  - `"017/RF-05: con varias sucursales muestra el selector y recuerda la elegida; con una, entra directo"`;
  - `"017/RF-21: un aviso nuevo hace aparecer el pedido sin recargar"`;
  - `"017/RF-21: al cortar la conexión muestra el aviso y al restaurarla recarga la lista"` (Foco 4);
  - `"017/RF-22: Activar sonido cambia a Silenciar y se recuerda al recargar"`;
  - `"017/RF-23: el inicio muestra Cocina al cocinero y no al cajero"`;
  - `"017/RNF-04: a 768 px las tarjetas y los botones caben sin desplazamiento horizontal y miden al menos 44 px"`.
- [ ] **Paso 2:** Vitest de `TarjetaCocina` (textos exactos, `hace {n} min` con reloj simulado, hora en la zona recibida) y de `SelectorSucursalTablero`.
- [ ] **Paso 3 (Ralph Loop):** implementar hasta que las pruebas pasen sin tocar las de Playwright; reloj de 30 s para refrescar los minutos; al recibir `nuevo` con sonido activado, `sonar()`.
- [ ] **Paso 4:** `npx playwright test e2e/tableroCocina.spec.ts`, `npx vitest run` y `npx tsc -b` en verde.
- [ ] **Paso 5:** `git commit -m "feat(017): pantalla de Cocina del tablero (T-08)"`.

### T-09 [RF-12, RF-16, RF-17, RF-21, RF-22, RF-23]: Pantalla de Caja
UI: sí

Cubre también: RNF-04.

**Archivos:**
- Crear: `apps/web/src/tablero/TableroCajaPagina.tsx`, `PedidoCaja.tsx`, `DialogoCobro.tsx` y sus `.module.css` y `.test.tsx`; `apps/web/e2e/tableroCaja.spec.ts`
- Modificar: `apps/web/src/App.tsx` (ruta `tablero/caja`), `InicioRestaurante.tsx` (enlace `Caja` para `cajero`, `administrador_sucursal`, `administrador_general`), `docs/context/architecture-map.md`

**Interfaces:**
- Consume T-06, T-07, T-08 (`SelectorSucursalTablero`, `BarraTablero`, `apiSimuladaTablero`, `hubSimulado`).

- [ ] **Paso 1: Pruebas Playwright que fallan** (`e2e/tableroCaja.spec.ts`), luego commit de las pruebas solas:
  - `"017/RF-12: la vista Caja muestra número, hora, canal, cliente, teléfono, total, estado y Por cobrar/Pagado"`;
  - `"017/RF-12: sin pedidos muestra No hay pedidos activos"`;
  - `"017/RF-16: Pagado pide confirmación; Cancelar no envía nada y Sí, cobrado marca Pagado y quita el botón"`;
  - `"017/RF-17: Entregada está deshabilitado con Cobra antes de entregar en un pedido lista sin cobrar"`;
  - `"017/RF-17: en un pedido lista y pagado Entregada lo saca de la vista"`;
  - `"017/RF-17: un error del servidor se muestra en el pedido y recarga el tablero"`;
  - `"017/RF-21: un aviso actualizado refleja el nuevo estado sin recargar"`;
  - `"017/RF-22: con el sonido activado un aviso nuevo reproduce la alerta"` (se espía el `AudioContext` con `page.addInitScript`);
  - `"017/RF-23: el inicio muestra Caja al cajero y no al cocinero; el administrador ve las dos"`;
  - `"017/RNF-04: a 768 px la vista Caja cabe sin desplazamiento horizontal"`.
- [ ] **Paso 2:** Vitest de `PedidoCaja` (marcas y botones por estado y pago) y de `DialogoCobro` (texto con número y total).
- [ ] **Paso 3 (Ralph Loop):** implementar hasta que las pruebas pasen sin tocar las de Playwright.
- [ ] **Paso 4:** `npx playwright test e2e/tableroCaja.spec.ts e2e/tableroCocina.spec.ts`, `npx vitest run` y `npx tsc -b` en verde.
- [ ] **Paso 5:** `git commit -m "feat(017): pantalla de Caja del tablero (T-09)"`.

### T-10 [RF-18, RF-21]: Flujo completo con el sistema real

Cubre también: RNF-01.

**Archivos:**
- Crear: `apps/web/e2e-stack/tablero.spec.ts`
- Modificar: `apps/web/e2e-stack/arranquePedido.ts` (ayudante para confirmar con `codigoPrueba` si no existe ya), `docs/ONBOARDING.md` (cómo probar el tablero en local)

**Interfaces:**
- Consume todo lo anterior y los ayudantes de 015/016 (`crearRestauranteConSucursalAbierta`, `enviarPedido`).

- [ ] **Paso 1: Prueba que falla** (`e2e-stack/tablero.spec.ts`, sistema real con `WHATSAPP_MODO_PRUEBAS=true`):
  - `"017/RF-18: un pedido confirmado aparece en Cocina abierta sin recargar en menos de 2 s, pasa por preparación y lista, y en Caja se cobra y se entrega"` (admin general en dos páginas, Cocina y Caja; cliente en una tercera; comprobar que el pedido aparece en Cocina antes de 2 s tras confirmar, RNF-01, y que Caja refleja "Lista para entregar" sin recargar, RF-21).
- [ ] **Paso 2:** con el stack local (dockerd, `pg-e2e`, API con `WHATSAPP_MODO_PRUEBAS=true`, Vite) `npx playwright test -c playwright.stack.config.ts e2e-stack/tablero.spec.ts` → FAIL antes de completar el ayudante, PASS después.
- [ ] **Paso 3:** suite completa `e2e-stack` en verde.
- [ ] **Paso 4:** `git commit -m "test(017): flujo completo del tablero con el sistema real (T-10)"`.
