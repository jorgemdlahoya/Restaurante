---
feature: 030-prn-04-reimpresion-de-tickets
estado: borrador
---
# Tareas: PRN-04: reimpresión de tickets

> **Para quien ejecute:** usa `superpowers:subagent-driven-development` (lo decide `/implementar`). Los pasos usan
> casillas `- [ ]`.

**Objetivo:** que Caja y Cocina puedan reimprimir el ticket de un pedido del tablero; la reimpresión es un trabajo de
impresión nuevo, marcado, con la leyenda «REIMPRESIÓN» en el papel y registro de quién la pidió.

**Arquitectura:** `TrabajoImpresion` (021) gana `EsReimpresion` y `SolicitadoPorUsuarioId`. Un comando
`ReimprimirTicketCommand` (CQRS, Application) aplica las reglas y crea el trabajo. Un endpoint nuevo del
`TableroController` lo expone. El `GeneradorTicket` (022) añade la leyenda al reclamar. Dos índices únicos parciales en
PostgreSQL garantizan un original y un trabajo esperando por pedido y estación. El tablero web añade el botón
«Reimprimir»; la app Android no cambia.

**Stack:** .NET 10 / ASP.NET Core, EF Core + PostgreSQL (Npgsql), MediatR, FluentValidation, xUnit; React + TypeScript
+ Vite, TanStack Query, Vitest + Testing Library, Playwright. Sin dependencias nuevas.

**Spec:** `specs/030-prn-04-reimpresion-de-tickets/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Constitución: TDD (Art. 2), Clean Architecture y API delgada (Art. 6, 7), repositorios como interfaces de
  Application (Art. 10.2), errores por el filtro global como `ProblemDetails` (Art. 11), aislamiento por restaurante y
  sucursal (Art. 12), y documentación `.http` y glosarios en la misma tarea (Art. 5).
- Tests .NET: `[Fact(DisplayName = "030/RF-NN: …")]`; los de PostgreSQL llevan `[Trait("Category", "Integracion")]`
  (corren en la suite completa, no en `completar-tarea`). Tests web: `it("030/RF-NN: …")` y
  `test("030/RF-NN: …")`.
- Ruta: `POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/reimpresion`, cuerpo `{ "estacion": "Mostrador" |
  "Cocina" }`; respuesta 200 `ReimpresionDto { trabajoId, pedidoId, estacion }`.
- Roles del endpoint: `AdministradorGeneral`, `AdministradorSucursal`, `Cajero`, `Cocinero`; `Cocinero` sólo `Cocina`.
- Estados reimprimibles: `Confirmada`, `EnPreparacion`, `ListaParaEntrega`.
- Textos exactos (`{estación}` = «Mostrador» o «Cocina»):
  - «Este pedido ya no se puede reimprimir» (400);
  - «Ya hay un ticket de {estación} esperando impresión» (409);
  - «El ticket de {estación} falló: reintenta desde el teléfono de impresión» (409);
  - «No hay una impresora activa para {estación} en esta sucursal» (409);
  - web: «Reimprimir», «¿Qué ticket reimprimir?», «Mostrador», «Cocina», «Cancelar», «Reimpresión enviada a
    {estación}», y el genérico «No se pudo reimprimir el ticket.».
- Leyenda del ticket: «REIMPRESIÓN dd/MM/yyyy HH:mm», centrada, justo después de «MOSTRADOR»/«COCINA», con `CreadoEn`
  del trabajo en `sucursal.ZonaHoraria`.
- Índices: `ix_trabajos_impresion_pedido_estacion` único `WHERE es_reimpresion = false` (mismo nombre que hoy);
  `ix_trabajos_impresion_pedido_estacion_esperando` único sobre `(pedido_id, estacion)` `WHERE estado IN
  ('Pendiente','Enviado','Fallido')`.
- Log de RF-20: sólo `PedidoId`, `Estacion` y `UsuarioId`, nunca nombre ni teléfono del cliente (RNF-05).
- Comandos: `dotnet test apps/api --filter "Category!=Integracion"`; web `cd apps/web && npx vitest run` y
  `npx playwright test`; migración `dotnet ef migrations add ReimpresionTickets -p apps/api/src/Restaurante.Infrastructure
  -s apps/api/src/Restaurante.WebApi -o Persistencia/Migraciones` (herramienta local en `.config/dotnet-tools.json`).

## Enfoque de revisión

Casos que el spec implica sin nombrarlos; cada uno tiene su prueba en la tarea indicada:

1. Con el original ya `Impreso` y una reimpresión también `Impreso`, se puede pedir una tercera copia: sólo bloquea un
   trabajo esperando (T-01, T-04).
2. Un trabajo `Enviado` con el reclamo **vencido** sigue contando como esperando y bloquea con el 409 de RF-05 (T-01,
   T-04).
3. Un pedido cancelado deja su original `Pendiente` hasta que un teléfono lo descarta; como no es reimprimible, responde
   400 antes de mirar los trabajos (T-04).
4. La leyenda con la hora de creación de la reimpresión, no la del pedido, en una sucursal con zona horaria distinta de
   UTC y cerca de medianoche (T-03).
5. El aviso de éxito o error de un pedido no se queda pegado en otro pedido del mismo tablero (T-06, T-07).

---

### T-01 [RF-01, RF-05, RF-06, RF-10, RF-20]: Trabajo de impresión de reimpresión (dominio)

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/Impresion/TrabajoImpresion.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Impresion/TrabajoImpresionTests.cs`
- Modificar: `docs/GLOSSARY.md` (sección «Trabajo de impresión / Reclamo»: reimpresión, `EsReimpresion`,
  `SolicitadoPorUsuarioId`, `EstaEsperando`)

**Interfaces:**
- Produce:
  - `bool EsReimpresion { get; private set; }` y `Guid? SolicitadoPorUsuarioId { get; private set; }`;
  - `static TrabajoImpresion CrearReimpresion(Pedido pedido, EstacionImpresion estacion, Guid usuarioId,
    DateTimeOffset ahora)`;
  - `bool EstaEsperando()`.

- [ ] **Paso 1: tests rojos** en `TrabajoImpresionTests`:
  - `030/RF-01: CrearReimpresion deja el trabajo Pendiente, de ese pedido y estación, con Intentos 0` (comprueba
    `PedidoId`, `NumeroOrden`, `RestauranteId`, `SucursalId`, `Estacion`, `Estado == Pendiente`, `CreadoEn == ahora`).
  - `030/RF-20: CrearReimpresion marca EsReimpresion y guarda SolicitadoPorUsuarioId; Crear deja false y null`.
  - `030/RF-01: CrearReimpresion rechaza Ninguna y estaciones combinadas` (`Assert.Throws<ArgumentOutOfRangeException>`
    con `EstacionImpresion.Ninguna` y `Mostrador | Cocina`).
  - `030/RF-05: EstaEsperando es cierto en Pendiente y en Enviado con el reclamo vigente y vencido` (reclamar y evaluar
    con `ahora` y `ahora + VigenciaReclamo + 1 s`; `EstaEsperando` no depende del reloj).
  - `030/RF-06: EstaEsperando es falso en Fallido, Impreso y Descartado`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~030/"` → FAIL (no compila).
- [ ] **Paso 3: implementar** en `TrabajoImpresion.cs`. `CrearReimpresion` reutiliza el constructor privado y fija los
  dos campos. `EstaEsperando()` es `Estado is Pendiente or Enviado`. La rama `Fallido` la distingue quien llama, por su
  `Estado`.
- [ ] **Paso 4:** el mismo comando → PASS, y `dotnet test apps/api --filter "Category!=Integracion"` sin regresiones.
- [ ] **Paso 5:** actualizar `docs/GLOSSARY.md`; commit `feat(030): trabajo de impresión de reimpresión`.

### T-02 [RF-09, RF-10]: Persistencia: columnas, índices parciales y consulta por pedido

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Infrastructure/Persistencia/TrabajoImpresionConfiguration.cs`
- Crear: migración `ReimpresionTickets` en `apps/api/src/Restaurante.Infrastructure/Persistencia/Migraciones/` (y
  snapshot)
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/ITrabajoImpresionRepository.cs`,
  `apps/api/src/Restaurante.Infrastructure/Persistencia/TrabajoImpresionRepository.cs`
- Crear: `apps/api/src/Restaurante.Application/Comun/Excepciones/TrabajoEsperandoException.cs`
- Modificar dobles: `apps/api/tests/Restaurante.Application.Tests/Dobles/TrabajosImpresionEnMemoria.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/ImpresionEnMemoria.cs`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Impresion/ColaImpresionPersistenciaTests.cs`
- Modificar: `docs/GLOSSARY.md` (`TrabajoEsperandoException`, índices)

**Interfaces:**
- Consume: T-01.
- Produce:
  - `Task<IReadOnlyList<TrabajoImpresion>> ListarPorPedidoAsync(Guid pedidoId, EstacionImpresion estacion,
    CancellationToken ct)`: sucursal del contexto, con seguimiento;
  - `GuardarCambiosAsync` lanza `TrabajoEsperandoException` ante la violación de
    `ix_trabajos_impresion_pedido_estacion_esperando`;
  - constante `TrabajoImpresionConfiguration.IndicePedidoEstacionEsperando`.
  - Los dobles en memoria implementan `ListarPorPedidoAsync`, y `TrabajosImpresionEnMemoria` acepta un indicador para
    simular el choque (`ChocarAlGuardar = true` → lanza `TrabajoEsperandoException` una vez).

- [ ] **Paso 1: tests rojos de integración** (`[Trait("Category", "Integracion")]`, con el `PostgresFixture`
  existente):
  - Ajustar el actual `021/RF-12` para que el segundo trabajo sea un **original** (`Crear`) y siga fallando.
  - `030/RF-10: con el original Impreso, una reimpresión del mismo pedido y estación se guarda`.
  - `030/RF-10: dos originales del mismo pedido y estación violan ix_trabajos_impresion_pedido_estacion aunque el
    primero esté Impreso`.
  - `030/RF-09: con el original Pendiente, una reimpresión del mismo pedido y estación lanza TrabajoEsperandoException`.
  - `030/RF-09: con el original Fallido, una reimpresión lanza TrabajoEsperandoException; con Descartado se guarda`.
  - `030/RF-10: es_reimpresion y solicitado_por_usuario_id se leen tal como se guardaron`.
  - `030/RF-10: ListarPorPedidoAsync devuelve sólo los trabajos de ese pedido y estación de la sucursal del contexto`
    (otra sucursal y otro restaurante no aparecen).
- [ ] **Paso 2:** sin PostgreSQL local, comprobar que compila
  (`dotnet build apps/api/tests/Restaurante.Infrastructure.Tests`). Con PostgreSQL disponible:
  `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "Category=Integracion&DisplayName~030/"` → FAIL.
- [ ] **Paso 3: implementar**:
  - columnas `es_reimpresion` (`HasDefaultValue(false)`) y `solicitado_por_usuario_id`;
  - `HasFilter("es_reimpresion = false")` en el índice existente;
  - índice nuevo con `HasFilter("estado IN ('Pendiente', 'Enviado', 'Fallido')")`;
  - generar la migración y revisar que sólo hace eso;
  - `ListarPorPedidoAsync`;
  - la traducción de la violación por `ConstraintName`, como hace `VerificacionPedidoRepository`;
  - los dobles.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category!=Integracion"` → PASS (y la integración con PostgreSQL, si lo
  hay).
- [ ] **Paso 5:** glosario; commit `feat(030): índices parciales y consulta de trabajos por pedido`.

### T-03 [RF-18, RF-19]: Leyenda REIMPRESIÓN en el ticket

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/Impresion/Tickets/GeneradorTicket.cs`,
  `apps/api/src/Restaurante.Application/Features/Impresion/ReclamarTrabajoCommand.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/Tickets/GeneradorTicketTests.cs`,
  `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/ColaImpresionTests.cs`

**Interfaces:**
- Consume: T-01 (`EsReimpresion`, `CreadoEn`).
- Produce: `GeneradorTicket.Armar(Pedido pedido, DatosTicketSucursal sucursal, EstacionImpresion estacion, AnchoPapel
  ancho, DateTimeOffset? reimpresionEn = null)`.

- [ ] **Paso 1: tests rojos**:
  - `030/RF-18: con reimpresionEn la línea REIMPRESIÓN 22/12/2026 19:50 va centrada justo después de COCINA` (58 mm;
    zona `America/Mexico_City`, `reimpresionEn = 2026-12-23T01:50:00Z`; comprueba índice del renglón, texto exacto y
    `AlineacionRenglon.Centro`).
  - `030/RF-18: la misma línea en Mostrador de 80 mm, justo después de MOSTRADOR`.
  - `030/RF-18: la hora es la de la reimpresión, no la del pedido` (pedido del día anterior).
  - `030/RF-19: sin reimpresionEn los renglones son idénticos a los de hoy` (compara con `Armar` sin el parámetro).
  - En `ColaImpresionTests`:
    - `030/RF-18: reclamar un trabajo de reimpresión devuelve un ticket que contiene REIMPRESI`;
    - `030/RF-19: reclamar el original no la contiene`.

    Buscar los bytes ASCII de «REIMPRESI», porque «Ó» es un byte CP858.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~030/"` → FAIL.
- [ ] **Paso 3: implementar**:
  - renglón `new RenglonTicket("REIMPRESIÓN " + local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
    AlineacionRenglon.Centro)`, insertado después del de la estación;
  - convertir a la zona igual que `CanalYFecha`;
  - `ReclamarTrabajoHandler` pasa `trabajo.EsReimpresion ? trabajo.CreadoEn : null`.
- [ ] **Paso 4:** el mismo comando → PASS; suite `Category!=Integracion` sin regresiones.
- [ ] **Paso 5:** commit `feat(030): leyenda REIMPRESIÓN en el ticket`.

### T-04 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-06, RF-07, RF-08, RF-09, RF-15, RF-16, RF-20]: Comando de reimpresión

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Features/Tablero/Reimpresion/`:
  - `ReimprimirTicketCommand.cs`
  - `ReimprimirTicketValidator.cs`
  - `ReimprimirTicketHandler.cs`
  - `ReimpresionDto.cs`
  - `MensajesReimpresion.cs`
- Crear: `apps/api/src/Restaurante.Application/Comun/Excepciones/ReimpresionNoPermitidaException.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Tablero/ReimprimirTicketTests.cs`
- Modificar: `docs/GLOSSARY.md` (comando, DTO, mensajes, excepción)

**Interfaces:**
- Consume:
  - de T-01, `CrearReimpresion` y `EstaEsperando`;
  - de T-02, `ListarPorPedidoAsync` y `TrabajoEsperandoException`;
  - además `IPedidoRepository.ObtenerPorIdAsync`, `IDispositivoImpresionRepository.EstacionesAtendidasAsync`,
    `IUsuarioActual`, `IReloj`, `INotificadorImpresion.NuevoPedidoGuardadoAsync` e `ILogger<ReimprimirTicketHandler>`.
- Produce:
  - `record ReimprimirTicketCommand(Guid PedidoId, EstacionImpresion? Estacion) : IRequest<ReimpresionDto>`;
  - `record ReimpresionDto(Guid TrabajoId, Guid PedidoId, string Estacion)`;
  - `MensajesReimpresion.NoReimprimible`, `Esperando(EstacionImpresion)`, `Fallido(EstacionImpresion)` y
    `SinImpresora(EstacionImpresion)`;
  - `ReimpresionNoPermitidaException(string mensaje)`.

- [ ] **Paso 1: tests rojos** con los dobles de `Restaurante.Application.Tests/Dobles`. Salvo el caso de éxito, cada
  uno afirma también que no se agregó trabajo y que el notificador no recibió nada.
  - `030/RF-01: en Confirmada, EnPreparacion y ListaParaEntrega crea un trabajo de reimpresión Pendiente y devuelve su
    id, el pedido y la estación` (`[Theory]`).
  - `030/RF-02: un pedido que no está en el contexto lanza NoEncontradoException`.
  - `030/RF-03: en PendienteConfirmacion, Entregada, Expirada y Cancelada lanza ReimpresionNoPermitidaException con
    «Este pedido ya no se puede reimprimir»`. Incluye un `Cancelada` con su original `Pendiente` (Enfoque de revisión
    3).
  - `030/RF-04: el validador rechaza Estacion nula, Ninguna y Mostrador|Cocina en el campo Estacion`.
  - `030/RF-05: con un trabajo Pendiente o Enviado (también con el reclamo vencido) lanza ConflictoException con «Ya hay
    un ticket de Cocina esperando impresión»`.
  - `030/RF-05: con el original y una reimpresión ya Impreso crea otra reimpresión` (Enfoque de revisión 1).
  - `030/RF-06: con un trabajo Fallido lanza ConflictoException con «El ticket de Mostrador falló: reintenta desde el
    teléfono de impresión»`.
  - `030/RF-07: sin impresora activa para la estación lanza ConflictoException con «No hay una impresora activa para
    Cocina en esta sucursal», aunque además haya un trabajo esperando`.
  - `030/RF-08: tras crear, avisa a los teléfonos con el restaurante, la sucursal y el pedido; si el aviso falla
    devuelve igual el DTO`.
  - `030/RF-09: si el guardado lanza TrabajoEsperandoException responde ConflictoException con el texto de RF-05`.
  - `030/RF-15: un Cocinero reimprime Cocina`.
  - `030/RF-16: un Cocinero que pide Mostrador lanza ProhibidoException antes de leer los trabajos`.
  - `030/RF-20: el trabajo guarda SolicitadoPorUsuarioId del usuario actual y el log «Reimpresión solicitada» lleva
    PedidoId, Estacion y UsuarioId, sin el nombre ni el teléfono del cliente`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~030/RF-0|DisplayName~030/RF-1|DisplayName~030/RF-20"` → FAIL.
- [ ] **Paso 3: implementar** el handler en el orden del diseño:
  1. pedido;
  2. rol;
  3. estado;
  4. impresora;
  5. `Fallido`, y luego esperando;
  6. crear y guardar;
  7. log y aviso.

  El estado del pedido se comprueba con la constante `EstadosReimprimibles`. El aviso, como en
  `AvisosPedidoConfirmado`: en un `try`, sin propagar, porque el notificador ya no lanza. Registrar
  `ReimprimirTicketValidator` por el escaneo de FluentValidation existente.
- [ ] **Paso 4:** el mismo comando → PASS; `dotnet test apps/api --filter "Category!=Integracion"` sin regresiones
  (incluye las pruebas de arquitectura).
- [ ] **Paso 5:** glosario; commit `feat(030): comando de reimpresión de tickets`.

### T-05 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-07, RF-15, RF-16]: Endpoint del tablero

**Archivos:**
- Modificar: `apps/api/src/Restaurante.WebApi/Controllers/TableroController.cs` (acción `Reimpresion` y
  `ReimpresionPeticion`)
- Modificar: el filtro global de excepciones de `apps/api/src/Restaurante.WebApi/Filtros/` (mapea
  `ReimpresionNoPermitidaException` → 400 «Solicitud inválida»)
- Test: `apps/api/tests/Restaurante.WebApi.Tests/Tablero/ReimpresionTableroTests.cs`
- Modificar: `docs/context/http/tablero.http` (petición de reimpresión), `docs/context/glossary.md` («reimpresión»),
  `docs/context/architecture-map.md` (el tablero crea trabajos de impresión), `docs/GLOSSARY.md`
  (`ReimpresionPeticion`)

**Interfaces:**
- Consume: T-04.
- Produce: `POST …/tablero/pedidos/{id:guid}/reimpresion`, `RequiereRol(AdministradorGeneral, AdministradorSucursal,
  Cajero, Cocinero)`; `ReimpresionPeticion { string? Estacion }` con `EstacionComoEnum()` (`null` si falta; un valor
  fuera de `Mostrador`/`Cocina` → `(EstacionImpresion)(-1)`, para que el validador responda 400 en `estacion`).

- [ ] **Paso 1: tests rojos**, con `FabricaApi` y el patrón de `CancelacionTableroTests`:
  - `030/RF-01: un cajero reimprime Cocina de un pedido EnPreparacion → 200 con trabajoId, pedidoId y estacion «Cocina», y el trabajo queda en el almacén de impresión marcado como reimpresión`.
  - `030/RF-15: un cocinero reimprime Cocina → 200`.
  - `030/RF-16: un cocinero pide Mostrador → 403 y no se crea trabajo`.
  - `030/RF-02: un pedido de la sucursal norte pedido desde centro → 404; un pedido de otro restaurante → 404`
    (RNF-01).
  - `030/RF-03: un pedido Entregada → 400 con detail «Este pedido ya no se puede reimprimir»`.
  - `030/RF-04: sin estacion y con estacion «Barra» → 400 ValidationProblemDetails con el campo estacion`.
  - `030/RF-05: con un trabajo Pendiente del pedido y la estación → 409 con el detail exacto`.
  - `030/RF-07: sin impresora que atienda Cocina → 409 con el detail exacto`.
  - `030/RF-01: un rol sin acceso (AdministradorPlataforma) → 403; sin token → 401`.
  - `030/RF-01: el trabajo creado aparece en GET …/impresion/trabajos del teléfono con el formato de siempre` (RNF-04).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~030/"` → FAIL.
- [ ] **Paso 3: implementar**:
  - la acción, con `ProducesResponseType` 200 (`ReimpresionDto`), 400 (`ValidationProblemDetails` y `ProblemDetails`),
    401, 403, 404 y 409 (RNF-02);
  - el mapeo del filtro;
  - el `.http` con un placeholder de token;
  - los glosarios y el mapa de arquitectura.
- [ ] **Paso 4:** el mismo comando → PASS; `dotnet test apps/api --filter "Category!=Integracion"` sin regresiones.
- [ ] **Paso 5:** commit `feat(030): endpoint de reimpresión en el tablero`.

### T-06 [RF-11, RF-12, RF-13, RF-14]: Reimprimir desde Caja
UI: sí

**Archivos:**
- Modificar: `apps/web/src/tablero/apiTablero.ts`, `apps/web/src/tablero/presentacion.ts`,
  `apps/web/src/tablero/PedidoCaja.tsx`, `apps/web/src/tablero/TableroCajaPagina.tsx`
- Crear: `apps/web/src/tablero/DialogoReimpresion.tsx`, `apps/web/src/tablero/DialogoReimpresion.module.css`
- Test:
  - `apps/web/src/tablero/DialogoReimpresion.test.tsx`
  - `apps/web/src/tablero/PedidoCaja.test.tsx`
  - `apps/web/src/tablero/apiTablero.test.ts`
  - `apps/web/src/tablero/TableroCajaPagina.test.tsx`
- Playwright: crear `apps/web/e2e/reimpresion.spec.ts`; modificar `apps/web/e2e/apiSimuladaTablero.ts`

**Interfaces:**
- Consume: el endpoint de T-05.
- Produce:
  - `type EstacionReimpresion = 'Mostrador' | 'Cocina'`;
  - `type ReimpresionTablero = { trabajoId: string; pedidoId: string; estacion: EstacionReimpresion }`;
  - `reimprimir(token, slug, sucursal, id, estacion): Promise<ReimpresionTablero>`;
  - `mensajeDeReimpresion(error: unknown): string` en `presentacion.ts`: como `mensajeDeAccion`, pero con el genérico
    «No se pudo reimprimir el ticket.»;
  - props nuevas de `PedidoCaja`: `onReimprimir: (estacion: EstacionReimpresion) => void` y `aviso?: string`.
    `ocupado` y `error` ya existen;
  - en `apiSimuladaTablero`, la acción `reimpresion` entra en la expresión regular de `POST pedidos/{id}/…`. Registra
    el cuerpo y responde 200 `{ trabajoId, pedidoId, estacion }`, salvo que haya un error en cola en
    `opciones.acciones`.

- [ ] **Paso 1: tests rojos Vitest**:
  - `030/RF-11: DialogoReimpresion muestra «¿Qué ticket reimprimir?» con Mostrador, Cocina y Cancelar; cada estación
    llama a onElegir con su valor y Cancelar llama a onCerrar sin onElegir`.
  - `030/RF-11: Reimprimir en PedidoCaja abre el diálogo y elegir Cocina llama a onReimprimir('Cocina')`.
  - `030/RF-12: con aviso, PedidoCaja muestra «Reimpresión enviada a Cocina» con role="status"`.
  - `030/RF-13: TableroCajaPagina muestra el detail del 409 en ese pedido y el genérico ante un error de red`.
  - `030/RF-14: con ocupado, Reimprimir está desactivado`.
  - `030/RF-12: el aviso y el error de un pedido no aparecen en otro pedido del tablero` (Enfoque de revisión 5).
  - `apiTablero`: `030/RF-11: reimprimir hace POST a …/tablero/pedidos/{id}/reimpresion con { estacion }`.
- [ ] **Paso 2: tests rojos Playwright** en `e2e/reimpresion.spec.ts`:
  - `030/RF-11: Caja abre ¿Qué ticket reimprimir?, elige Cocina, envía { estacion: 'Cocina' } y ve Reimpresión enviada
    a Cocina`.
  - `030/RF-11: Cancelar cierra la pregunta sin enviar nada`.
  - `030/RF-13: con un 409 en cola, Caja ve «Ya hay un ticket de Cocina esperando impresión» en ese pedido`.

  Comprobar que fallan (`npx playwright test e2e/reimpresion.spec.ts`) y hacer commit de las pruebas solas.
- [ ] **Paso 3: implementar** (fase verde con Ralph Loop, según `/implementar`):
  - el diálogo, siguiendo `DialogoCancelacion`;
  - el botón «Reimprimir» en todos los pedidos de Caja;
  - una mutación `reimpresion` en `TableroCajaPagina`, con el estado por pedido `{ id, aviso }` / `{ id, mensaje }`
    limpiado al empezar otra acción. No invalida el tablero.
- [ ] **Paso 4:** `cd apps/web && npx vitest run && npx playwright test` → PASS.
- [ ] **Paso 5:** commit `feat(030): reimprimir desde el tablero de Caja`.

### T-07 [RF-12, RF-13, RF-14, RF-17]: Reimprimir desde Cocina
UI: sí

**Archivos:**
- Modificar: `apps/web/src/tablero/TarjetaCocina.tsx`, `apps/web/src/tablero/TableroCocinaPagina.tsx`
- Test: `apps/web/src/tablero/TarjetaCocina.test.tsx` y una prueba de página nueva junto a ella si no existe
  (`TableroCocinaPagina.test.tsx`)
- Playwright: `apps/web/e2e/reimpresion.spec.ts`

**Interfaces:**
- Consume: de T-06, `reimprimir`, `mensajeDeReimpresion` y el simulador.
- Produce: props nuevas de `TarjetaCocina`: `onReimprimir: () => void` y `aviso?: string`.

- [ ] **Paso 1: tests rojos Vitest**:
  - `030/RF-17: Reimprimir en TarjetaCocina llama a onReimprimir sin mostrar ninguna pregunta`.
  - `030/RF-17: TableroCocinaPagina envía estacion «Cocina» y muestra «Reimpresión enviada a Cocina»`.
  - `030/RF-13: un 409 muestra su detail en esa tarjeta`.
  - `030/RF-14: mientras está en curso, Reimprimir está desactivado en esa tarjeta`.
- [ ] **Paso 2: test rojo Playwright** `030/RF-17: Cocina reimprime con un toque y ve Reimpresión enviada a Cocina`
  (comprueba que el cuerpo enviado es `{ estacion: 'Cocina' }` y que no aparece «¿Qué ticket reimprimir?»). Comprobar
  que falla y hacer commit de la prueba sola.
- [ ] **Paso 3: implementar** con Ralph Loop: el botón «Reimprimir» en cada tarjeta y una mutación en la página, con el
  mismo manejo por pedido que Caja.
- [ ] **Paso 4:** `cd apps/web && npx vitest run && npx playwright test` → PASS.
- [ ] **Paso 5:** commit `feat(030): reimprimir desde el tablero de Cocina`.

### T-08 [RF-01, RF-18]: Flujo real en la suite completa

**Archivos:**
- Crear: `apps/web/e2e-stack/reimpresion.spec.ts`

**Interfaces:**
- Consume:
  - de `e2e-stack/arranquePedido.ts`, `crearRestauranteConSucursalAbierta`, `crearCategoria`, `crearPlatillo`,
    `enviarPedido` y `confirmarPedidoConCodigo`;
  - el patrón del teléfono simulado de `e2e-stack/ticket.spec.ts` (alta de una impresora de 58 mm con Cocina y
    `request` con `X-Codigo-Dispositivo`);
  - el endpoint de T-05 y la UI de T-06.

- [ ] **Paso 1: escribir la prueba** `030/RF-18: tras imprimir el original, Caja reimprime Cocina y el teléfono reclama
  un ticket que contiene REIMPRESI`. El flujo:
  1. pedido confirmado;
  2. el teléfono reclama el original de Cocina e informa `impreso: true`;
  3. en el navegador, el cajero abre el tablero de Caja, pulsa «Reimprimir» → «Cocina» y ve «Reimpresión enviada a
     Cocina»;
  4. el teléfono lista un trabajo nuevo del mismo `pedidoId` y `estacion` «Cocina»;
  5. el ticket decodificado contiene «REIMPRESI» y el número de orden.

  Añadir `030/RF-05: pedir otra reimpresión de Cocina antes de reclamarla muestra «Ya hay un ticket de Cocina esperando
  impresión»`.
- [ ] **Paso 2:** comprobar que compila (`cd apps/web && npx tsc --noEmit`, igual que el script `build` del
  proyecto). Se ejecuta en la última `/aceptar` con el sistema levantado (`docker compose up`) y
  `E2E_API_URL`.
- [ ] **Paso 3:** commit `test(030): reimpresión en la suite completa`.
