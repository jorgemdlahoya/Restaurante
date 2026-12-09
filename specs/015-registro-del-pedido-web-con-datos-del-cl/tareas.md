---
feature: 015-registro-del-pedido-web-con-datos-del-cl
estado: borrador
---
# Tareas: Registro del pedido web con datos del cliente y consentimiento (WEB-02b)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que el cliente registre su pedido web con nombre, WhatsApp y consentimiento; el
servidor recalcula y copia cada línea, numera el pedido por sucursal y día, guarda el
consentimiento y responde 409 si algo cambió o si la sucursal ya no atiende.

**Arquitectura:**
- Domain `Pedidos/`: `NombreCliente`, `TelefonoMexico`, `MenuOfrecido` + `ValidadorPedido` (validación y precio compartibles con el chatbot), `Pedido`/`LineaPedido`/`OpcionLineaPedido`, `Consentimiento`, `MargenCierre`.
- Application `Features/Pedidos/RegistrarPedidoWeb/`: comando, validador, handler, `IPedidoRepository`, `IConsentimientoRepository`, `ConstructorMenuOfrecido` (lecturas de 010–013).
- Infrastructure: tablas, migración `PedidosWeb`, repositorios, secuencia con `FOR UPDATE`.
- WebApi: `PedidosPublicosController` anónimo.
- Frontend: `apiPedidos.ts`, `datosCliente.ts`, `carrito.aplicarCambios`, `FormularioPedido`, `PedidoPagina`.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, xUnit, Testcontainers;
React + TypeScript + Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/015-registro-del-pedido-web-con-datos-del-cl/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Base de patrones:
- 012/013: `ObtenerMenuPublicoHandler` (menú ofrecido: `VariantesOfrecidas`, `GruposVisibles`, `ListarActivasDeGruposAsync`), `publico/carrito.ts`, `seleccion.ts`, `PedidoPagina`, `e2e/apiSimuladaMenu.ts`, `e2e/eleccion.spec.ts`.
- 014: `IProveedorAvisoPrivacidad`, `publico/apiAviso.ts`, `e2e/apiSimuladaAviso.ts`.
- 003/008: `CalculadoraEstadoAtencion` (`Calcular`, `CalcularDetalle`), `CargadorEstadoAtencion`, `SucursalNoDisponibleException`.
- 007: precios `numeric(10,2)`; 009/011: `GrupoCompleto`.

## Restricciones globales

- **Nombres de las pruebas:** `015/RF-NN: …` en xUnit (`DisplayName`), Vitest y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`. Migraciones desde `apps/api`: `dotnet tool run dotnet-ef -- migrations add PedidosWeb --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Reglas del cliente:**
  - nombre: `Trim`, 3–80 caracteres, `^[\p{L}][\p{L}\s'’-]*$`; mensajes `El nombre debe tener al menos 3 caracteres`, `El nombre no puede superar 80 caracteres`, `El nombre sólo puede tener letras, espacios, apóstrofo y guion`;
  - teléfono: quitar espacios, guiones y paréntesis; exactamente 10 dígitos → `+52` + dígitos; mensaje `El teléfono debe tener 10 dígitos`.
- **Otros 400:** `consentimiento` ≠ `true` → `Debes aceptar el Aviso de Privacidad`; sin líneas → `lineas`: `Agrega al menos un platillo`; cantidad fuera de 1–99 → `lineas[i].cantidad`: `La cantidad debe estar entre 1 y 99`; misma variante + mismas opciones (sin importar el orden) → `lineas`: `Hay platillos repetidos con la misma configuración`; `claveIdempotencia` ausente → `La clave del pedido es obligatoria`.
- **409 (`application/problem+json`):**
  - `title` `El pedido cambió`, extensiones `cambios: [{ indice, tipo: "quitada" | "precio", precioAnterior?, precioNuevo? }]` y `total` (de las líneas válidas, con precios nuevos);
  - `title` `Conflicto`, `detail` `Estamos cerrados, abrimos {día} a las {hora}` o `Estamos cerrados por el momento` (texto de `CalculadoraEstadoAtencion`);
  - `title` `Conflicto`, `detail` `Aviso de privacidad no disponible`.
- **Orden de comprobaciones del handler:** sucursal activa (404) → idempotencia (si existe, 200 con el pedido) → margen de cierre (409) → aviso vigente (409) → `ValidadorPedido` (409 de cambios) → transacción (número, pedido, consentimiento) → 201.
- **Margen de cierre:** se acepta si la sucursal está abierta ahora **o** lo estaba hace 30 minutos (`CalcularDetalle(ahora)` o `CalcularDetalle(ahora − 30 min)`).
- **Número:** `secuencias_pedido(sucursal_id, fecha_local)` con `INSERT … ON CONFLICT DO NOTHING` y `SELECT … FOR UPDATE` dentro de la transacción; `fecha_local` = fecha de `ahora` en la zona de la sucursal.
- **Respuesta 201/200:** `PedidoRegistradoDto { id, numero, estado: "PendienteConfirmacion", total }`.
- **Textos de pantalla (exactos):** campos `Nombre completo` y `Número de WhatsApp`; enlace `Aviso de Privacidad` (`target="_blank"`, `rel="noopener noreferrer"`); botón `Enviar pedido`; `Tu pedido cambió`; `{platillo}: ya no está disponible` / `{platillo}: el precio cambió de $X a $Y`; éxito `Pedido #{numero} registrado` y `Muy pronto te enviaremos un código por WhatsApp para confirmarlo. Mientras tanto, si tienes prisa, escríbenos`; margen `La sucursal acaba de cerrar; puedes terminar tu pedido`; red `No se pudo enviar el pedido. Inténtalo de nuevo.`.
- **Art. 5:** `docs/context/http/pedidos.http` (nuevo), glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`) y `docs/context/architecture-map.md` en la tarea que cambia cada cosa.
- **Frontend:** sólo variables de tema; 1440 y 390 px; sin token; `encodeURIComponent` en los slugs.

## Foco de revisión

1. **Total manipulado** (`totalVisto` 1.00 con líneas de $260): se ignora; el pedido se guarda con $260 si los precios unitarios coinciden (T-05).
2. **Doble clic en "Enviar pedido"** o reintento tras perder la respuesta: un solo pedido con el mismo número (T-04, T-05, T-07).
3. **10 pedidos simultáneos** en la misma sucursal y día: números 1–10 sin repetir (T-04).
4. **Variante de otro restaurante** en una línea: `quitada`, nunca 500 ni datos ajenos (T-02, T-05).
5. **Sucursal que cerró hace 10 minutos** con pedido en "Tu pedido": se puede enviar; a los 31 minutos, 409 de cierre y el pedido no se vacía (T-03, T-05, T-08).

---

### T-01 [RF-02, RF-03]: Datos del cliente en el dominio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Pedidos/NombreCliente.cs`, `TelefonoMexico.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/NombreClienteTests.cs`, `TelefonoMexicoTests.cs`
- Docs: glosarios (pedido web, cliente, teléfono E.164)

**Interfaces:**
- Produce `static class NombreCliente { const int LongitudMinima = 3; const int LongitudMaxima = 80; static IReadOnlyList<string> Errores(string? nombre); static string Normalizar(string nombre); }` y `static class TelefonoMexico { static string? Normalizar(string? telefono); }` (`null` si no son 10 dígitos).

- [ ] **Paso 1: Pruebas que fallan** — `"015/RF-02: valida el nombre del cliente"` (Theory: "José Ñúñez", "O'Neil-Pérez", "Ana María" válidos; "Al", "  Al  ", "Juan123", "Ana!", 81 letras inválidos, con el mensaje exacto) y `"015/RF-03: normaliza el teléfono de México"` ("55 1234 5678", "(55) 1234-5678" → "+525512345678"; "551234567", "55123456789", "55-ABCD-5678", "" → `null`).
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~015/"` → no compila.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): datos del cliente en el dominio (T-01)"`.

### T-02 [RF-04, RF-10]: Validación y precio del pedido en el dominio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Pedidos/MenuOfrecido.cs`, `LineaSolicitada.cs`, `ValidadorPedido.cs`, `CambioPedido.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/ValidadorPedidoTests.cs`

**Interfaces:**
- Produce:
  ```csharp
  sealed record OpcionOfrecida(Guid Id, string NombreGrupo, string Nombre, decimal PrecioExtra);
  sealed record GrupoOfrecido(Guid Id, string Nombre, int Minimo, int Maximo, IReadOnlyList<OpcionOfrecida> Opciones);
  sealed record VarianteOfrecida(Guid Id, Guid PlatilloId, string NombrePlatillo, string NombreVariante, bool PlatilloTieneVariasVariantes,
      decimal Precio, IReadOnlyList<GrupoOfrecido> Grupos); // grupos que aplican: del platillo y de la variante
  sealed record MenuOfrecido(IReadOnlyDictionary<Guid, VarianteOfrecida> Variantes);
  sealed record LineaSolicitada(Guid VarianteId, IReadOnlyList<Guid> OpcionIds, int Cantidad, decimal PrecioUnitarioVisto);
  sealed record LineaValidada(VarianteOfrecida Variante, IReadOnlyList<OpcionOfrecida> Opciones, int Cantidad, decimal PrecioUnitario);
  sealed record CambioPedido(int Indice, string Tipo, decimal? PrecioAnterior, decimal? PrecioNuevo); // "quitada" | "precio"
  sealed record ResultadoValidacion(IReadOnlyList<LineaValidada> Lineas, IReadOnlyList<CambioPedido> Cambios, decimal Total);
  static class ValidadorPedido { static ResultadoValidacion Validar(MenuOfrecido menu, IReadOnlyList<LineaSolicitada> lineas); }
  ```
- Una línea se quita si la variante no está en el menú, si alguna opción no está en sus grupos o se repite, o si algún grupo queda fuera de su mínimo o máximo. Precio unitario = precio de la variante + Σ costos extra; cambio `precio` si difiere de `PrecioUnitarioVisto`. `Total` = Σ precio × cantidad de las líneas no quitadas.

- [ ] **Paso 1: Pruebas que fallan** — `"015/RF-04: calcula el precio con extras y el total"` (Grande 120 + Queso 10, × 2 → 260); `"015/RF-10: detecta líneas quitadas y precios cambiados"` (Theory: variante ausente → `quitada`; opción de otro grupo → `quitada`; obligatorio sin elegir → `quitada`; máximo superado → `quitada`; opción repetida → `quitada`; precio visto 130 y real 135 → `precio` 130→135); `"015/RNF-01: una variante que no está en el menú de la sucursal se quita"` (Foco 4).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~015/"` → no compila.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): validación y precio del pedido en el dominio (T-02)"`.

### T-03 [RF-05, RF-09, RF-11]: Pedido, consentimiento y margen de cierre

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Pedidos/Pedido.cs`, `LineaPedido.cs`, `OpcionLineaPedido.cs`, `EstadoPedido.cs`, `CanalPedido.cs`, `Consentimiento.cs`, `MargenCierre.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/PedidoTests.cs`, `MargenCierreTests.cs`
- Docs: glosarios (estado `PendienteConfirmacion`, canal, consentimiento)

**Interfaces:**
- Consume: T-01, T-02.
- Produce:
  ```csharp
  enum EstadoPedido { PendienteConfirmacion, Confirmada, EnPreparacion, ListaParaEntrega, Entregada, Expirada, Cancelada }
  enum CanalPedido { Web, WhatsAppBot }
  sealed class Pedido : IEntidadDeSucursal
  {
      static Pedido Crear(Guid restauranteId, Guid sucursalId, int numero, DateOnly fechaLocal, CanalPedido canal,
          string nombreCliente, string telefonoCliente, IReadOnlyList<LineaValidada> lineas, Guid claveIdempotencia, DateTimeOffset ahora);
      // Id, Numero, FechaLocal, Canal, Estado (= PendienteConfirmacion), NombreCliente, TelefonoCliente, Total, CreadoEn, ClaveIdempotencia, Lineas
  }
  sealed class LineaPedido { /* Orden, PlatilloId, VarianteId, NombrePlatillo, NombreVariante, PrecioUnitario, Cantidad, Subtotal, Opciones */ }
  sealed class OpcionLineaPedido { /* OpcionId, NombreGrupo, NombreOpcion, PrecioExtra */ }
  sealed class Consentimiento : IEntidadDeSucursal
  { static Consentimiento Crear(Guid restauranteId, Guid sucursalId, Guid pedidoId, string telefono, string versionAviso, CanalPedido canal, DateTimeOffset ahora); }
  static class MargenCierre { static readonly TimeSpan Margen = TimeSpan.FromMinutes(30); static bool Acepta(bool abiertaAhora, bool abiertaHaceMargen); }
  ```
- `Pedido.Crear` exige al menos una línea, nombre y teléfono ya normalizados (lanza `ArgumentException` si no); copia nombres y precios; `Total` = Σ subtotales.

- [ ] **Paso 1: Pruebas que fallan** — `"015/RF-05: el pedido copia nombres y precios de cada línea y suma el total"`; `"015/RF-05: un pedido nuevo está pendiente de confirmación"`; `"015/RF-09: el consentimiento guarda teléfono, versión, sucursal, canal y fecha"`; `"015/RF-11: el margen acepta abierta o abierta hace 30 minutos"` (Theory: (true,*) → true; (false,true) → true; (false,false) → false) (Foco 5).
- [ ] **Paso 2:** filtro `015/` → no compila.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): pedido, consentimiento y margen de cierre (T-03)"`.

### T-04 [RF-06, RF-07, RF-09]: Persistencia de pedidos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IPedidoRepository.cs`, `IConsentimientoRepository.cs`
- Crear: `apps/api/src/Restaurante.Infrastructure/Persistencia/PedidoConfiguration.cs` (y de líneas, opciones, consentimiento, secuencia), `PedidoRepository.cs`, `ConsentimientoRepository.cs`
- Modificar: `RestauranteDbContext.cs`, `DependencyInjection.cs`
- Crear: migración `PedidosWeb`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/PedidosIntegracionTests.cs`
- Docs: `docs/context/architecture-map.md` (tablas)

**Interfaces:**
- Consume: T-03.
- Produce:
  ```csharp
  interface IPedidoRepository
  {
      Task<Pedido?> ObtenerPorClaveAsync(Guid sucursalId, Guid clave, CancellationToken ct);   // sin seguimiento, con líneas
      Task<int> SiguienteNumeroAsync(Guid sucursalId, DateOnly fechaLocal, CancellationToken ct); // dentro de la transacción
      void Agregar(Pedido pedido);
      Task<T> EnTransaccionAsync<T>(Func<CancellationToken, Task<T>> trabajo, CancellationToken ct);
      Task GuardarCambiosAsync(CancellationToken ct);
  }
  interface IConsentimientoRepository { void Agregar(Consentimiento c); }
  ```
- El `UniqueViolation` de `(sucursal_id, clave_idempotencia)` se traduce a `PedidoDuplicadoException` (el handler devuelve entonces el pedido existente).

- [ ] **Paso 1: Pruebas de integración que fallan**
  - `"015/RF-06: los números son consecutivos por sucursal y día y empiezan en 1"` (dos sucursales y dos fechas).
  - `"015/RF-06: diez registros simultáneos no repiten número"` (Foco 3).
  - `"015/RF-07: la misma clave de idempotencia no crea otro pedido"` (Foco 2).
  - `"015/RF-09: pedido, líneas, opciones y consentimiento se guardan juntos"` con `numeric(10,2)` exacto y un `DbContext` nuevo.
  - `"015/RNF-01: los pedidos de otro restaurante no se ven"`.
- [ ] **Paso 2:** `dotnet test apps/api --filter "Category=Integracion&DisplayName~015/"` → no compila.
- [ ] **Paso 3:** implementar; migración; DI.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): persistencia de pedidos (T-04)"`.

### T-05 [RF-01, RF-02, RF-07, RF-08, RF-09, RF-10, RF-11, RF-12]: Registrar el pedido web por la API

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Pedidos/RegistrarPedidoWeb/RegistrarPedidoWebCommand.cs`, `ValidadorRegistrarPedidoWeb.cs`, `RegistrarPedidoWebHandler.cs`, `PedidoRegistradoDto.cs`, `PedidoCambiadoException.cs`, `ConstructorMenuOfrecido.cs`, `MensajesPedido.cs`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/PedidosPublicosController.cs`
- Modificar: `FiltroExcepciones` (409 con `cambios` y `total`), dobles en memoria y `FabricaApi` (repositorios de pedidos y aviso de prueba)
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/RegistrarPedidoWebTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/PedidosEndpointsTests.cs`
- Docs: `docs/context/http/pedidos.http`, glosarios, `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-01..T-04; 012/013 (menú ofrecido), 014 (`IProveedorAvisoPrivacidad`), 003 (`CargadorEstadoAtencion`, `CalculadoraEstadoAtencion`), `IReloj`.
- Produce `POST /api/r/{slug}/s/{sucursal}/pedidos` (`[EndpointAnonimo]`), cuerpo `PedidoPeticion(string? Nombre, string? Telefono, bool? Consentimiento, Guid? ClaveIdempotencia, [JsonNumberHandling(Strict)] decimal? TotalVisto, IReadOnlyList<LineaPeticion>? Lineas)` con `LineaPeticion(Guid? VarianteId, IReadOnlyList<Guid>? OpcionIds, [Strict] int? Cantidad, [Strict] decimal? PrecioUnitario)`; respuestas 201 (`Location` no aplica: no hay GET público), 200 (idempotencia), 400, 404, 409.
- `ConstructorMenuOfrecido` arma `MenuOfrecido` con las mismas lecturas fijas que el menú público (sin consultas por línea).

- [ ] **Paso 1: Pruebas que fallan**
  - `"015/RF-01: registra el pedido pendiente y responde 201 con número y total"` (dos líneas, una con opciones).
  - `"015/RF-02: valida nombre, teléfono, líneas y cantidades"` (Theory con los mensajes exactos) y `"015/RF-08: sin consentimiento responde 400 y no registra"`.
  - `"015/RF-04: el total del navegador se ignora"` (Foco 1).
  - `"015/RF-07: la misma clave devuelve el mismo pedido"`.
  - `"015/RF-09: guarda el consentimiento con la versión vigente del aviso"` y `"015/RF-09: sin aviso válido responde 409"`.
  - `"015/RF-10: un cambio responde 409 con el detalle y no registra"`.
  - `"015/RF-11: acepta dentro de los 30 minutos tras el cierre y rechaza después"` (reloj de prueba) (Foco 5).
  - `"015/RF-12: sucursal o restaurante no disponibles dan 404"` y `"015/RNF-01: una variante de otro restaurante se responde como quitada"` (Foco 4).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~015/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `.http`, glosarios y mapa.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): registrar el pedido web por la API (T-05)"`.

### T-06 [RF-14, RF-15]: Cliente de pedidos y reglas del formulario en el navegador

**Archivos:**
- Crear: `apps/web/src/publico/apiPedidos.ts`, `datosCliente.ts`
- Modificar: `apps/web/src/publico/carrito.ts` (`aplicarCambios`)
- Test: `apps/web/src/publico/datosCliente.test.ts`, `apiPedidos.test.ts`, `carrito.test.ts` (se amplía)

**Interfaces:**
- Consume: T-05; `LineaPedido` de `carrito.ts` (013).
- Produce:
  ```ts
  type CambioPedido = { indice: number; tipo: 'quitada' | 'precio'; precioAnterior?: number; precioNuevo?: number };
  class ErrorCambiosPedido extends Error { cambios: CambioPedido[]; total: number }
  type PedidoRegistrado = { id: string; numero: number; estado: string; total: number };
  registrarPedido(slug, sucursal, datos: { nombre; telefono; consentimiento: boolean; claveIdempotencia: string; lineas: LineaPedido[] }): Promise<PedidoRegistrado>;
  // lanza ErrorCambiosPedido ante 409 "El pedido cambió"; ErrorApi en el resto
  erroresNombre(nombre): string | null; erroresTelefono(telefono): string | null;  // mismos mensajes que el servidor
  aplicarCambios(lineas: LineaCarrito[], enviadas: LineaPedido[], cambios: CambioPedido[]): LineaCarrito[];  // quita las 'quitada'
  ```

- [ ] **Paso 1: Pruebas que fallan** (Vitest) — `"015/RF-14: reglas de nombre y teléfono"` (mismos casos que T-01); `"015/RF-15: un 409 de cambios produce ErrorCambiosPedido"`; `"015/RF-15: aplicarCambios quita las líneas quitadas"`; `"015/RF-14: registrarPedido envía las líneas con su precio unitario visto y sin token"`.
- [ ] **Paso 2:** `(cd apps/web && npx vitest run src/publico)` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): cliente de pedidos y reglas del formulario (T-06)"`.

### T-07 [RF-13, RF-14, RF-16]: Formulario y envío del pedido
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/FormularioPedido.tsx` (+ `.module.css`, `.test.tsx`), `apps/web/e2e/apiSimuladaPedidos.ts`, `apps/web/e2e/registroPedido.spec.ts`
- Modificar: `apps/web/src/publico/PedidoPagina.tsx` (+ `.module.css`)

**Interfaces:**
- Consume: T-06; `obtenerAviso` (014) para `textoConsentimiento`.
- Produce `FormularioPedido({ slug, sucursal, lineas, textoConsentimiento, onRegistrado(pedido), onCambios(error), onError(mensaje) })`; la clave de idempotencia se crea con `crypto.randomUUID()` al montar y se conserva hasta el éxito.
- Produce `simularRegistroPedido(page, slug, sucursal, respuestas)` (cola de respuestas; registra cuerpos y claves).

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("015/RF-13: Tu pedido muestra el formulario con la casilla y el aviso en otra pestaña")`.
  - `test("015/RF-14: el navegador valida nombre, teléfono y casilla sin enviar")` y `test("015/RF-14: los 400 del servidor se muestran junto a su campo")`.
  - `test("015/RF-16: al registrar muestra el número, el aviso de WhatsApp y vacía el pedido")`.
  - `test("015/RF-16: un doble clic envía una sola vez y un reintento usa la misma clave")` (Foco 2).
  - Vitest `FormularioPedido.test.tsx`: `"015/RF-14: Enviar pedido exige la casilla"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/registroPedido.spec.ts)` → FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; las pruebas de 012–014 siguen verdes (las de 012 sobre el aviso "Muy pronto podrás enviar tu pedido desde aquí" se actualizan en el commit de las pruebas si dependen de él); `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): formulario y envío del pedido (T-07)"`.

### T-08 [RF-15, RF-17]: Cambios del pedido y cierre de la sucursal
UI: sí

**Archivos:**
- Modificar: `apps/web/src/publico/PedidoPagina.tsx`, `apps/web/e2e/registroPedido.spec.ts`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-06, T-07; directorio (008) para `abierta`/`estado`.
- "Tu pedido" acepta el envío con la sucursal cerrada (el servidor decide el margen) y muestra el aviso de margen si el directorio dice cerrada; un 409 de cierre o de aviso se muestra sin vaciar el pedido.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("015/RF-15: un 409 de cambios muestra la lista, actualiza el pedido y el reenvío se registra")`.
  - `test("015/RF-17: con la sucursal recién cerrada se puede enviar con aviso")` y `test("015/RF-17: un 409 de cierre o sin aviso se muestra y no vacía el pedido")` (Foco 5).
- [ ] **Paso 2:** FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(015): cambios del pedido y cierre de la sucursal (T-08)"`.

### T-09 [RF-01, RF-06, RF-16]: Prueba de punta a punta del registro

**Archivos:**
- Crear: `apps/web/e2e-stack/registroPedido.spec.ts`
- Docs: `docs/ONBOARDING.md`

**Interfaces:**
- Consume: el arranque de `e2e-stack/eleccion.spec.ts` (013) y `e2e-stack/avisoPrivacidad.spec.ts` (014, aviso de ejemplo montado); restaurante `e2e-ped-<marca de tiempo>`; `ADMIN_USERNAME`/`ADMIN_PASSWORD` con `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`.

- [ ] **Paso 1: Prueba que falla** — `test("015/RF-16: el cliente registra su pedido y recibe su número")`: el administrador prepara la sucursal abierta y un platillo simple y uno configurable; el cliente agrega ambos, abre "Tu pedido", escribe "José Ñúñez" y "55 1234 5678", marca la casilla, envía y ve `Pedido #1 registrado`; un segundo pedido de otra pestaña es el `#2`.
- [ ] **Paso 2:** validarla contra un sistema real local (postgres en contenedor, API con `dotnet run` y `AVISOS_PRIVACIDAD_DIR`, Vite con proxy), como en la 014 → FAIL antes de implementar todo.
- [ ] **Paso 3:** ajustar sólo si revela un fallo real.
- [ ] **Paso 4:** PASS; suite `e2e-stack` completa → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(015): prueba de punta a punta del registro (T-09)"`.

## Cobertura RF → tareas

| RF | Tareas |
|---|---|
| RF-01 | T-05, T-09 |
| RF-02 | T-01, T-05 |
| RF-03 | T-01 |
| RF-04 | T-02, T-05 |
| RF-05 | T-03 |
| RF-06 | T-04, T-09 |
| RF-07 | T-04, T-05 |
| RF-08 | T-05 |
| RF-09 | T-03, T-04, T-05 |
| RF-10 | T-02, T-05 |
| RF-11 | T-03, T-05 |
| RF-12 | T-05 |
| RF-13 | T-07 |
| RF-14 | T-06, T-07 |
| RF-15 | T-06, T-08 |
| RF-16 | T-07, T-09 |
| RF-17 | T-08 |
