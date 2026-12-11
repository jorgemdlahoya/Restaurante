---
feature: 021-ht-prn-cola-de-impresion-y-registro-de-d
estado: borrador
---
# Tareas: HT-PRN: Cola de impresión y registro de dispositivos

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** registrar las impresoras (teléfonos) de cada sucursal con un código de vinculación propio y crear, al
confirmar cada pedido, trabajos de impresión por estación que el teléfono consulta, reclama de forma atómica y
confirma, con un aviso en tiempo real.

**Arquitectura:**
- Domain (`Impresion/`, nuevo): `DispositivoImpresion`, `TrabajoImpresion`, enums y dos excepciones de conflicto.
- Infrastructure: dos configuraciones EF, migración `AgregarColaImpresion`, dos repositorios,
  `GeneradorCodigoVinculacion`.
- Application: `Features/Impresoras/` (backoffice), `Features/Impresion/` (teléfono), `CreadorTrabajosImpresion`,
  cambio en `ConfirmarPedidoWebHandler`.
- WebApi: `ImpresorasController`, esquema de autenticación `Dispositivo`, `ImpresionController`, `ImpresionHub`,
  `NotificadorImpresionSignalR`.
- Web: `apps/web/src/impresoras/` (`ImpresorasPagina`, `api.ts`) y enlace en `InicioRestaurante`.

**Stack:** .NET 10, MediatR, FluentValidation, EF Core + Npgsql (`xmin`), SignalR, xUnit, Testcontainers; React +
TypeScript + Vite, TanStack Query, Vitest + Testing Library, Playwright 1.49. Sin dependencias nuevas.

**Spec:** `specs/021-ht-prn-cola-de-impresion-y-registro-de-d/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Patrones de referencia:
- Sucursal y borrado lógico: `IEntidadDeSucursal`, `IEliminable` (`EliminadaEn`), `FiltrosGlobales`.
- Concurrencia: `PedidoConfiguration` (`builder.Property<uint>("xmin").IsRowVersion()`),
  `ConflictoConcurrenciaException`.
- Backoffice por sucursal: `DisponibilidadController`, `[RequiereRol]`, `DisponibilidadPagina` (selector de
  sucursal, `MarcoRestaurante`, `RutaProtegida`).
- Tiempo real: `TableroHub` (lee `SucursalFijada` de `Items`), `NotificadorTableroSignalR`, `TableroHubTests`,
  `e2e/hubSimulado.ts`.
- Pruebas de API: `FabricaApi` con almacenes en memoria (`AlmacenPedidos`…), `AfirmacionesHttp`.

## Restricciones globales

- **Nombres de las pruebas:** `021/RF-NN: …` (o `021/RNF-NN: …`) en xUnit (`DisplayName`), Vitest y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir
  archivos con python inline: Write/Edit con rutas absolutas y `git -C`. Migración desde `apps/api`:
  `dotnet tool run dotnet-ef -- migrations add AgregarColaImpresion --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Rutas:** backoffice `api/r/{slug}/s/{sucursal}/impresoras`; teléfono `api/r/{slug}/s/{sucursal}/impresion/trabajos`;
  hub `/api/r/{slug}/s/{sucursal}/impresion/tiempo-real`; página `/r/:slug/impresoras`.
- **Cabecera del teléfono:** `X-Codigo-Dispositivo`. Esquema de autenticación: `Dispositivo`. Evento del hub:
  `NuevoPedidoGuardado` con `{ pedidoId }`; grupo `impresion:{restauranteId}:{sucursalId}`.
- **Código de vinculación:** 32 bytes de `RandomNumberGenerator`, base64url sin relleno (43 caracteres); huella
  SHA-256 en hexadecimal minúsculo (64 caracteres). Nunca en BD ni en logs.
- **Vigencia del reclamo:** `TrabajoImpresion.VigenciaReclamo = TimeSpan.FromMinutes(2)`.
- **Mensajes exactos:**
  - 409 nombre: `Ya existe una impresora con ese nombre en la sucursal.`
  - 409 reclamo: `El trabajo ya lo tomó otro dispositivo.`
  - 409 resultado: `El trabajo no está reclamado por este dispositivo.`
  - 401 teléfono: título `Dispositivo no autorizado`.
  - Aviso del código: `Cópialo ahora en la app de impresión: no se volverá a mostrar.`
  - Confirmaciones: `¿Regenerar el código de {nombre}? El teléfono dejará de imprimir hasta que captures el nuevo.` y
    `¿Dar de baja {nombre}? El teléfono dejará de imprimir.`
- **JSON:** `ImpresoraDto { id, nombre, ancho: 58|80, estaciones: ["Mostrador","Cocina"] }`,
  `ImpresoraConCodigoDto` = lo anterior + `codigoVinculacion`,
  `TrabajoImpresionDto { id, pedidoId, numeroOrden, estacion, estado, intentos }`. Las estaciones salen siempre en el
  orden `Mostrador`, `Cocina`.
- **Registros (Art. 1.5):** sólo ids; nunca el código ni datos del cliente.
- **Art. 5:** OpenAPI de cada endpoint, `docs/context/http/impresion.http`, glosarios (`docs/GLOSSARY.md`,
  `docs/context/glossary.md`: "impresora", "estación", "código de vinculación", "trabajo de impresión", "reclamo") y
  `docs/context/architecture-map.md` en la tarea que cambia cada cosa.
- **Frontend:** sólo variables de tema; pruebas en los proyectos `escritorio` (1440) y `movil` (390).

## Foco de revisión

1. **Dos teléfonos reclaman el mismo trabajo a la vez:** uno 200 y otro 409, nunca dos 200 (T-02 con PostgreSQL,
   T-06 en la API).
2. **El teléfono se apaga tras reclamar:** a los 2 minutos el trabajo vuelve a la lista; si su resultado llega
   después y nadie lo reclamó, se acepta; si otro ya lo reclamó, 409 (T-01, T-06).
3. **El administrador regenera el código o da de baja la impresora mientras el teléfono trabaja:** la siguiente
   petición del teléfono responde 401 (T-04, T-06).
4. **El cliente confirma dos veces (doble envío del código):** un solo juego de trabajos (T-05).
5. **Un código válido de la sucursal A usado contra la ruta de la sucursal B:** 401, sin revelar que el código existe
   (T-06).

---

### T-01 [RF-02, RF-04, RF-05, RF-06, RF-14, RF-15, RF-16, RF-17]: Entidades de impresión en el dominio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Impresion/DispositivoImpresion.cs`, `TrabajoImpresion.cs`,
  `EstacionImpresion.cs`, `AnchoPapel.cs`, `EstadoTrabajoImpresion.cs`, `TrabajoNoDisponibleException.cs`,
  `TrabajoNoReclamadoException.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Impresion/DispositivoImpresionTests.cs`,
  `TrabajoImpresionTests.cs`

**Interfaces:**
- Produce:
  - `[Flags] enum EstacionImpresion { Ninguna = 0, Mostrador = 1, Cocina = 2 }`;
    `enum AnchoPapel { Mm58 = 58, Mm80 = 80 }`; `enum EstadoTrabajoImpresion { Pendiente, Enviado, Impreso, Fallido }`.
  - `DispositivoImpresion : IEntidadDeSucursal, IEliminable` con `Id`, `RestauranteId`, `SucursalId`, `Nombre`,
    `Ancho`, `Estaciones`, `HuellaCodigo`, `CreadoEn`, `EliminadaEn`; `static Crear(Guid restauranteId, Guid
    sucursalId, string nombre, AnchoPapel ancho, EstacionImpresion estaciones, string huella, DateTimeOffset ahora)`,
    `Editar(string nombre, AnchoPapel ancho, EstacionImpresion estaciones)`, `CambiarCodigo(string huella)`,
    `DarDeBaja(DateTimeOffset ahora)`, `bool Atiende(EstacionImpresion estacion)`. Recorta el nombre; lanza
    `ArgumentException` si queda vacío o pasa de 60, o si `estaciones == Ninguna`.
  - `TrabajoImpresion : IEntidadDeSucursal` con `Id`, `RestauranteId`, `SucursalId`, `PedidoId`, `NumeroOrden`,
    `Estacion`, `Estado`, `Intentos`, `DispositivoId?`, `ReclamadoEn?`, `CreadoEn`, `ActualizadoEn`;
    `static readonly TimeSpan VigenciaReclamo`; `static Crear(Pedido pedido, EstacionImpresion estacion,
    DateTimeOffset ahora)`; `bool EstaDisponible(DateTimeOffset ahora)`; `bool Reclamar(Guid dispositivoId,
    DateTimeOffset ahora)` (devuelve `false` si ya era suyo y no cambió); `bool InformarResultado(Guid dispositivoId,
    bool impreso, DateTimeOffset ahora)` (devuelve `false` si repetía el mismo resultado).
  - `TrabajoNoDisponibleException` (mensaje `El trabajo ya lo tomó otro dispositivo.`) y
    `TrabajoNoReclamadoException` (mensaje `El trabajo no está reclamado por este dispositivo.`).

- [ ] **Paso 1: Pruebas que fallan (`DispositivoImpresionTests`):**
  - `021/RF-02: Crear recorta el nombre y guarda ancho, estaciones y huella`;
  - `021/RF-02: Crear rechaza nombre vacío, de más de 60 caracteres o sin estaciones` (teoría);
  - `021/RF-04: Editar cambia nombre, ancho y estaciones y conserva la huella`;
  - `021/RF-05: CambiarCodigo reemplaza la huella`;
  - `021/RF-06: DarDeBaja marca EliminadaEn con la hora dada`.
- [ ] **Paso 2: Pruebas que fallan (`TrabajoImpresionTests`, reloj fijo):**
  - `021/RF-14: un trabajo nuevo está Pendiente, disponible y con 0 intentos`;
  - `021/RF-14: un reclamo de hace 2 minutos sigue vigente y uno de 2 minutos y 1 segundo vence`
    (no disponible / disponible);
  - `021/RF-15: Reclamar un trabajo disponible lo pasa a Enviado con dispositivo, hora e intentos 1`;
  - `021/RF-15: Reclamar de nuevo el mismo dispositivo devuelve false y no suma intentos`;
  - `021/RF-16: Reclamar un trabajo Enviado vigente de otro dispositivo lanza TrabajoNoDisponibleException`;
  - `021/RF-16: Reclamar un trabajo Impreso lanza TrabajoNoDisponibleException`;
  - `021/RF-15: un reclamo vencido lo puede tomar otro dispositivo y suma un intento`;
  - `021/RF-17: InformarResultado impreso pasa a Impreso; no impreso pasa a Fallido, disponible otra vez`;
  - `021/RF-17: repetir el mismo resultado devuelve false sin cambios`;
  - `021/RF-17: InformarResultado de otro dispositivo o sobre un Pendiente lanza TrabajoNoReclamadoException`;
  - `021/RF-17: el resultado de un reclamo vencido que nadie retomó se acepta`.
- [ ] **Paso 3:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~021/"` → FAIL (no compila).
- [ ] **Paso 4: Implementar** los tipos de la lista con las firmas dadas. `Reclamar` se basa en `EstaDisponible`;
  `InformarResultado` sólo exige `Estado == Enviado && DispositivoId == dispositivoId` (no la vigencia); un resultado
  repetido es `Impreso` con `impreso` o `Fallido` sin `impreso`, del mismo dispositivo.
- [ ] **Paso 5:** el mismo filtro → PASS; `dotnet test apps/api/tests/Restaurante.Domain.Tests` → PASS.
- [ ] **Paso 6: Commit** `feat(021): entidades de impresión en el dominio`.

### T-02 [RF-07, RF-12, RF-16]: Persistencia de impresoras y trabajos, y generador de códigos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Infrastructure/Persistencia/DispositivoImpresionConfiguration.cs`,
  `TrabajoImpresionConfiguration.cs`, `DispositivoImpresionRepository.cs`, `TrabajoImpresionRepository.cs`;
  `apps/api/src/Restaurante.Infrastructure/Seguridad/GeneradorCodigoVinculacion.cs`; migración
  `AgregarColaImpresion` (+ `Designer`, snapshot)
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IDispositivoImpresionRepository.cs`,
  `ITrabajoImpresionRepository.cs`, `IGeneradorCodigoVinculacion.cs`
- Modificar: `RestauranteDbContext.cs` (dos `DbSet`), `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Impresion/ColaImpresionPersistenciaTests.cs`,
  `apps/api/tests/Restaurante.Infrastructure.Tests/Seguridad/GeneradorCodigoVinculacionTests.cs`

**Interfaces:**
- Consume: entidades de T-01.
- Produce:
  - `IDispositivoImpresionRepository`: `Task<IReadOnlyList<DispositivoImpresion>> ListarAsync(ct)` (sucursal del
    contexto, activas); `Task<DispositivoImpresion?> ObtenerPorIdAsync(Guid id, ct)` (con seguimiento);
    `Task<bool> ExisteNombreAsync(string nombre, Guid? excepto, ct)` (sin distinguir mayúsculas, activas);
    `Task<DispositivoImpresion?> ObtenerPorHuellaAsync(string huella, ct)` (activa, de la sucursal del contexto);
    `Task<EstacionImpresion> EstacionesAtendidasAsync(Guid sucursalId, ct)` (OR de las activas); `void
    Agregar(DispositivoImpresion d)`; `Task GuardarCambiosAsync(ct)`.
  - `ITrabajoImpresionRepository`: `Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion
    estaciones, ct)` (sucursal del contexto, estados no `Impreso`, por `CreadoEn` y luego `Id`; la vigencia se filtra
    en Application con `EstaDisponible`); `Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, ct)` (con
    seguimiento); `void Agregar(TrabajoImpresion t)`; `Task GuardarCambiosAsync(ct)` (lanza
    `ConflictoConcurrenciaException` ante `DbUpdateConcurrencyException`).
  - `IGeneradorCodigoVinculacion`: `(string Codigo, string Huella) Generar()`, `string Huella(string codigo)`.

- [ ] **Paso 1: Pruebas que fallan:**
  - `GeneradorCodigoVinculacionTests`: `021/RF-07: Generar devuelve un código base64url de 43 caracteres y su huella
    SHA-256 de 64 hex`; `021/RF-07: dos códigos generados son distintos y Huella(codigo) coincide con la huella`.
  - `ColaImpresionPersistenciaTests` (Integración): `021/RF-07: la tabla dispositivos_impresion guarda la huella y
    no tiene columna para el código`; `021/RF-12: el índice único impide dos trabajos del mismo pedido y estación`;
    `021/RF-16: de dos reclamos concurrentes del mismo trabajo (dos contextos) sólo uno se guarda; el otro lanza
    ConflictoConcurrenciaException` (también `021/RNF-01`); `021/RNF-03: los filtros ocultan impresoras y trabajos
    de otra sucursal y de otro restaurante`; `021/RF-06: una impresora con EliminadaEn no aparece en ListarAsync ni
    en ObtenerPorHuellaAsync`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~021/"` → FAIL.
- [ ] **Paso 3: Implementar** las configuraciones con las columnas de `diseno.md` §Datos (`xmin` como row version en
  ambas, índice único `huella_codigo`, índice único `(pedido_id, estacion)`, índice `(sucursal_id, estado,
  creado_en)`, FK a sucursal y a pedido), los repositorios, el generador (`RandomNumberGenerator.GetBytes(32)`,
  `Base64Url.EncodeToString`, `SHA256.HashData` + `Convert.ToHexStringLower`), los registros en DI y la migración.
- [ ] **Paso 4:** el mismo filtro → PASS; `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests` → PASS.
- [ ] **Paso 5: Commit** `feat(021): persistencia de la cola de impresión y generador de códigos`.

### T-03 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-06]: Gestión de impresoras en Application

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Impresoras/` — `ImpresoraDto.cs`
  (`ImpresoraDto`, `ImpresoraConCodigoDto`, mapeo), `ListarImpresorasQuery.cs`, `CrearImpresoraCommand.cs`,
  `EditarImpresoraCommand.cs`, `RegenerarCodigoImpresoraCommand.cs`, `DarDeBajaImpresoraCommand.cs`,
  `ValidadorDatosImpresora.cs`, `MensajesImpresoras.cs` (con sus handlers)
- Crear: `apps/api/tests/Restaurante.Application.Tests/Dobles/DispositivosImpresionEnMemoria.cs`,
  `GeneradorCodigoFalso.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Impresoras/GestionImpresorasTests.cs`

**Interfaces:**
- Consume: `IDispositivoImpresionRepository`, `IGeneradorCodigoVinculacion`, `IContextoRestaurante`,
  `IContextoSucursal`, `IReloj`.
- Produce: comandos con `int? Ancho` (`58`/`80`, `null` = 58) y `IReadOnlyList<string> Estaciones`; los de alta y
  regeneración devuelven `ImpresoraConCodigoDto`; edición devuelve `ImpresoraDto`; baja no devuelve nada.

- [ ] **Paso 1: Pruebas que fallan:**
  - `021/RF-01: la lista trae las impresoras activas de la sucursal ordenadas por nombre sin distinguir mayúsculas`;
  - `021/RF-02: el alta guarda la huella y devuelve el código en claro; el ancho omitido es 58`;
  - `021/RF-03: nombre vacío o de 61 caracteres, ancho 70, estaciones vacías o desconocidas → ValidationException
    con el campo` (teoría);
  - `021/RF-03: un nombre repetido entre activas (otras mayúsculas) → ConflictoException con el mensaje exacto; el
    de una dada de baja se permite`;
  - `021/RF-04: editar cambia datos, conserva la huella y permite conservar su propio nombre`;
  - `021/RF-05: regenerar cambia la huella y devuelve el código nuevo`;
  - `021/RF-06: dar de baja marca EliminadaEn; editar, regenerar o dar de baja una inexistente → NoEncontradoException`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~021/"` → FAIL.
- [ ] **Paso 3: Implementar** handlers, validador común (FluentValidation, nombres de campo `nombre`, `ancho`,
  `estaciones`) y `MensajesImpresoras.NombreRepetido`.
- [ ] **Paso 4:** el mismo filtro → PASS; `dotnet test apps/api/tests/Restaurante.Application.Tests` → PASS.
- [ ] **Paso 5: Commit** `feat(021): gestión de impresoras en Application`.

### T-04 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-06, RF-07, RF-08]: Endpoints de impresoras

**Archivos:**
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/ImpresorasController.cs`, `docs/context/http/impresion.http`
  (sección de impresoras)
- Crear: `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/ImpresionEnMemoria.cs` (almacén
  `AlmacenImpresion` con dispositivos y trabajos, y los dos repositorios en memoria)
- Modificar: `FabricaApi.cs` (propiedad `Impresion` y registros), `docs/GLOSSARY.md`, `docs/context/glossary.md`,
  `docs/context/architecture-map.md`
- Test: `apps/api/tests/Restaurante.WebApi.Tests/Impresion/ImpresorasApiTests.cs`

**Interfaces:**
- Consume: comandos y consultas de T-03.
- Produce: `GET/POST api/r/{slug}/s/{sucursal}/impresoras`, `PUT/DELETE …/impresoras/{id:guid}`,
  `POST …/impresoras/{id:guid}/codigo`, todos con `[RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal)]`.

- [ ] **Paso 1: Pruebas que fallan:**
  - `021/RF-01: GET responde 200 con las impresoras de la sucursal`;
  - `021/RF-02: POST responde 201 con codigoVinculacion y Location`;
  - `021/RF-03: POST inválido responde 400 "Datos inválidos" con errores por campo; nombre repetido 409`;
  - `021/RF-04: PUT responde 200 sin codigoVinculacion`;
  - `021/RF-05: POST …/codigo responde 200 con un código distinto`;
  - `021/RF-06: DELETE responde 204 y la impresora deja de listarse`;
  - `021/RF-07: GET y PUT nunca incluyen codigoVinculacion`;
  - `021/RF-08: sin sesión 401; cajero y cocinero 403; administrador de sucursal de otra sucursal 404`;
  - `021/RNF-03: el restaurante A y la sucursal A no ven ni modifican impresoras del B (404)`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~021/"` → FAIL.
- [ ] **Paso 3: Implementar** el controlador delgado con su documentación OpenAPI, el almacén en memoria, el
  `.http` y los documentos.
- [ ] **Paso 4:** el mismo filtro → PASS; `dotnet test apps/api/tests/Restaurante.WebApi.Tests` → PASS.
- [ ] **Paso 5: Commit** `feat(021): endpoints de impresoras`.

### T-05 [RF-10, RF-11, RF-12]: Trabajos de impresión al confirmar el pedido

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Impresion/CreadorTrabajosImpresion.cs`
- Crear: `apps/api/tests/Restaurante.Application.Tests/Dobles/TrabajosImpresionEnMemoria.cs`
- Modificar: `apps/api/src/Restaurante.Application/Features/Pedidos/ConfirmarPedidoWeb/ConfirmarPedidoWebHandler.cs`,
  `apps/api/src/Restaurante.Application/DependencyInjection.cs`, las construcciones del handler en las pruebas de
  016 que existan
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/CreadorTrabajosImpresionTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Impresion/TrabajosAlConfirmarTests.cs`

**Interfaces:**
- Consume: repositorios de T-02.
- Produce: `CreadorTrabajosImpresion(IDispositivoImpresionRepository, ITrabajoImpresionRepository, IReloj)` con
  `Task<IReadOnlyList<TrabajoImpresion>> AgregarAsync(Pedido pedido, CancellationToken ct)` (agrega sin guardar;
  devuelve los creados, en orden `Mostrador`, `Cocina`). El handler lo llama sólo tras un `Confirmar()` que cambió el
  estado, antes de `GuardarCambiosAsync`.

- [ ] **Paso 1: Pruebas que fallan:**
  - `021/RF-10: una impresora con ambas estaciones crea dos trabajos Pendiente con pedido, número y 0 intentos`;
  - `021/RF-10: dos impresoras de la misma estación crean un solo trabajo de esa estación`;
  - `021/RF-11: una impresora sólo de Cocina crea un trabajo; sin impresoras activas (o sólo dadas de baja), ninguno`;
  - `021/RF-12: confirmar un pedido ya confirmado no crea trabajos`;
  - WebApi: `021/RF-10: confirmar el pedido web con el código crea los trabajos y responde como en 016`;
    `021/RF-11: sin impresoras la confirmación responde igual y no hay trabajos`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~021/"` → FAIL.
- [ ] **Paso 3: Implementar** el creador y la llamada en `ConfirmarPedidoWebHandler` (caso `Correcto`, antes de
  `verificaciones.GuardarCambiosAsync`).
- [ ] **Paso 4:** los mismos filtros → PASS; `dotnet test apps/api` (Application y WebApi completos) → PASS.
- [ ] **Paso 5: Commit** `feat(021): trabajos de impresión al confirmar el pedido`.

### T-06 [RF-13, RF-14, RF-15, RF-16, RF-17, RF-18]: Cola del teléfono con autenticación por código

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IDispositivoActual.cs`;
  `apps/api/src/Restaurante.Application/Features/Impresion/TrabajoImpresionDto.cs`,
  `ListarTrabajosDisponiblesQuery.cs`, `ReclamarTrabajoCommand.cs`, `InformarResultadoTrabajoCommand.cs`
- Crear: `apps/api/src/Restaurante.WebApi/Seguridad/AutenticacionDispositivo.cs` (handler del esquema
  `Dispositivo`), `DispositivoActual.cs`; `apps/api/src/Restaurante.WebApi/Controllers/ImpresionController.cs`
- Modificar: `apps/api/src/Restaurante.WebApi/DependencyInjection.cs` (esquema), `Filtros/FiltroExcepciones.cs` (las
  dos excepciones de T-01 → 409 "Conflicto"), `docs/context/http/impresion.http`, glosarios, `architecture-map.md`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/ColaImpresionTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Impresion/ColaImpresionApiTests.cs`

**Interfaces:**
- Consume: repositorios de T-02, `IGeneradorCodigoVinculacion.Huella`.
- Produce: `IDispositivoActual { Guid Id; EstacionImpresion Estaciones; }`; `GET …/impresion/trabajos`,
  `POST …/impresion/trabajos/{id:guid}/reclamo`, `POST …/impresion/trabajos/{id:guid}/resultado` (cuerpo
  `{ "impreso": bool }`), con `[Authorize(AuthenticationSchemes = "Dispositivo")]`. El handler de autenticación lee
  la sucursal de `SucursalFijada` en `Items` (la autorización corre después de `MiddlewareContextoSucursal`) y
  devuelve un principal con los claims `dispositivo_id` y `estaciones`.

- [ ] **Paso 1: Pruebas que fallan (Application):**
  - `021/RF-14: la lista trae Pendiente, Fallido y reclamos vencidos de las estaciones del dispositivo, del más
    antiguo al más reciente`;
  - `021/RF-15: reclamar devuelve el trabajo Enviado; reclamarlo de nuevo devuelve lo mismo`;
  - `021/RF-16: si GuardarCambiosAsync lanza ConflictoConcurrenciaException, reclamar lanza ConflictoException con
    el mensaje exacto`;
  - `021/RF-18: un trabajo de una estación que el dispositivo no atiende o inexistente → NoEncontradoException`.
- [ ] **Paso 2: Pruebas que fallan (WebApi):**
  - `021/RF-13: sin cabecera, con un código desconocido, con el código anterior a regenerar, de una impresora dada de
    baja o de otra sucursal → 401 "Dispositivo no autorizado"` (teoría);
  - `021/RF-13: un JWT de administrador sin código → 401; el código no abre …/impresoras ni …/tablero/caja (401)`;
  - `021/RF-14: GET con el código responde 200 con TrabajoImpresionDto`;
  - `021/RF-15: reclamo 200 y repetido 200`;
  - `021/RF-16: reclamo de otro dispositivo vigente → 409 con el mensaje exacto`;
  - `021/RF-17: resultado true → 200 Impreso; resultado sin reclamo → 409 con el mensaje exacto`;
  - `021/RF-18: trabajo de otra sucursal o de estación ajena → 404`;
  - `021/RNF-02: los logs capturados durante las pruebas no contienen el código`.
- [ ] **Paso 3:** `dotnet test apps/api/tests/Restaurante.Application.Tests apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~021/"` → FAIL.
- [ ] **Paso 4: Implementar** el handler de autenticación (`AuthenticationHandler<AuthenticationSchemeOptions>`;
  en `HandleChallengeAsync` escribe el `ProblemDetails` 401 con `RespuestasProblema`), `DispositivoActual`, las
  consultas y comandos, el controlador y el mapeo de excepciones.
- [ ] **Paso 5:** los mismos filtros → PASS; `dotnet test apps/api` → PASS.
- [ ] **Paso 6: Commit** `feat(021): cola de impresión del teléfono`.

### T-07 [RF-19, RF-20]: Aviso en tiempo real a los teléfonos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/INotificadorImpresion.cs`;
  `apps/api/src/Restaurante.WebApi/TiempoReal/ImpresionHub.cs`, `NotificadorImpresionSignalR.cs`
- Crear: `apps/api/tests/Restaurante.Application.Tests/Dobles/NotificadorImpresionEspia.cs`
- Modificar: `ConfirmarPedidoWebHandler.cs`, `apps/api/src/Restaurante.WebApi/Program.cs` (`MapHub`),
  `DependencyInjection.cs`, `docs/context/architecture-map.md`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/AvisoImpresionTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Impresion/ImpresionHubTests.cs`

**Interfaces:**
- Produce: `INotificadorImpresion.NuevoPedidoGuardadoAsync(Guid restauranteId, Guid sucursalId, Guid pedidoId,
  CancellationToken ct)` (las implementaciones no lanzan); `ImpresionHub.Ruta`, `ImpresionHub.Evento =
  "NuevoPedidoGuardado"`, `ImpresionHub.Grupo(restauranteId, sucursalId)`.

- [ ] **Paso 1: Pruebas que fallan:**
  - Application: `021/RF-19: tras confirmar con trabajos creados se avisa una vez con el id del pedido y
    CancellationToken.None`; `021/RF-19: sin trabajos creados no se avisa`; `021/RF-20: si el notificador lanza, la
    confirmación responde igual y el log sólo lleva el id del pedido`.
  - WebApi (cliente SignalR con la cabecera): `021/RF-19: un teléfono conectado de la sucursal recibe
    NuevoPedidoGuardado { pedidoId } al confirmar; el de otra sucursal no`; `021/RF-19: la conexión sin código o con
    un código inválido se rechaza`.
- [ ] **Paso 2:** los filtros `DisplayName~021/RF-19|021/RF-20` → FAIL.
- [ ] **Paso 3: Implementar** el hub (como `TableroHub`, con `[Authorize(AuthenticationSchemes = "Dispositivo")]`),
  el notificador y la llamada en el handler después del aviso a los tableros, con `try/catch` y `LogWarning` sólo con
  el id.
- [ ] **Paso 4:** los filtros → PASS; `dotnet test apps/api` → PASS.
- [ ] **Paso 5: Commit** `feat(021): aviso en tiempo real a los teléfonos de impresión`.

### T-08 [RF-09]: Pantalla de impresoras
UI: sí

**Archivos:**
- Crear: `apps/web/src/impresoras/api.ts`, `ImpresorasPagina.tsx`, `ImpresorasPagina.module.css`,
  `FormularioImpresora.tsx`, `DialogoCodigo.tsx`
- Modificar: `apps/web/src/App.tsx` (ruta `impresoras`), `apps/web/src/restaurante/InicioRestaurante.tsx` (enlace)
- Test: `apps/web/src/impresoras/ImpresorasPagina.test.tsx`, `apps/web/src/restaurante/InicioRestaurante.test.tsx`
  (casos nuevos), `apps/web/e2e/impresoras.spec.ts`, `apps/web/e2e/apiSimuladaImpresoras.ts`

**Interfaces:**
- Consume: endpoints de T-04 y su JSON.
- Produce: `export const ROLES_IMPRESORAS: Rol[] = ['administrador_general', 'administrador_sucursal']`,
  `export const AVISO_CODIGO` con el texto exacto.

- [ ] **Paso 1: Playwright que falla (`e2e/impresoras.spec.ts`, API simulada con `page.route`):**
  - `021/RF-09: el administrador agrega una impresora, ve el código una sola vez y aparece en la lista`;
  - `021/RF-09: edita el ancho y las estaciones`;
  - `021/RF-09: regenerar pide confirmación y muestra el código nuevo`;
  - `021/RF-09: dar de baja pide confirmación y la quita de la lista`;
  - `021/RF-09: el cajero no ve el enlace "Impresoras" en Inicio`.
  Comprobar que fallan y hacer commit sólo de las pruebas (`test(021): e2e de la pantalla de impresoras`).
- [ ] **Paso 2: Vitest que falla:** lista; alta con estaciones marcadas por defecto y ancho 58; diálogo con el texto
  exacto y botón "Copiar" (usa `navigator.clipboard.writeText`); error 409 junto al nombre y 400 por campo;
  confirmaciones con los textos exactos; enlace en Inicio sólo para `ROLES_IMPRESORAS`. Todas `021/RF-09: …`.
- [ ] **Paso 3: Implementar** (Ralph Loop) con el patrón de `DisponibilidadPagina` (selector de sucursal,
  `MarcoRestaurante sinSelectorSucursal`, `RutaProtegida roles={ROLES_IMPRESORAS}`), radios de ancho y casillas de
  estación accesibles.
- [ ] **Paso 4:** `npx vitest run`, `npx tsc -b` y `npx playwright test e2e/impresoras.spec.ts` → PASS;
  `git diff <commit de pruebas> -- apps/web/e2e/` vacío.
- [ ] **Paso 5: Commit** `feat(021): pantalla de impresoras`.

### T-09 [RF-02, RF-10, RF-15, RF-16, RF-17]: Flujo completo con el sistema real

**Archivos:**
- Crear: `apps/web/e2e-stack/impresion.spec.ts`
- Modificar: `docs/ONBOARDING.md` (cómo simular el teléfono con `impresion.http`)

**Interfaces:**
- Consume: todo lo anterior, con la API real (`E2E_API_URL`).

- [ ] **Paso 1: Pruebas (Playwright contra el sistema real):**
  - `021/RF-02: el administrador registra una impresora con ambas estaciones y obtiene su código en la pantalla`;
  - `021/RF-10: al confirmar un pedido web el teléfono ve dos trabajos Pendiente con el número de la orden`;
  - `021/RF-15: el teléfono reclama el trabajo de Cocina` y `021/RF-16: una segunda impresora con otro código recibe
    409 al reclamarlo`;
  - `021/RF-17: el teléfono informa "impreso" y el trabajo ya no aparece en la cola`.
  El teléfono se simula con `request` de Playwright y la cabecera `X-Codigo-Dispositivo`.
- [ ] **Paso 2:** ejecutar con la API real como en features anteriores (PostgreSQL, `dotnet run`, Vite) → PASS.
- [ ] **Paso 3: Commit** `test(021): flujo de impresión con el sistema real`.
