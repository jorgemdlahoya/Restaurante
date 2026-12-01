---
feature: 012-catalogo-de-platillos-y-cotizador-dinami
estado: borrador
---
# Tareas: Catálogo de platillos y cotizador dinámico (WEB-01)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que el cliente vea en `/r/{slug}/s/{sucursal}` el menú a la venta en esa sucursal,
elija cantidades de los platillos simples, vea el total al momento y lo revise en "Tu pedido".

**Arquitectura:**
- `TipoPlatilloPublico` (Domain) decide `simple`/`configurable` con las variantes ofrecidas (010) y los grupos visibles (011).
- `ObtenerMenuPublico` (Application) compone menú, agotados de la sucursal y vínculos de grupos activos en un número fijo de consultas.
- `MenuPublicoController` expone `GET /api/r/{slug}/s/{sucursal}/menu` sin token; los middlewares existentes resuelven restaurante y sucursal.
- Frontend público: `apiMenu.ts`, `carrito.ts` (sessionStorage, centavos), `MenuSucursal`, `ControlCantidad`, `BarraTotal` y `PedidoPagina`.

**Stack:** .NET 10, MediatR 12.x, EF Core + Npgsql, xUnit, Testcontainers; React + TypeScript +
Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/012-catalogo-de-platillos-y-cotizador-dinami/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Base de patrones:
- 008: `DirectorioController` (`[EndpointAnonimo]`), `EstadoSucursalController` (ruta `api/r/{slug}/s/{sucursal}` anónima), `publico/api.ts`, `SucursalPublicaPagina`, `whatsApp.ts`, `e2e/apiSimuladaDirectorio.ts`, `e2e-stack/directorio.spec.ts`.
- 010: `IDisponibilidadRepository.CargarMenuALaVentaAsync`/`ListarPlatillosAgotadosAsync`/`ListarVariantesAgotadasAsync`, `ObtenerDisponibilidadHandler` (orden), `VariantesOfrecidas`.
- 011: `GrupoCompleto.Es`, conteo de opciones activas por subconsulta en `GrupoModificadoresRepository`.
- 007: `precio.ts` (`formatearPrecio`).

## Restricciones globales

- **Nombres de las pruebas:** `[Fact(DisplayName = "012/RF-NN: …")]`, `it("012/RF-NN: …")`, `test("012/RF-NN: …")`.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, arranca `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` va con `PATH=/root/.dotnet:$PATH` delante. Un hook bloquea combinar `cd` con escrituras: rutas absolutas y `git -C`.
- **API:**
  - `GET /api/r/{slug}/s/{sucursal}/menu`, anónimo, 200 con `MenuPublicoDto { categorias: [{ id, nombre, platillos: [{ id, nombre, descripcion, tipo, varianteId, precio, precioDesde }] }] }`.
  - `tipo` es `"simple"` (con `varianteId` y `precio`; `precioDesde` nulo) o `"configurable"` (con `precioDesde`; `varianteId` y `precio` nulos). Los nulos se omiten o van como `null` según la configuración JSON existente; las pruebas comprueban el valor, no la ausencia.
  - Orden: categorías y platillos por `Orden`, `NombreNormalizado` (ordinal) e `Id`, como en la 010.
  - Grupo visible: activo, no eliminado y `GrupoCompleto.Es(grupo, opcionesActivas)`, vinculado al platillo o a una de sus variantes **ofrecidas**.
  - 404: `Restaurante no disponible` y `Sucursal no disponible` (de los middlewares). Nunca 401/403.
- **Textos de pantalla (exactos):**
  - configurable: `Desde $X` y `Pronto podrás elegirlo en línea`;
  - menú vacío: `Por ahora no hay platillos disponibles en esta sucursal.`; error: `No se pudo cargar el menú. Inténtalo de nuevo.`;
  - botones: `Quitar uno de {platillo}` y `Agregar uno de {platillo}`; barra: `Total a pagar`, `1 artículo` / `N artículos`, botón `Continuar`;
  - aviso de conciliación: `Algunos platillos ya no están disponibles y se quitaron de tu pedido.`;
  - "Tu pedido": título `Tu pedido`, enlace `Seguir pidiendo`, aviso `Muy pronto podrás enviar tu pedido desde aquí. Mientras tanto, pídelo por WhatsApp`, vacío `Tu pedido está vacío` con enlace `Ver el menú`;
  - sucursal inexistente: redirección a `/r/{slug}` con el aviso existente `Esa sucursal no está disponible.`.
- **Carrito:** `sessionStorage` con clave `carrito:{slug}:{sucursal}` y valor `{ "<varianteId>": cantidad }`; cantidades enteras de 1 a 99 (el 0 quita la línea); todo acceso con `try/catch`.
- **Total:** en centavos enteros (`Math.round(precio * 100) * cantidad`), formateado con `formatearPrecio`; 3 × 33.33 → `$99.99`.
- **Art. 5:** el endpoint va en `docs/context/http/menu-publico.http` (nuevo) y en los glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`); las pantallas en `docs/context/architecture-map.md`.
- **Frontend:** sólo variables de tema; 1440 y 390 px; sin token en las llamadas públicas; `encodeURIComponent` en los slugs.

## Foco de revisión

1. **Platillo con una variante agotada y otra disponible:** sale `simple` con la disponible (no `configurable`) (T-01, T-03).
2. **Grupo vinculado sólo a una variante agotada, o grupo incompleto o inactivo:** no vuelve configurable al platillo (T-02, T-03).
3. **Carrito guardado con una variante que ahora es configurable o está agotada:** se quita con el aviso y el total no la cuenta (T-04, T-06).
4. **`sessionStorage` con JSON roto o cantidades fuera de rango (0, 150, "x"):** se ignoran sin romper la página (T-04).
5. **Sucursal que cierra con artículos en el carrito:** controles y "Continuar" deshabilitados, las cantidades se conservan (T-06).

---

### T-01 [RF-02, RF-03]: Tipo público de un platillo

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Menu/TipoPlatilloPublico.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Menu/TipoPlatilloPublicoTests.cs`
- Docs: glosarios (platillo simple, platillo configurable, precio desde)

**Interfaces:**
- Consume: `Variante` (007).
- Produce:
  ```csharp
  abstract record TipoPlatilloPublico
  {
      sealed record Simple(Guid VarianteId, decimal Precio) : TipoPlatilloPublico;
      sealed record Configurable(decimal PrecioDesde) : TipoPlatilloPublico;
      static TipoPlatilloPublico? De(IReadOnlyList<Variante> variantesOfrecidas, bool hayGruposVisibles); // null sin variantes
  }
  ```

- [ ] **Paso 1: Pruebas que fallan** — `"012/RF-03: decide si un platillo es simple o configurable"` (Theory):
  - 1 variante de 45.00 y sin grupos → `Simple(id, 45.00m)`;
  - 2 variantes de 95.00 y 120.00 → `Configurable(95.00m)`;
  - 1 variante con grupos visibles → `Configurable(su precio)`;
  - 0 variantes → `null` (`"012/RF-02: sin variantes ofrecidas no se ofrece"`).
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~012/"` → no compila.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): tipo público de un platillo (T-01)"`.

### T-02 [RF-04]: Vínculos de grupos activos para el menú público

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/IGrupoModificadoresRepository.cs`, `apps/api/src/Restaurante.Infrastructure/Persistencia/GrupoModificadoresRepository.cs`, los dobles en memoria de grupos (Application y WebApi)
- Crear: `apps/api/src/Restaurante.Application/Features/MenuPublico/GruposVisibles.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/MenuPublico/GruposVisiblesTests.cs`, `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/GruposModificadoresIntegracionTests.cs` (se amplía)

**Interfaces:**
- Consume: `GrupoCompleto.Es` (011), `GrupoPlatillo`, `GrupoVariante` (009).
- Produce:
  ```csharp
  sealed record VinculoDeGrupoActivo(Guid? PlatilloId, Guid? VarianteId, GrupoModificadores Grupo, int OpcionesActivas);
  // IGrupoModificadoresRepository: dos consultas sin seguimiento (vínculos de platillo y de variante) de grupos activos
  // no eliminados, con el conteo de opciones activas en la misma consulta.
  Task<IReadOnlyList<VinculoDeGrupoActivo>> ListarVinculosDeGruposActivosAsync(CancellationToken ct);
  static class GruposVisibles
  {
      // platillos y variantes que tienen al menos un grupo visible (activo y completo)
      static (IReadOnlySet<Guid> Platillos, IReadOnlySet<Guid> Variantes) De(IEnumerable<VinculoDeGrupoActivo> vinculos);
  }
  ```

- [ ] **Paso 1: Pruebas que fallan**
  - `"012/RF-04: sólo los grupos activos y completos cuentan como visibles"` (Application): grupo completo vinculado a platillo → en `Platillos`; grupo de mínimo 2 con 1 opción activa → no; vínculo de variante completo → en `Variantes`.
  - Integración `"012/RF-04: lista los vínculos de grupos activos con sus opciones activas"`: grupo inactivo y grupo eliminado no salen; opciones inactivas o eliminadas no cuentan; datos de otro restaurante no salen.
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~012/"` → FAIL.
- [ ] **Paso 3:** implementar (los dobles en memoria también).
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): vínculos de grupos activos para el menú público (T-02)"`.

### T-03 [RF-01, RF-02, RF-03, RF-04, RF-05]: Endpoint público del menú

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/MenuPublico/MenuPublicoDto.cs`, `ObtenerMenuPublico/ObtenerMenuPublicoQuery.cs`, `ObtenerMenuPublicoHandler.cs`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/MenuPublicoController.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/MenuPublico/ObtenerMenuPublicoTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/MenuPublico/MenuPublicoEndpointsTests.cs`, `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/MenuPublicoIntegracionTests.cs`
- Docs: `docs/context/http/menu-publico.http`, glosarios (`MenuPublicoDto`), `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-01, T-02; `IDisponibilidadRepository` (010), `VariantesOfrecidas` (010).
- Produce:
  ```csharp
  sealed record MenuPublicoDto(IReadOnlyList<MenuPublicoCategoriaDto> Categorias);
  sealed record MenuPublicoCategoriaDto(Guid Id, string Nombre, IReadOnlyList<MenuPublicoPlatilloDto> Platillos);
  sealed record MenuPublicoPlatilloDto(Guid Id, string Nombre, string? Descripcion, string Tipo,
      Guid? VarianteId, decimal? Precio, decimal? PrecioDesde);
  sealed record ObtenerMenuPublicoQuery : IRequest<MenuPublicoDto>;
  ```
- `MenuPublicoController`: `[Route("api/r/{slug}/s/{sucursal}")]`, `[HttpGet("menu")]`, `[EndpointAnonimo]`. El handler hace exactamente cinco lecturas: menú, platillos agotados, variantes agotadas y los vínculos de T-02.

- [ ] **Paso 1: Pruebas que fallan**
  - `"012/RF-01: GET sin token devuelve categorías y platillos en orden"` con campos exactos.
  - `"012/RF-02: lo agotado en una sucursal no sale en ella y sí en otra"`; categoría sin platillos a la venta no sale.
  - `"012/RF-03: un platillo con una variante agotada y otra disponible es simple con la disponible"` (Foco 1); con dos disponibles es configurable con el menor precio.
  - `"012/RF-04: un grupo visible lo vuelve configurable; uno incompleto, inactivo o de una variante agotada no"` (Foco 2); la respuesta JSON no contiene `grupos`, `opciones`, `agotado` ni `activo`.
  - `"012/RF-05: restaurante o sucursal inexistentes o inactivos dan 404"` (Theory) y `"012/RNF-01: una sucursal de otro restaurante da 404"`.
  - Integración `"012/RNF-04: el menú público se arma con un número fijo de consultas"`: con 1 y con 10 platillos, el mismo número de comandos SQL (contador con un `DbCommandInterceptor` de prueba).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~012/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `.http`, glosarios y mapa.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): endpoint público del menú de una sucursal (T-03)"`.

### T-04 [RF-11, RF-12, RF-14, RF-15]: Cliente del menú y carrito en el navegador

**Archivos:**
- Crear: `apps/web/src/publico/apiMenu.ts`, `apps/web/src/publico/carrito.ts`
- Test: `apps/web/src/publico/carrito.test.ts`

**Interfaces:**
- Consume: endpoint de T-03; `formatearPrecio` (007).
- Produce:
  ```ts
  type PlatilloPublico = { id; nombre; descripcion: string | null } &
    ({ tipo: 'simple'; varianteId: string; precio: number } | { tipo: 'configurable'; precioDesde: number });
  type MenuPublico = { categorias: { id; nombre; platillos: PlatilloPublico[] }[] };
  claveMenu(slug, sucursal); obtenerMenu(slug, sucursal): Promise<MenuPublico>;   // sin token
  type Carrito = Record<string, number>;   // varianteId → cantidad
  type LineaPedido = { varianteId; nombre; precio: number; cantidad: number };
  MAXIMO_POR_LINEA = 99;
  leerCarrito(slug, sucursal): Carrito; guardarCarrito(slug, sucursal, carrito): void;
  cambiarCantidad(carrito, varianteId, cantidad): Carrito;   // recorta a 0–99; 0 quita la línea
  conciliar(carrito, menu): { lineas: LineaPedido[]; quitadas: string[] };  // en el orden del menú
  totalEnCentavos(lineas): number; contarArticulos(lineas): number; textoArticulos(n): string;
  ```

- [ ] **Paso 1: Pruebas que fallan** (Vitest)
  - `"012/RF-12: suma exacta en centavos"`: 3 × 33.33 → 9999; 0.1 × 3 líneas → 30; `textoArticulos(1)` → `1 artículo`, `(2)` → `2 artículos`.
  - `"012/RF-11: cambiarCantidad no baja de 0 ni sube de 99"`.
  - `"012/RF-14: el carrito se guarda por sucursal"`: lo de `centro` no aparece en `norte`; JSON roto, cantidades 0, 150 o `"x"` → se ignoran (Foco 4); `sessionStorage` que lanza → carrito vacío sin error.
  - `"012/RF-15: conciliar quita lo que ya no es simple o no está a la venta y toma nombre y precio del menú"` (Foco 3).
- [ ] **Paso 2:** `(cd apps/web && npx vitest run src/publico/carrito.test.ts)` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): cliente del menú y carrito en el navegador (T-04)"`.

### T-05 [RF-06, RF-07, RF-08, RF-09, RF-10]: Catálogo en la página de la sucursal
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/MenuSucursal.tsx` (+ `.module.css`), `apps/web/e2e/apiSimuladaMenu.ts`, `apps/web/e2e/menuPublico.spec.ts`
- Modificar: `apps/web/src/publico/SucursalPublicaPagina.tsx` (+ `.module.css`, `.test.tsx`)
- Test: `apps/web/src/publico/MenuSucursal.test.tsx`

**Interfaces:**
- Consume: T-04 (`obtenerMenu`, `claveMenu`), directorio de la 008 (`abierta`, `estado`), `formatearPrecio`.
- Produce `MenuSucursal({ menu, abierta, controles })`: una sección por categoría (`h2` con su nombre) y una tarjeta (`article`) por platillo; `controles(platillo)` es el hueco donde T-06 pondrá `ControlCantidad`.
- Produce `simularMenu(page, slug, sucursal, menu | { estado: 404 | 500 })` y `platilloSimple(...)`/`platilloConfigurable(...)`.
- `SucursalPublicaPagina` quita `MENSAJE_MENU_PRONTO`; con `abierta: false` muestra el `estado` del directorio en un aviso (`role="status"`).

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("012/RF-06: la página de la sucursal muestra el menú por categorías")`: nombre, descripción y `$45.00`; ya no aparece "El menú en línea estará disponible pronto".
  - `test("012/RF-07: un platillo configurable muestra Desde y el aviso, sin cantidad")`.
  - `test("012/RF-08: menú vacío y error de carga")`.
  - `test("012/RF-09: una sucursal cerrada muestra su estado")`.
  - `test("012/RF-10: una sucursal que no está en el directorio vuelve al directorio con el aviso")`.
  - Vitest `MenuSucursal.test.tsx`: `"012/RF-06: tarjetas con nombre, descripción y precio"`, `"012/RF-07: configurable con Desde"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/menuPublico.spec.ts)` → FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `directorio.spec.ts` sigue verde (actualizando sólo lo que dependía del aviso "pronto"); `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): catálogo en la página de la sucursal (T-05)"`.

### T-06 [RF-09, RF-11, RF-12, RF-13, RF-14, RF-15]: Cotizador
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/ControlCantidad.tsx`, `BarraTotal.tsx` (+ `.module.css`)
- Modificar: `apps/web/src/publico/SucursalPublicaPagina.tsx`, `apps/web/e2e/menuPublico.spec.ts`
- Test: `apps/web/src/publico/ControlCantidad.test.tsx`, `BarraTotal.test.tsx`

**Interfaces:**
- Consume: T-04 (`leerCarrito`, `guardarCarrito`, `cambiarCantidad`, `conciliar`, `totalEnCentavos`, `textoArticulos`), T-05.
- Produce `ControlCantidad({ nombre, cantidad, deshabilitado, onCambiar })` y `BarraTotal({ totalCentavos, articulos, puedeContinuar, onContinuar })` (barra `position: sticky`/`fixed` al pie, visible al desplazarse).
- "Continuar" navega a `/r/{slug}/s/{sucursal}/pedido` (la pantalla llega en T-07).

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("012/RF-11: más se detiene en 99 y menos no baja de 0")`.
  - `test("012/RF-12: el total y los artículos se actualizan al momento")`: 3 × $33.33 → `Total a pagar $99.99`, `3 artículos`.
  - `test("012/RF-13: Continuar se habilita con un artículo de $0.00")`.
  - `test("012/RF-09: con la sucursal cerrada los controles y Continuar están deshabilitados")` (Foco 5).
  - `test("012/RF-14: al recargar se conservan las cantidades y otra sucursal no las ve")`.
  - `test("012/RF-15: un platillo guardado que ya no está a la venta se quita con el aviso")` (Foco 3).
  - Vitest: `"012/RF-11: botones con nombre accesible y límites"`, `"012/RF-13: habilitación de Continuar"`.
- [ ] **Paso 2:** FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): cotizador del menú público (T-06)"`.

### T-07 [RF-16, RF-17, RF-18]: Pantalla "Tu pedido"
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/PedidoPagina.tsx` (+ `.module.css`)
- Modificar: `apps/web/src/App.tsx` (ruta `s/:sucursal/pedido`), `apps/web/e2e/menuPublico.spec.ts`
- Test: `apps/web/src/publico/PedidoPagina.test.tsx`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-04, T-06; directorio (008: `whatsApp`), `formatearWhatsApp`/`enlaceWhatsApp`, `EncabezadoPublico`.
- `PedidoPagina` lee el carrito, consulta menú y directorio (mismas claves de caché) y concilia como el menú.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("012/RF-16: Continuar abre Tu pedido con líneas, subtotales y total")`.
  - `test("012/RF-17: Tu pedido ofrece Seguir pidiendo y el WhatsApp de la sucursal")`: al volver, las cantidades siguen.
  - `test("012/RF-18: sin artículos muestra Tu pedido está vacío")` y la redirección si la sucursal no existe.
  - Vitest `PedidoPagina.test.tsx`: `"012/RF-16: subtotal por línea y total"`.
- [ ] **Paso 2:** FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(012): pantalla Tu pedido (T-07)"`.

### T-08 [RF-01, RF-06, RF-12, RF-16]: Prueba de punta a punta del menú público

**Archivos:**
- Crear: `apps/web/e2e-stack/menuPublico.spec.ts`
- Docs: `docs/ONBOARDING.md` (qué cubre la suite completa)

**Interfaces:**
- Consume: todo lo anterior y el arranque de `e2e-stack/disponibilidad.spec.ts`/`directorio.spec.ts`: restaurante `e2e-menu-<marca de tiempo>`, `ADMIN_USERNAME`/`ADMIN_PASSWORD` con el mensaje `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`, `E2E_BASE_URL`.

- [ ] **Paso 1: Prueba que falla** — `test("012/RF-12: el cliente arma un pedido desde el menú público")`:
  1. La plataforma crea el restaurante; el administrador crea una sucursal abierta todo el día, la categoría "Bebidas" con "Agua de jamaica" (una variante de 33.33) y "Pozoles" con "Pozole" (variantes Chico 95.00 y Grande 120.00).
  2. El cliente abre `/r/{slug}`, pulsa "Pedir en línea" y ve ambos platillos; "Pozole" con `Desde $95.00`.
  3. Pulsa 3 veces "Agregar uno de Agua de jamaica" y ve `Total a pagar $99.99` y `3 artículos`.
  4. Pulsa "Continuar" y ve "Tu pedido" con la línea y el total `$99.99`.
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/menuPublico.spec.ts)` → FAIL antes de tener todo desplegado. Si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor.
- [ ] **Paso 3:** ajustar sólo si la prueba revela un fallo real.
- [ ] **Paso 4:** PASS; `comando_e2e_stack` completo → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(012): prueba de punta a punta del menú público (T-08)"`.

## Cobertura RF → tareas

| RF | Tareas |
|---|---|
| RF-01 | T-03, T-08 |
| RF-02 | T-01, T-03 |
| RF-03 | T-01, T-03 |
| RF-04 | T-02, T-03 |
| RF-05 | T-03 |
| RF-06 | T-05, T-08 |
| RF-07 | T-05 |
| RF-08 | T-05 |
| RF-09 | T-05, T-06 |
| RF-10 | T-05 |
| RF-11 | T-04, T-06 |
| RF-12 | T-04, T-06, T-08 |
| RF-13 | T-06 |
| RF-14 | T-04, T-06 |
| RF-15 | T-04, T-06 |
| RF-16 | T-07, T-08 |
| RF-17 | T-07 |
| RF-18 | T-07 |
