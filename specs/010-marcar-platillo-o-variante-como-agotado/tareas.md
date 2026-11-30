---
feature: 010-marcar-platillo-o-variante-como-agotado
estado: borrador
---
# Tareas: Marcar platillo o variante como agotado por sucursal (HU-6)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que el personal marque platillos y variantes como agotados en su sucursal, sin
afectar a las demás, y que el dominio sepa qué se ofrece en cada sucursal.

**Arquitectura:**
- Las marcas `PlatilloAgotado` y `VarianteAgotada` son entidades de sucursal (`IEntidadDeSucursal`), en dos tablas. Que exista la fila significa "agotado".
- El filtro global de 003 ya las aísla por restaurante y sucursal, y `MiddlewareContextoSucursal` (004/RF-15) controla el acceso a `/api/r/{slug}/s/{sucursal}/…`.
- `DisponibilidadController` expone el `GET` (cuatro roles de restaurante) y dos `PUT` (sin el cajero).
- `EliminarPlatillo` (006/009) y `EliminarVariante` (007/009) borran las marcas en el mismo guardado.
- Pantalla `/r/{slug}/disponibilidad` con selector de sucursal.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, xUnit, Testcontainers;
React + TypeScript + Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/010-marcar-platillo-o-variante-como-agotado/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Base de patrones:
- 003: `HorarioDia`, `CierreTemporal` y sus repositorios (entidades de sucursal).
- 007: `VariantesALaVenta`, `VarianteDelContexto`.
- 009: `GrupoModificadoresRepository` (`…ParaModificarAsync` con seguimiento), la limpieza en `EliminarPlatilloHandler` y `EliminarVarianteHandler`, `ModificadoresMenuController`.
- 003/004: `SelectorSucursal`, `listarSucursales`, `obtenerMiSesion`.
- `RutaProtegida`.

## Restricciones globales

- **Nombres de las pruebas:** llevan el RF calificado: `[Fact(DisplayName = "010/RF-NN: …")]`, `it("010/RF-NN: …")`, `test("010/RF-NN: …")`. Las de 005–009 que haya que tocar conservan su prefijo.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Se ejecuta a mano en la tarea que la crea. Si `docker info` no responde, arrancar `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **`dotnet`:** anteponer `PATH=/root/.dotnet:$PATH`.
- **Migraciones EF:** desde `apps/api`, `dotnet tool run dotnet-ef -- migrations add <Nombre> --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Roles:**
  - `GET` disponibilidad: `AdministradorGeneral`, `AdministradorSucursal`, `Cocinero`, `Cajero`.
  - `PUT`: los mismos sin `Cajero` (403 `Acceso denegado`).
  - La sucursal la resuelve el middleware: 404 `Sucursal no disponible` para la que no es del personal.
- **Mensajes:**
  - 400: `agotado` y `agotada` → `El estado es obligatorio`; un no booleano → 400 en su campo con `RespuestasProblema.MensajeCuerpoInvalido`.
  - 404: título `No encontrado`, con detalle `Platillo no encontrado` o `Variante no encontrada` (también una variante de un platillo eliminado).
- **API:**
  ```
  DisponibilidadDto { categorias: [{ id, nombre, platillos: [DisponibilidadPlatilloDto] }] }
  DisponibilidadPlatilloDto { id, nombre, agotado, variantes: [{ id, nombre, agotada }] }
  ```
  - Orden: categorías por `orden` y `nombre`; platillos por `orden` y `nombre`; variantes por `precio` y `nombre`.
  - Sólo las categorías activas, sus platillos activos y sus variantes activas. Sin categorías vacías ni platillos sin variantes activas.
  - `PUT …/platillos/{platilloId}` con `{ agotado }` → 200 `DisponibilidadPlatilloDto`.
  - `PUT …/variantes/{varianteId}` con `{ agotada }` → 200 `{ id, agotada }`.
- **Textos de pantalla:**
  - enlace del inicio `Agotados`; título `Agotados`; selector `Sucursal`;
  - botones `Agotado` (cuando está disponible) y `Disponible` (cuando está agotado), y etiqueta `Agotado` en el platillo agotado;
  - variantes de un platillo agotado: `Agotado por el platillo`;
  - buscador `Buscar platillo`;
  - avisos `No hay platillos a la venta en esta sucursal.`, `Ningún platillo coincide con la búsqueda.` y `Sólo el administrador o la cocina pueden cambiar la disponibilidad.`;
  - 404 de la sucursal: `Sucursal no disponible`; un 403 de la acción muestra `No tienes permiso para esta acción.`
- **Art. 5:** endpoints en `docs/context/http/disponibilidad.http` (nuevo) y glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`) en la misma tarea; esquema y pantallas en `docs/context/architecture-map.md`.
- **Frontend:** sólo variables de tema; escritorio 1440 px y móvil 390 px; el token se pasa siempre explícito a `pedirApi`; ids y slugs en las URLs con `encodeURIComponent`.

## Foco de revisión

1. **Agotar en Centro y consultar Norte:** el platillo sale disponible en Norte. Se prueba con EF real y en la API (T-02, T-03, T-04).
2. **Eliminar un platillo agotado en dos sucursales:** se borran las marcas de ambas, no sólo las de la sucursal del contexto. El filtro global de sucursal no debe esconderlas (T-02, T-05).
3. **Marcar agotado dos veces seguidas (doble clic):** 200 las dos veces y una sola fila; la segunda no da 409 ni 500 (T-04).
4. **Un cocinero con dos sucursales:** el selector muestra sólo las suyas y cada una conserva su propio estado (T-06).
5. **Buscar `pozole` con un platillo `Pozole Rojo` y otro `Pózole verde`:** aparecen los dos (T-07).

---

### T-01 [RF-02, RF-03, RF-06]: Marcas de agotado y variantes ofrecidas

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Menu/PlatilloAgotado.cs`, `VarianteAgotada.cs`, `VariantesOfrecidas.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Menu/MarcasAgotadoTests.cs`, `VariantesOfrecidasTests.cs`
- Docs: glosarios (agotado, marca de agotado, variantes ofrecidas)

**Interfaces:**
- Consume: `IEntidadDeSucursal` (003), `VariantesALaVenta.De(Categoria, Platillo, IEnumerable<Variante>)` (007).
- Produce:
  ```csharp
  sealed class PlatilloAgotado : IEntidadDeSucursal { Guid RestauranteId; Guid SucursalId; Guid PlatilloId; DateTimeOffset MarcadoEn; Guid MarcadoPor; }
  sealed class VarianteAgotada : IEntidadDeSucursal { Guid RestauranteId; Guid SucursalId; Guid VarianteId; DateTimeOffset MarcadoEn; Guid MarcadoPor; }
  static Crear(Guid restauranteId, Guid sucursalId, Guid destinoId, Guid marcadoPor, DateTimeOffset marcadoEn) // ambas
  static class VariantesOfrecidas
  {
      static IReadOnlyList<Variante> De(Categoria categoria, Platillo platillo, IEnumerable<Variante> variantes,
          bool platilloAgotado, IReadOnlySet<Guid> variantesAgotadas);
  }
  ```
  Las marcas tienen constructor privado para EF.

- [ ] **Paso 1: Pruebas que fallan**
  - `"010/RF-02: una marca de platillo guarda sucursal, platillo, usuario y fecha"` y `"010/RF-03: una marca de variante guarda sucursal, variante, usuario y fecha"`.
  - `"010/RF-06: calcula las variantes ofrecidas en la sucursal"` (Theory). Casos:
    - todo disponible → las de `VariantesALaVenta`, ordenadas por precio;
    - una variante agotada → no sale;
    - platillo agotado → ninguna;
    - platillo inactivo sin agotados → ninguna;
    - categoría inactiva → ninguna;
    - una variante inactiva y otra agotada → sólo la restante.
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~010/"` → no compila.
- [ ] **Paso 3:** implementar en `Restaurante.Domain/Menu`.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): marcas de agotado y variantes ofrecidas (T-01)"`.

### T-02 [RF-01, RF-07]: Persistencia de la disponibilidad

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IDisponibilidadRepository.cs`, `apps/api/src/Restaurante.Application/Features/Disponibilidad/MenuSucursal.cs`
- Crear: `apps/api/src/Restaurante.Infrastructure/Persistencia/PlatilloAgotadoConfiguration.cs`, `VarianteAgotadaConfiguration.cs`, `DisponibilidadRepository.cs`
- Modificar: `RestauranteDbContext.cs` (dos `DbSet`), `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs`
- Crear: migración `Disponibilidad`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/DisponibilidadIntegracionTests.cs`
- Docs: `docs/context/architecture-map.md` (las dos tablas)

**Interfaces:**
- Consume: T-01; `Categoria`, `Platillo`, `Variante`; `IContextoRestaurante`.
- Produce `sealed record MenuSucursal(IReadOnlyList<Categoria> Categorias, IReadOnlyList<Platillo> Platillos, IReadOnlyList<Variante> Variantes)`, con las categorías activas, sus platillos activos y sus variantes activas, sin eliminados.
- Produce `IDisponibilidadRepository`:
  ```csharp
  Task<MenuSucursal> CargarMenuALaVentaAsync(CancellationToken ct);                 // 3 consultas AsNoTracking
  Task<IReadOnlySet<Guid>> ListarPlatillosAgotadosAsync(CancellationToken ct);      // de la sucursal del contexto
  Task<IReadOnlySet<Guid>> ListarVariantesAgotadasAsync(CancellationToken ct);      // de la sucursal del contexto
  Task<PlatilloAgotado?> ObtenerPlatilloAgotadoAsync(Guid platilloId, CancellationToken ct);   // con seguimiento
  Task<VarianteAgotada?> ObtenerVarianteAgotadaAsync(Guid varianteId, CancellationToken ct);   // con seguimiento
  Task<IReadOnlyList<PlatilloAgotado>> ListarMarcasDePlatilloParaModificarAsync(Guid platilloId, CancellationToken ct);
  Task<IReadOnlyList<VarianteAgotada>> ListarMarcasDeVariantesParaModificarAsync(IReadOnlyCollection<Guid> varianteIds, CancellationToken ct);
  void Agregar(PlatilloAgotado marca);
  void Agregar(VarianteAgotada marca);
  void Quitar(PlatilloAgotado marca);
  void Quitar(VarianteAgotada marca);
  Task GuardarCambiosAsync(CancellationToken ct);
  ```
- Los dos `…ParaModificarAsync` devuelven las marcas de **todas** las sucursales del restaurante: `IgnoreQueryFilters()` más `Where(RestauranteId == contexto)`, con seguimiento (Foco 2).
- Esquema del diseño:
  - claves primarias `pk_platillos_agotados (sucursal_id, platillo_id)` y `pk_variantes_agotadas (sucursal_id, variante_id)`;
  - índices `ix_platillos_agotados_platillo` e `ix_variantes_agotadas_variante`;
  - claves foráneas `Restrict` a `restaurantes`, `sucursales`, `platillos`/`variantes` y `usuarios` (`marcado_por`).
- `GuardarCambiosAsync` no traduce errores: la idempotencia se garantiza comprobando antes de agregar (T-04). Una carrera que acabe en violación de clave primaria queda fuera de alcance.

- [ ] **Paso 1: Pruebas de integración que fallan**
  - `"010/RF-01: el menú a la venta excluye inactivos y eliminados"`:
    - una categoría inactiva con platillos, un platillo inactivo, una variante inactiva y una eliminada no salen;
    - la categoría de otro restaurante no sale.
  - `"010/RF-01: las marcas se aíslan por sucursal"`: marcar en Centro → `ListarPlatillosAgotadosAsync` con el contexto en Norte vacío y en Centro, con el platillo (Foco 1).
  - `"010/RF-07: las marcas para modificar incluyen todas las sucursales del restaurante y no otras"`: marcas en Centro y Norte del restaurante A, y una en el B. Con el contexto en Centro de A, el método devuelve las 2 de A. Quitarlas y guardar las borra de la base, comprobado con un `DbContext` nuevo (Foco 2).
  - `"010/RF-02: una marca repetida viola la clave primaria"` (SQL o EF directo) y la clave foránea a `usuarios` se exige.
  - Las pruebas de integración de 003–009 siguen en verde.
- [ ] **Paso 2:** `dotnet test apps/api --filter "Category=Integracion&DisplayName~010/"` → no compila.
- [ ] **Paso 3:** implementar; `dotnet tool run dotnet-ef -- migrations add Disponibilidad …`; registrar el repositorio.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): persistencia de la disponibilidad por sucursal (T-02)"`.

### T-03 [RF-01, RF-05]: Consultar la disponibilidad de una sucursal

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Disponibilidad/DisponibilidadDto.cs`, `ObtenerDisponibilidad/*`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/DisponibilidadController.cs`
- Crear: dobles `DisponibilidadRepositoryEnMemoria` en `apps/api/tests/Restaurante.Application.Tests/Dobles/` y `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/`. Leen la sucursal de `IContextoSucursal`, imitan la semántica de T-02 (incluido `…ParaModificar` de todas las sucursales) y se exponen como `FabricaApi.Disponibilidad`.
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Disponibilidad/ObtenerDisponibilidadTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Disponibilidad/DisponibilidadEndpointsTests.cs`
- Docs: `docs/context/http/disponibilidad.http` (nuevo), glosarios (`DisponibilidadDto`)

**Interfaces:**
- Consume: T-02; `IContextoSucursal`.
- Produce:
  ```csharp
  sealed record DisponibilidadVarianteDto(Guid Id, string Nombre, bool Agotada);
  sealed record DisponibilidadPlatilloDto(Guid Id, string Nombre, bool Agotado, IReadOnlyList<DisponibilidadVarianteDto> Variantes);
  sealed record DisponibilidadCategoriaDto(Guid Id, string Nombre, IReadOnlyList<DisponibilidadPlatilloDto> Platillos);
  sealed record DisponibilidadDto(IReadOnlyList<DisponibilidadCategoriaDto> Categorias);
  ObtenerDisponibilidadQuery : IRequest<DisponibilidadDto>
  static DisponibilidadPlatilloDto DisponibilidadPlatilloDto.Desde(Platillo, IEnumerable<Variante> activas, bool agotado, IReadOnlySet<Guid> variantesAgotadas)
  ```
  T-04 reutiliza `DisponibilidadPlatilloDto.Desde`.
- Produce `DisponibilidadController`:
  - `[Route("api/r/{slug}/s/{sucursal}/disponibilidad")]`;
  - `GET` con `[RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero, Rol.Cajero)]` → 200.

- [ ] **Paso 1: Pruebas que fallan**
  - `"010/RF-01: arma el árbol en el orden del menú con agotado y agotada"` (handler):
    - dos categorías con orden invertido respecto del nombre;
    - variantes por precio;
    - un platillo agotado y una variante agotada;
    - una categoría sin platillos a la venta no sale, y tampoco un platillo sin variantes activas.
  - `"010/RF-01: GET devuelve la disponibilidad de la sucursal de la ruta"`: Centro con un agotado y Norte sin él (RNF-01).
  - `"010/RF-05: GET lo pueden consultar los cuatro roles de restaurante"` (Theory: general, sucursal, cocinero, cajero → 200).
  - `"010/RF-05: el personal de Centro recibe 404 en Norte"` → `Sucursal no disponible`.
  - `"010/RNF-01: no se consulta la disponibilidad de una sucursal de otro restaurante"` → 404.
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api --filter "DisplayName~010/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `.http` y glosarios.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): consultar la disponibilidad de una sucursal (T-03)"`.

### T-04 [RF-02, RF-03, RF-04, RF-05, RF-08]: Marcar platillo o variante como agotado

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Disponibilidad/CambiarDisponibilidadPlatillo/*`, `CambiarDisponibilidadVariante/*`, `MensajesDisponibilidad.cs`
- Modificar: `DisponibilidadController.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Disponibilidad/CambiarDisponibilidadTests.cs`, `DisponibilidadEndpointsTests.cs`
- Docs: `disponibilidad.http`, glosarios

**Interfaces:**
- Consume: T-01..T-03; `IPlatilloRepository`, `MensajesPlatillo.NoEncontrado` (006); `IVarianteRepository.ListarPorPlatilloAsync`, `VarianteDelContexto.ObtenerAsync` (007); `IUsuarioActual.Id`, `IContextoRestaurante`, `IContextoSucursal`, `IReloj`.
- Produce los comandos:
  ```csharp
  CambiarDisponibilidadPlatilloCommand(Guid PlatilloId, bool? Agotado) : IRequest<DisponibilidadPlatilloDto>
  CambiarDisponibilidadVarianteCommand(Guid VarianteId, bool? Agotada) : IRequest<DisponibilidadVarianteEstadoDto>
  sealed record DisponibilidadVarianteEstadoDto(Guid Id, bool Agotada)
  ```
  Validan con FluentValidation (`El estado es obligatorio`).
- Orden en ambos:
  1. 400.
  2. Destino: 404 del platillo no eliminado, o de la variante con `VarianteDelContexto`.
  3. Si se pide `true` y no hay marca, `Agregar(Crear(...))`; si se pide `false` y hay marca, `Quitar`. En cualquier otro caso no hace nada.
  4. Guardar una vez (o ninguna si no hubo cambio).
  5. Responder el estado resultante. La respuesta de platillo incluye sus variantes activas con su `agotada`.
- Produce los endpoints `PUT platillos/{platilloId:guid}` (`{ agotado }`) y `PUT variantes/{varianteId:guid}` (`{ agotada }`), ambos con `[RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cocinero)]` → 200.

- [ ] **Paso 1: Pruebas que fallan**
  - `"010/RF-02: agotar y volver a disponible un platillo en la sucursal"`: la marca guarda `MarcadoPor` del usuario actual y `MarcadoEn` del reloj.
  - `"010/RF-02: marcar agotado dos veces responde 200 y deja una sola marca"` y `"010/RF-02: marcar disponible algo disponible no falla"` (Foco 3).
  - `"010/RF-03: agotar y volver a disponible una variante"`, con la misma idempotencia.
  - `"010/RF-04: agotado ausente o no booleano da 400"` (Theory con `{}`, `{"agotado":"si"}` y `{"agotado":"true"}`; lo mismo en `agotada`).
  - `"010/RF-04: platillo o variante inexistentes, eliminados o de otro restaurante dan 404"` (Theory), incluida una variante de un platillo eliminado → `Variante no encontrada`.
  - `"010/RF-05: el cajero recibe 403 en los PUT"`; `"010/RF-05: general, administrador de sucursal y cocinero pueden marcar"`; `"010/RF-05: el cocinero de Centro recibe 404 en Norte"`.
  - `"010/RNF-01: agotar en Centro no agota en Norte"` (PUT en Centro, GET en Norte).
  - `"010/RF-08: lo agotado sigue agotado al día siguiente"`: con el reloj adelantado 1 día, el GET sigue con `agotado: true`.
- [ ] **Paso 2:** el filtro de T-03 → FAIL.
- [ ] **Paso 3:** implementar; `.http` y glosarios.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): marcar platillo o variante como agotado (T-04)"`.

### T-05 [RF-07]: Limpieza de marcas al eliminar

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/Platillos/EliminarPlatillo/EliminarPlatilloHandler.cs`, `apps/api/src/Restaurante.Application/Features/Variantes/EliminarVariante/EliminarVarianteHandler.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Platillos/EliminarPlatilloTests.cs` y `Variantes/EliminarVarianteTests.cs` (se amplían), `DisponibilidadEndpointsTests.cs`, `DisponibilidadIntegracionTests.cs` (se amplía)

**Interfaces:**
- Consume: T-02 (`ListarMarcasDePlatilloParaModificarAsync`, `ListarMarcasDeVariantesParaModificarAsync`, `Quitar`).
- Cambia los handlers: inyectan `IDisponibilidadRepository` y, antes del guardado único que ya hacen (DbContext compartido), quitan las marcas del platillo y de las variantes que se eliminan. En `EliminarVariante`, después de la comprobación de la única variante.

- [ ] **Paso 1: Pruebas que fallan**
  - `"010/RF-07: eliminar un platillo borra sus marcas y las de sus variantes en todas las sucursales"` (handler y endpoint) (Foco 2).
  - `"010/RF-07: eliminar una variante borra sus marcas"`. Si es la única variante, se mantiene el 409 de 007 y las marcas siguen.
  - Integración `"010/RF-07: eliminar un platillo agotado en dos sucursales borra las marcas en la base"`, comprobado con un `DbContext` nuevo.
  - Las pruebas de eliminación de 006, 007 y 009 siguen en verde con su prefijo; se actualizan sus constructores.
- [ ] **Paso 2:** el filtro de T-03 (y `Category=Integracion&DisplayName~010/RF-07`) → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): limpieza de marcas de agotado al eliminar (T-05)"`.

### T-06 [RF-09, RF-10, RF-13, RF-14]: Pantalla de agotados con selector de sucursal
UI: sí

**Archivos:**
- Crear: `apps/web/src/disponibilidad/api.ts`, `DisponibilidadPagina.tsx` (+ `.module.css`), `ListaDisponibilidad.tsx` (+ `.module.css`)
- Crear: `apps/web/e2e/apiSimuladaDisponibilidad.ts`, `apps/web/e2e/disponibilidad.spec.ts`
- Modificar: `apps/web/src/App.tsx` (ruta `disponibilidad`), `apps/web/src/restaurante/InicioRestaurante.tsx` (enlace `Agotados` para los cuatro roles de restaurante)
- Test: `apps/web/src/disponibilidad/ListaDisponibilidad.test.tsx`, `DisponibilidadPagina.test.tsx`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: endpoints de T-03; `listarSucursales` (003) para el administrador general; `obtenerMiSesion`/`claveMiSesion` (004) para el resto; `useSesion().sesion.sucursalActiva`; `RutaProtegida`.
- Produce `api.ts`:
  ```ts
  type DisponibilidadVariante = { id; nombre; agotada }
  type DisponibilidadPlatillo = { id; nombre; agotado; variantes: DisponibilidadVariante[] }
  type DisponibilidadCategoria = { id; nombre; platillos: DisponibilidadPlatillo[] }
  type Disponibilidad = { categorias: DisponibilidadCategoria[] }
  claveDisponibilidad(slug, sucursal)
  obtenerDisponibilidad(token, slug, sucursal)
  ```
  T-07 añade a este archivo las funciones de cambio.
- Produce `ListaDisponibilidad({ disponibilidad, puedeCambiar, onCambiarPlatillo?, onCambiarVariante? })`. En T-06 los botones se pintan, pero T-07 los conecta.
- Produce `simularDisponibilidad(page, slug, porSucursal: Record<string, Disponibilidad>)`, con estado: GET por sucursal y 404 `Sucursal no disponible` para las que no estén. Registra las peticiones; T-07 le añade los PUT.

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("010/RF-09: el inicio enlaza a Agotados y el general elige entre todas las sucursales")`: selector con `Centro` y `Norte`; al cambiar, se ve el estado de cada una.
  - `test("010/RF-09: con una sola sucursal se muestra su nombre sin selector")` (cocinero de Centro).
  - `test("010/RF-10: muestra categorías, platillos y variantes con su estado")`: incluye `Agotado por el platillo` y la etiqueta `Agotado`.
  - `test("010/RF-10: una sucursal sin nada a la venta muestra el aviso")`.
  - `test("010/RF-13: el cajero ve los estados sin botones y el aviso")`.
  - `test("010/RF-14: si la API responde 404 se ve Sucursal no disponible")`.
  - Vitest `ListaDisponibilidad.test.tsx`:
    - `"010/RF-10: botón Agotado en lo disponible y Disponible en lo agotado"`;
    - `"010/RF-10: las variantes de un platillo agotado no tienen botón"`;
    - `"010/RF-13: sin permiso no hay botones"`.
  - `DisponibilidadPagina.test.tsx`: `"010/RF-09: arranca en la sucursal activa de la sesión"` (Foco 4).
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/disponibilidad.spec.ts)` → FAIL; se hace commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): pantalla de agotados con selector de sucursal (T-06)"`.

### T-07 [RF-11, RF-12]: Cambiar disponibilidad y buscar platillo
UI: sí

**Archivos:**
- Crear: `apps/web/src/disponibilidad/buscarPlatillos.ts`
- Modificar: `apps/web/src/disponibilidad/api.ts`, `ListaDisponibilidad.tsx`, `DisponibilidadPagina.tsx`, `apps/web/e2e/apiSimuladaDisponibilidad.ts`, `apps/web/e2e/disponibilidad.spec.ts`
- Test: `apps/web/src/disponibilidad/buscarPlatillos.test.ts`, `ListaDisponibilidad.test.tsx`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: endpoints de T-04; T-06.
- Produce, en `api.ts`:
  ```ts
  cambiarDisponibilidadPlatillo(token, slug, sucursal, platilloId, agotado): Promise<DisponibilidadPlatillo>
  cambiarDisponibilidadVariante(token, slug, sucursal, varianteId, agotada): Promise<{ id; agotada }>
  ```
  Al responder, `setQueryData` sobre `claveDisponibilidad` reemplaza el platillo o la variante. Si falla, el estado no cambia y se muestra el aviso con `mensajeError`.
- Produce, en `buscarPlatillos.ts`:
  ```ts
  normalizar(texto: string): string // minúsculas, sin acentos (NFD sin marcas)
  filtrarPorNombre(categorias: DisponibilidadCategoria[], texto: string): DisponibilidadCategoria[]
  // conserva sólo las categorías con algún platillo que coincide
  ```

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("010/RF-11: agotar un platillo y volverlo disponible sin confirmación")`: comprueba los cuerpos de los PUT y que no hay diálogo.
  - `test("010/RF-11: agotar sólo una variante")`.
  - `test("010/RF-11: si la API falla se ve el aviso y el estado no cambia")` (403 → `No tienes permiso para esta acción.`).
  - `test("010/RF-12: buscar filtra por nombre sin acentos y avisa si no hay coincidencias")`, con `Pozole Rojo` y `Pózole verde` (Foco 5).
  - Vitest:
    - `buscarPlatillos.test.ts` `"010/RF-12: normaliza mayúsculas y acentos"` y `"010/RF-12: conserva la categoría de cada coincidencia"`;
    - `ListaDisponibilidad.test.tsx` `"010/RF-11: al pulsar llama con el valor contrario"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/disponibilidad.spec.ts)` → FAIL en las nuevas; se hace commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(010): cambiar disponibilidad y buscar platillo (T-07)"`.

### T-08 [RF-01, RF-02, RF-05]: Prueba de punta a punta de los agotados

**Archivos:**
- Crear: `apps/web/e2e-stack/disponibilidad.spec.ts`
- Docs: `docs/ONBOARDING.md` (qué cubre la suite completa)

**Interfaces:**
- Consume: todo lo anterior y el arranque de `e2e-stack/usuarios.spec.ts` y `variantes.spec.ts`: restaurante `e2e-agot-<marca de tiempo>`, `ADMIN_USERNAME`/`ADMIN_PASSWORD` con el mensaje `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`, `E2E_BASE_URL`.

- [ ] **Paso 1: Prueba que falla**
  - `test("010/RF-02: agotar un platillo en una sucursal no lo agota en otra")`. Flujo:
    1. La plataforma crea el restaurante con su administrador.
    2. El administrador crea las sucursales `Centro` y `Norte` (WhatsApp únicos derivados de la marca de tiempo), una categoría y un platillo con precio.
    3. Crea un cocinero asignado sólo a `Norte`.
    4. En `Agotados`, con `Centro`, pulsa `Agotado` en el platillo.
    5. En un contexto de navegador nuevo, el cocinero inicia sesión, abre `Agotados` y ve `Norte` (sin selector) con el platillo disponible.
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/disponibilidad.spec.ts)` → FAIL antes de tener todo desplegado. Si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor.
- [ ] **Paso 3:** ajustar lo necesario, sólo si la prueba revela un fallo real del sistema.
- [ ] **Paso 4:** el mismo comando → PASS; `comando_e2e_stack` completo → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(010): prueba de punta a punta de los agotados (T-08)"`.

## Cobertura RF → tareas

| RF | Tareas | RF | Tareas |
|---|---|---|---|
| RF-01 | T-02, T-03, T-08 | RF-08 | T-04 |
| RF-02 | T-01, T-04, T-08 | RF-09 | T-06 |
| RF-03 | T-01, T-04 | RF-10 | T-06 |
| RF-04 | T-04 | RF-11 | T-07 |
| RF-05 | T-03, T-04, T-08 | RF-12 | T-07 |
| RF-06 | T-01 | RF-13 | T-06 |
| RF-07 | T-02, T-05 | RF-14 | T-06 |

- RNF-01 → T-02, T-03, T-04.
- RNF-02 → T-02 (`CargarMenuALaVentaAsync` en tres consultas) y T-03.
- RNF-03 → proyectos `escritorio`/`movil` (T-06, T-07).
- RNF-04 → migración aditiva (T-02); las pruebas de 005–009 siguen en verde (T-05).
