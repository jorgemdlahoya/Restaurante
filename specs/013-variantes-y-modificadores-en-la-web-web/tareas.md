---
feature: 013-variantes-y-modificadores-en-la-web-web
estado: borrador
---
# Tareas: Variantes y modificadores en la web (WEB-01b)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que el cliente configure en la web los platillos con variantes o modificadores, con
precio al momento, y que su pedido sea una lista de líneas editable en "Tu pedido".

**Arquitectura:**
- El endpoint público de la 012 (`GET /api/r/{slug}/s/{sucursal}/menu`) amplía sólo los platillos `configurable` con ingredientes, variantes ofrecidas y grupos visibles con sus opciones activas, con una consulta más (opciones de los grupos visibles).
- En el navegador, `seleccion.ts` (puro) concentra las reglas de selección y precio; `carrito.ts` pasa a líneas; `PanelElegir` es el diálogo de configuración; `PedidoPagina` edita las líneas.

**Stack:** .NET 10, MediatR 12.x, EF Core + Npgsql, xUnit, Testcontainers; React + TypeScript +
Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/013-variantes-y-modificadores-en-la-web-web/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Base de patrones:
- 012: `MenuPublicoDto`, `ObtenerMenuPublicoHandler`, `GruposVisibles`, `ListarVinculosDeGruposActivosAsync`, `MenuPublicoIntegracionTests` (contador de comandos), `publico/apiMenu.ts`, `carrito.ts`, `MenuSucursal`, `ControlCantidad`, `BarraTotal`, `SucursalPublicaPagina`, `PedidoPagina`, `e2e/apiSimuladaMenu.ts`, `e2e/menuPublico.spec.ts`, `e2e-stack/menuPublico.spec.ts`.
- 011: `IOpcionModificadorRepository`, `OpcionModificador` (`Orden`, `NombreNormalizado`, `PrecioExtra`, `Activa`).
- 009: `textoRegla`/`tipoGrupo` en `apps/web/src/menu/reglaSeleccion.ts`.

## Restricciones globales

- **Nombres de las pruebas:** `[Fact(DisplayName = "013/RF-NN: …")]`, `it("013/RF-NN: …")`, `test("013/RF-NN: …")`; las de la 012 que haya que tocar conservan su prefijo.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, arranca `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **API (sólo platillos `configurable`; los `simple` quedan exactamente como en la 012):**
  - `ingredientes: string[]` (puede ser vacía);
  - `grupos: Grupo[]` (vinculados al platillo) y `variantes: [{ id, nombre, precio, grupos: Grupo[] }]` (las ofrecidas, en el orden de `VariantesOfrecidas`);
  - `Grupo = { id, nombre, minimo, maximo, esObligatorio, opciones: [{ id, nombre, precioExtra }] }`; grupos por `NombreNormalizado` (ordinal) e `Id`; opciones por `Orden`, `NombreNormalizado` e `Id`;
  - grupo visible: activo, no eliminado y `GrupoCompleto.Es`; sólo opciones activas no eliminadas.
- **Textos de pantalla (exactos):**
  - tarjeta: botón `Elegir` con `aria-label` `Elegir {platillo}`; `{N} en tu pedido`;
  - panel: `role="dialog"` con nombre del platillo; `Incluye: a, b, c`; `Obligatorio`/`Opcional`; regla con `textoRegla`; costo `+$10.00` (nada si es 0); faltantes `Elige {N} más`; cantidad con `Quitar uno` y `Agregar uno`; botones `Agregar al pedido` y `Cerrar`; tope `Llegaste al máximo de 99 de este platillo.`;
  - "Tu pedido": configuración `Variante · Grupo: Opción, Opción · Grupo: Opción` (la variante sólo si el platillo tiene más de una ofrecida; grupos sin opciones elegidas se omiten); botones `Quitar uno de {platillo}`, `Agregar uno de {platillo}` y `Quitar {platillo} del pedido`;
  - aviso de líneas quitadas: `Algunos platillos ya no están disponibles y se quitaron de tu pedido.` (el de la 012).
- **Carrito:** `sessionStorage["carrito:{slug}:{sucursal}"] = { "v": 2, "lineas": [{ "varianteId", "opcionIds" (ordenados), "cantidad" (1–99) }] }`; un objeto de la 012 `{ varianteId: n }` se convierte a líneas sin opciones; clave de línea `varianteId|opcionIds.join(',')`; todo acceso con `try/catch`.
- **Precio:** centavos enteros: `Math.round(precioVariante * 100) + Σ Math.round(precioExtra * 100)`; total `Σ unitario × cantidad`.
- **Art. 5:** `docs/context/http/menu-publico.http`, glosarios y `docs/context/architecture-map.md` se actualizan en la tarea que cambia cada cosa.
- **Frontend:** sólo variables de tema; 1440 y 390 px (panel a pantalla completa en 390); foco atrapado en el panel y devuelto al botón "Elegir".

## Foco de revisión

1. **Mismo grupo vinculado al platillo y a una variante:** imposible por la 009 (vincular al platillo absorbe los de variante), pero si llegara, el grupo aparece una sola vez (en el platillo) (T-02).
2. **Grupo de máximo 3 con 3 elegidas:** las casillas no marcadas quedan deshabilitadas y desmarcar una las habilita (T-05).
3. **Cambiar de Grande (con "Extras") a Chico:** las opciones de "Extras" desaparecen de la selección y del precio; las de "Salsa" (del platillo) se conservan (T-03, T-05).
4. **Agregar 60 + 50 de la misma configuración:** queda en 99 con el aviso; con otra opción, otra línea (T-04, T-05).
5. **Pedido guardado con una opción que el administrador desactivó, o un grupo cuyo mínimo subió:** la línea se quita con el aviso en el menú y en "Tu pedido" (T-04, T-06, T-07).

---

### T-01 [RF-02, RF-03]: Opciones activas de un conjunto de grupos

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/IOpcionModificadorRepository.cs`, `apps/api/src/Restaurante.Infrastructure/Persistencia/OpcionModificadorRepository.cs`, los dobles en memoria de opciones (Application y WebApi)
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/OpcionesModificadorIntegracionTests.cs` (se amplía)

**Interfaces:**
- Produce `Task<IReadOnlyList<OpcionModificador>> ListarActivasDeGruposAsync(IReadOnlyCollection<Guid> grupoIds, CancellationToken ct);` — una consulta sin seguimiento, sólo activas y no eliminadas (filtro global), ordenadas por `GrupoId`, `Orden`, `NombreNormalizado` e `Id`; con la lista vacía no consulta.

- [ ] **Paso 1: Prueba que falla** — integración `"013/RF-02: lista las opciones activas de varios grupos en orden"`: dos grupos con opciones activas, una inactiva, una eliminada y una de otro restaurante; sólo salen las activas del restaurante, en orden; con `[]` devuelve vacío.
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api --filter "Category=Integracion&DisplayName~013/"` → no compila.
- [ ] **Paso 3:** implementar (dobles incluidos).
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): opciones activas de los grupos visibles (T-01)"`.

### T-02 [RF-01, RF-02, RF-03]: Menú público con variantes, grupos y opciones

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/MenuPublico/MenuPublicoDto.cs`, `ObtenerMenuPublico/ObtenerMenuPublicoHandler.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/MenuPublico/ObtenerMenuPublicoTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/MenuPublico/MenuPublicoEndpointsTests.cs`, `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/MenuPublicoIntegracionTests.cs` (se amplían)
- Docs: `docs/context/http/menu-publico.http`, glosarios, `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-01; `VinculoDeGrupoActivo`, `GruposVisibles` (012).
- Produce:
  ```csharp
  sealed record MenuPublicoOpcionDto(Guid Id, string Nombre, decimal PrecioExtra);
  sealed record MenuPublicoGrupoDto(Guid Id, string Nombre, int Minimo, int Maximo, bool EsObligatorio,
      IReadOnlyList<MenuPublicoOpcionDto> Opciones);
  sealed record MenuPublicoVarianteDto(Guid Id, string Nombre, decimal Precio, IReadOnlyList<MenuPublicoGrupoDto> Grupos);
  // MenuPublicoPlatilloDto añade: IReadOnlyList<string>? Ingredientes, IReadOnlyList<MenuPublicoGrupoDto>? Grupos,
  // IReadOnlyList<MenuPublicoVarianteDto>? Variantes  (null en los "simple")
  ```
- El handler hace una lectura más (T-01, con los ids de los grupos visibles); sigue sin consultas por platillo.

- [ ] **Paso 1: Pruebas que fallan**
  - `"013/RF-01: un configurable trae ingredientes, variantes ofrecidas y grupos"` (Application y WebApi, JSON exacto); los `simple` no cambian (`ingredientes`, `grupos` y `variantes` nulos).
  - `"013/RF-02: grupos por nombre y opciones por orden y nombre"`.
  - `"013/RF-03: grupos de variantes agotadas, grupos incompletos y opciones inactivas no salen"`; el JSON no contiene `orden`, `sku`, `agotado` ni `activa`.
  - Integración `"013/RNF-01: el menú de A no trae variantes, grupos ni opciones de B"` y `"013/RNF-04: número fijo de consultas con grupos y opciones"` (1 frente a 10 platillos configurables).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~013/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `.http`, glosarios y mapa.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): menú público con variantes, grupos y opciones (T-02)"`.

### T-03 [RF-06, RF-07, RF-08, RF-09, RF-12, RF-14]: Reglas de selección en el navegador

**Archivos:**
- Modificar: `apps/web/src/publico/apiMenu.ts` (tipos)
- Crear: `apps/web/src/publico/seleccion.ts`
- Test: `apps/web/src/publico/seleccion.test.ts`

**Interfaces:**
- Produce (tipos):
  ```ts
  type OpcionPublica = { id; nombre; precioExtra: number };
  type GrupoPublico = { id; nombre; minimo: number; maximo: number; esObligatorio: boolean; opciones: OpcionPublica[] };
  type VariantePublica = { id; nombre; precio: number; grupos: GrupoPublico[] };
  // PlatilloPublico configurable añade: ingredientes: string[]; grupos: GrupoPublico[]; variantes: VariantePublica[]
  ```
- Produce (`seleccion.ts`):
  ```ts
  gruposQueAplican(p, varianteId): GrupoPublico[];            // los del platillo y luego los de la variante
  faltantes(grupo, opcionIds): number;                         // max(0, minimo − elegidas del grupo)
  seleccionValida(p, varianteId, opcionIds): boolean;          // min ≤ elegidas ≤ max en cada grupo que aplica y ninguna opción ajena
  precioUnitarioCentavos(p, varianteId, opcionIds): number;
  alCambiarVariante(p, opcionIds, nuevaVarianteId): string[];  // conserva sólo las opciones de grupos que siguen aplicando
  textoConfiguracion(p, varianteId, opcionIds): string;        // formato de las restricciones globales
  textoCostoExtra(precioExtra): string;                        // "+$10.00" o ""
  ```

- [ ] **Paso 1: Pruebas que fallan** (Vitest)
  - `"013/RF-07: al cambiar de variante se limpian sólo los grupos de la anterior"` (Foco 3).
  - `"013/RF-08: precio unitario en centavos con extras"`: 120.00 + 10.00 + 0.00 → 13000; 33.33 + 0.01 → 3334.
  - `"013/RF-09: la selección valida mínimos, máximos y opciones ajenas"` y `faltantes`.
  - `"013/RF-14: texto de configuración"`: con una variante ofrecida no se nombra; grupos sin elegidas se omiten.
  - `"013/RF-06: costo extra +$10.00 y nada para 0"`.
- [ ] **Paso 2:** `(cd apps/web && npx vitest run src/publico/seleccion.test.ts)` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): reglas de selección en el navegador (T-03)"`.

### T-04 [RF-10, RF-11, RF-12, RF-13]: Carrito por líneas

**Archivos:**
- Modificar: `apps/web/src/publico/carrito.ts` (+ `carrito.test.ts`), `SucursalPublicaPagina.tsx`, `PedidoPagina.tsx` (sólo para usar la nueva API del carrito sin cambiar lo que se ve)
- Test: `apps/web/src/publico/carrito.test.ts`

**Interfaces:**
- Consume: T-03.
- Produce:
  ```ts
  type LineaCarrito = { varianteId: string; opcionIds: string[]; cantidad: number };
  type LineaPedido = LineaCarrito & { clave: string; platilloId: string; nombre: string; configuracion: string; precioUnitarioCentavos: number };
  leerCarrito(slug, sucursal): LineaCarrito[];   // convierte el formato de la 012
  guardarCarrito(slug, sucursal, lineas): void;
  claveLinea(varianteId, opcionIds): string;
  agregarLinea(lineas, linea): { lineas: LineaCarrito[]; recortada: boolean };
  cambiarCantidadLinea(lineas, clave, cantidad): LineaCarrito[];   // 0 quita
  quitarLinea(lineas, clave): LineaCarrito[];
  conciliar(lineas, menu): { lineas: LineaPedido[]; quitadas: number };
  cantidadDePlatillo(lineasPedido, platilloId): number;
  totalEnCentavos(lineasPedido); contarArticulos(lineasPedido); textoArticulos(n);
  ```
- Un platillo `simple` es una línea con `varianteId` = su variante y `opcionIds` = `[]`.

- [ ] **Paso 1: Pruebas que fallan** (Vitest)
  - `"013/RF-11: convierte el formato de la 012 y guarda en v2"`; JSON roto o líneas inválidas se ignoran.
  - `"013/RF-10: la misma configuración suma con tope 99 y otra crea otra línea"` (Foco 4).
  - `"013/RF-12: total y artículos con extras"`.
  - `"013/RF-13: conciliar quita variante no ofrecida, opción ajena y selección fuera de regla"` (Foco 5).
  - Las pruebas de la 012 de `carrito.test.ts` se adaptan a la nueva API conservando su prefijo y su intención.
- [ ] **Paso 2:** `(cd apps/web && npx vitest run src/publico)` → FAIL.
- [ ] **Paso 3:** implementar y adaptar las dos páginas; las Playwright de la 012 (`e2e/menuPublico.spec.ts`) siguen verdes sin tocarlas.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): carrito por líneas (T-04)"`.

### T-05 [RF-04, RF-05, RF-06, RF-07, RF-08, RF-09, RF-10, RF-16]: Panel "Elegir"
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/PanelElegir.tsx` (+ `.module.css`, `.test.tsx`), `apps/web/e2e/eleccion.spec.ts`
- Modificar: `apps/web/src/publico/MenuSucursal.tsx`, `SucursalPublicaPagina.tsx`, `apps/web/e2e/apiSimuladaMenu.ts` (configurables con ingredientes, variantes y grupos)

**Interfaces:**
- Consume: T-03, T-04.
- Produce `PanelElegir({ platillo, abierta: boolean, estadoSucursal: string, onAgregar(linea: LineaCarrito), onCerrar })`.
- `MenuSucursal` sustituye "Pronto podrás elegirlo en línea" por el botón "Elegir" y "{N} en tu pedido".
- Para los grupos: botones de opción si `minimo === 1 && maximo === 1`; casillas en otro caso.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("013/RF-04: un configurable muestra Elegir y cuántos hay en el pedido")`.
  - `test("013/RF-05: el panel muestra descripción, ingredientes, variantes y se cierra con Escape")`.
  - `test("013/RF-06: grupos con Obligatorio u Opcional, regla y costo extra; al máximo se deshabilitan las casillas")` (Foco 2).
  - `test("013/RF-07: el grupo de la variante Grande aparece y se limpia al volver a Chico")` (Foco 3).
  - `test("013/RF-08: el precio cambia con extras y cantidad")`: Grande 120 + Queso 10, × 2 → `$260.00`.
  - `test("013/RF-09: Agregar al pedido se habilita al cumplir el obligatorio")`, con `Elige 1 más`.
  - `test("013/RF-10: la misma configuración suma y otra crea otra línea; tope 99")` (Foco 4).
  - `test("013/RF-16: con la sucursal cerrada el panel no deja agregar")`.
  - Las pruebas de la 012 que esperaban "Pronto podrás elegirlo en línea" se actualizan en este mismo commit (`012/RF-07` pasa a esperar "Elegir").
  - Vitest `PanelElegir.test.tsx`: `"013/RF-06: botones de opción frente a casillas"`, `"013/RF-09: faltantes junto al grupo"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/eleccion.spec.ts)` → FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `menuPublico.spec.ts` sigue verde; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): panel Elegir (T-05)"`.

### T-06 [RF-11, RF-12, RF-13]: Líneas guardadas en el menú
UI: sí

**Archivos:**
- Modificar: `apps/web/src/publico/SucursalPublicaPagina.tsx`, `apps/web/e2e/eleccion.spec.ts`

**Interfaces:**
- Consume: T-04, T-05.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("013/RF-11: al recargar se conservan las líneas y el formato de la 012 se convierte")`.
  - `test("013/RF-12: la barra suma líneas con extras")`.
  - `test("013/RF-13: una línea con una opción que ya no está se quita con el aviso")` (Foco 5).
- [ ] **Paso 2:** FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): líneas guardadas en el menú (T-06)"`.

### T-07 [RF-13, RF-14, RF-15, RF-16]: "Tu pedido" editable
UI: sí

**Archivos:**
- Modificar: `apps/web/src/publico/PedidoPagina.tsx` (+ `.module.css`, `.test.tsx`), `apps/web/e2e/eleccion.spec.ts`, las pruebas `012/RF-16`–`RF-18` de `apps/web/e2e/menuPublico.spec.ts` sólo si dependen de la tabla anterior
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-04; directorio (008) para `abierta`/`estado`.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("013/RF-14: cada línea muestra su configuración, cantidad, precio y subtotal")`: "Grande · Salsa: Roja · Extras: Queso".
  - `test("013/RF-15: más, menos y quitar recalculan hasta Tu pedido está vacío")`.
  - `test("013/RF-13: Tu pedido avisa de las líneas quitadas")`.
  - `test("013/RF-16: con la sucursal cerrada los botones de cantidad están deshabilitados")`.
  - Vitest `PedidoPagina.test.tsx`: `"013/RF-15: nombres accesibles por línea"`.
- [ ] **Paso 2:** FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(013): Tu pedido editable (T-07)"`.

### T-08 [RF-01, RF-08, RF-10, RF-14]: Prueba de punta a punta de la elección

**Archivos:**
- Crear: `apps/web/e2e-stack/eleccion.spec.ts`
- Docs: `docs/ONBOARDING.md`

**Interfaces:**
- Consume: el arranque de `e2e-stack/menuPublico.spec.ts` (012: plataforma, sucursal abierta, horario que cruza la medianoche), `e2e-stack/opciones.spec.ts` (011: grupos y opciones) y `e2e-stack/modificadores.spec.ts` (009: vínculos); restaurante `e2e-elec-<marca de tiempo>`; `ADMIN_USERNAME`/`ADMIN_PASSWORD` con `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`.

- [ ] **Paso 1: Prueba que falla** — `test("013/RF-10: el cliente configura un platillo y lo ve en Tu pedido")`:
  1. El administrador crea "Pozole" (Chico 95.00, Grande 120.00), el grupo "Salsa" (de 1 a 1, Verde y Roja sin costo) vinculado al platillo y "Extras" (hasta 2, Queso $10.00) vinculado a Grande.
  2. El cliente abre la sucursal, pulsa "Elegir Pozole", elige Grande, Roja y Queso, cantidad 2, ve `$260.00` y pulsa "Agregar al pedido".
  3. Ve `2 artículos` y `$260.00` en la barra, pulsa "Continuar" y ve la línea "Grande · Salsa: Roja · Extras: Queso".
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/eleccion.spec.ts)` → FAIL antes de desplegar. Si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor.
- [ ] **Paso 3:** ajustar sólo si revela un fallo real.
- [ ] **Paso 4:** PASS; `comando_e2e_stack` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(013): prueba de punta a punta de la elección (T-08)"`.

## Cobertura RF → tareas

| RF | Tareas |
|---|---|
| RF-01 | T-02, T-08 |
| RF-02 | T-01, T-02 |
| RF-03 | T-01, T-02 |
| RF-04 | T-05 |
| RF-05 | T-05 |
| RF-06 | T-03, T-05 |
| RF-07 | T-03, T-05 |
| RF-08 | T-03, T-05, T-08 |
| RF-09 | T-03, T-05 |
| RF-10 | T-04, T-05, T-08 |
| RF-11 | T-04, T-06 |
| RF-12 | T-03, T-04, T-06 |
| RF-13 | T-04, T-06, T-07 |
| RF-14 | T-03, T-07, T-08 |
| RF-15 | T-07 |
| RF-16 | T-05, T-07 |
