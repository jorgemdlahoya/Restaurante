---
feature: 009-grupos-de-modificadores-reutilizables-hu
estado: borrador
---
# Tareas: Grupos de modificadores reutilizables (HU-4)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que el administrador general mantenga un catálogo de grupos de modificadores con su
regla de selección y los vincule a un platillo entero o a una variante, sabiendo cuántos platillos
usa cada grupo y sin poder eliminar uno en uso.

**Arquitectura:**
- `GrupoModificadores` es una entidad del restaurante (`IEntidadDeRestaurante`, `IEliminable`).
- Los vínculos `GrupoPlatillo` y `GrupoVariante` son entidades del restaurante sin borrado lógico, en dos tablas.
- Hay dos controladores, `GruposModificadoresController` (catálogo) y `ModificadoresMenuController` (vínculos y consultas), sólo para `administrador_general`.
- `EliminarPlatillo` (006) y `EliminarVariante` (007) borran los vínculos en el mismo guardado.
- Pantallas `/r/{slug}/menu/modificadores` y `/r/{slug}/menu/platillos/{platilloId}/modificadores`, con el patrón de las de 005–007.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, xUnit, Testcontainers;
React + TypeScript + Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/009-grupos-de-modificadores-reutilizables-hu/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Base de patrones:
- **007:** `Variante`, `VarianteRepository`, `VarianteDelContexto`, `VariantesController`, `VariantesPagina`, `FormularioVariante`, `e2e/apiSimuladaVariantes.ts`.
- **006:** `PlatillosPagina`, `EliminarPlatilloHandler`.
- **005:** `ConflictoCamposException`, `mensajeError.ts`, `DialogoConfirmacion`.
- **004:** `UsuarioSucursal`, la entidad de unión con `IEntidadDeRestaurante`.

## Restricciones globales

- **Nombres de las pruebas:** llevan el RF calificado: `[Fact(DisplayName = "009/RF-NN: …")]`, `it("009/RF-NN: …")`, `test("009/RF-NN: …")`. Las pruebas de 005–008 que haya que tocar conservan su prefijo.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Se ejecuta a mano en la tarea que la crea (con Docker encendido; `dockerd` si hace falta).
- **`dotnet`:** anteponer `PATH=/root/.dotnet:$PATH`.
- **Migraciones EF:** desde `apps/api`, `dotnet tool run dotnet-ef -- migrations add <Nombre> --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Formatos (RF-02):**
  - Nombre de 1 a 24 caracteres (UTF-16) tras `Trim()`, normalizado con `Trim().ToLowerInvariant()` y único entre grupos no eliminados del restaurante.
  - `minimo` entero de 0 a 10 y `maximo` entero de 1 a 10, con `minimo <= maximo`. Ambos son números JSON estrictos (`[JsonNumberHandling(Strict)]`, `int?`). Un texto o un decimal da 400 en su campo con `RespuestasProblema.MensajeCuerpoInvalido`.
- **Mensajes 400:**
  - `nombre`: `El nombre es obligatorio`, `El nombre no puede superar 24 caracteres`.
  - `minimo`: `El mínimo es obligatorio`, `El mínimo debe estar entre 0 y 10`, `El mínimo no puede ser mayor que el máximo`.
  - `maximo`: `El máximo es obligatorio`, `El máximo debe estar entre 1 y 10`.
  - `activo`: `El estado es obligatorio`.
  - `grupoId`: `El grupo es obligatorio`.
- **409 con campo:** `nombre: ["Ya existe un grupo con ese nombre"]` (`ConflictoCamposException`).
- **409 sin campo:** título `Conflicto` (`ConflictoException`). Detalles:
  - `El grupo está en uso: desvincúlalo primero o desactívalo`
  - `El grupo ya está vinculado`
  - `El grupo ya aplica a todo el platillo`
- **404:** título `No encontrado`. Detalles: `Grupo no encontrado`, `Platillo no encontrado`, `Variante no encontrada`, `Vínculo no encontrado`. Nunca 403 por otro restaurante.
- **403:** `Acceso denegado`.
- **API:**
  - `GrupoModificadoresDto { id, nombre, minimo, maximo, esObligatorio, activo, platillosQueLoUsan }`. El catálogo se ordena por `nombre` y luego `id`, sin paginar.
  - `GruposDePlatilloDto { platillo: GrupoModificadoresDto[], variantes: [{ varianteId, nombre, grupos: GrupoModificadoresDto[] }] }`.
  - Los vínculos se ordenan por `vinculadoEn` y luego `grupoId`.
- **Textos de pantalla:**
  - Enlace del inicio `Modificadores`; título `Grupos de modificadores`; botón `Nuevo grupo`.
  - Columnas `Nombre`, `Regla`, `Tipo`, `Platillos`, `Estado`, `Acciones`.
  - Reglas `Elige N`, `Hasta N`, `Elige N a M`; tipos `Obligatorio` y `Opcional`; estados `Activo` e `Inactivo`.
  - Acciones `Editar`, `Desactivar`/`Activar`, `Eliminar`.
  - Aviso sin grupos `Todavía no hay grupos de modificadores.`
  - Campos `Nombre`, `Mínimo`, `Máximo`; contador `N/24`.
  - Aviso de edición `Este grupo lo usan N platillos: el cambio aplica a todos.` (con N = 1: `Este grupo lo usa 1 platillo: el cambio aplica a todos.`).
  - Confirmación `¿Eliminar {nombre}?`.
  - Acción de platillo `Modificadores`; título `Modificadores de {platillo}`; enlace `Platillos de {categoría}`.
  - Sección `Todo el platillo` y una sección por variante con su nombre.
  - Botones `Desvincular` y `Agregar grupo`; selectores `Grupo` y `Aplicar a` (opción `Todo el platillo` y una por variante).
  - Aviso sin grupos en una sección `Sin grupos.`
  - `Platillo no encontrado` con el enlace `Categorías`.
  - Un 403 muestra `No tienes permiso para esta acción.`
- **Art. 5:** todo endpoint nuevo o cambiado actualiza `docs/context/http/modificadores.http` (nuevo) y los glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`) en la misma tarea. El esquema y las pantallas se documentan en `docs/context/architecture-map.md`.
- **Frontend:** sólo variables de tema; escritorio 1440 px y móvil 390 px; el token se pasa siempre explícito a `pedirApi`; ids en las URLs con `encodeURIComponent`.

## Foco de revisión

1. **Grupo vinculado a un platillo y a una de sus variantes, desde varias rutas:** `platillosQueLoUsan` cuenta 1, no 2 (T-02, T-03).
2. **Eliminar un platillo cuyas variantes tienen vínculos:** los vínculos desaparecen de la base y el grupo se puede eliminar después. Debe probarse con EF real y seguimiento de cambios, porque `AsNoTracking` ya rompió una cascada en 007 (T-02, T-06).
3. **Vincular al platillo un grupo que ya está en dos de sus variantes:** quedan un vínculo de platillo y cero de variante, en un solo guardado (T-05).
4. **`minimo: 1.5` o `"2"` en el cuerpo:** 400 en `minimo`, sin redondear (T-03).
5. **Editar un grupo que usa un solo platillo:** el aviso va en singular (T-07).

---

### T-01 [RF-02, RF-04, RF-07]: Entidades del grupo y regla de selección

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Menu/GrupoModificadores.cs`, `DatosGrupoModificadores.cs`, `ReglaSeleccion.cs`, `GrupoPlatillo.cs`, `GrupoVariante.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Menu/GrupoModificadoresTests.cs`, `ReglaSeleccionTests.cs`, `VinculosGrupoTests.cs`
- Docs: glosarios (grupo de modificadores, regla de selección, mínimo y máximo, obligatorio u opcional, vínculo de grupo)

**Interfaces:**
- Consume: `IEntidadDeRestaurante`, `IEliminable`.
- Produce: `sealed record DatosGrupoModificadores(string Nombre, int Minimo, int Maximo)`.
- Produce: `ReglaSeleccion`, única fuente de la regla para el dominio y el validador:
  ```csharp
  static class ReglaSeleccion
  {
      const int Tope = 10;
      // Errores por campo ("minimo", "maximo") con los mensajes de las restricciones globales.
      // "El mínimo no puede ser mayor que el máximo" sólo se informa si los dos están en rango.
      static IReadOnlyDictionary<string, IReadOnlyList<string>> Errores(int? minimo, int? maximo);
  }
  ```
- Produce: `GrupoModificadores : IEntidadDeRestaurante, IEliminable`:
  - `const int LongitudMaximaNombre = 24`.
  - Métodos:
    ```csharp
    static GrupoModificadores Crear(Guid restauranteId, DatosGrupoModificadores datos, DateTimeOffset creadoEn);
    void Editar(DatosGrupoModificadores datos);
    void Activar();
    void Desactivar();
    void Eliminar(DateTimeOffset ahora);
    static string NormalizarNombre(string nombre); // Trim().ToLowerInvariant()
    ```
  - Propiedades `Id`, `RestauranteId`, `Nombre`, `NombreNormalizado`, `Minimo`, `Maximo`, `Activo` (empieza en `true`), `CreadoEn` y `EliminadaEn`. Además, `bool EsObligatorio => Minimo > 0`.
  - Valida todo antes de asignar y lanza `ArgumentException`. Constructor privado para EF.
  - **Diferencia con el diseño:** el diseño dice `EliminadoEn`/`eliminado_en`, pero `IEliminable` exige `EliminadaEn` y el filtro global depende de ella. Se usa `EliminadaEn` (columna `eliminada_en`), igual que `Platillo`.
- Produce los vínculos, ambos `sealed` e `IEntidadDeRestaurante`:
  ```csharp
  GrupoPlatillo  { Guid RestauranteId; Guid GrupoId; Guid PlatilloId; DateTimeOffset VinculadoEn; }
  GrupoVariante  { Guid RestauranteId; Guid GrupoId; Guid VarianteId; DateTimeOffset VinculadoEn; }
  static Crear(Guid restauranteId, Guid grupoId, Guid destinoId, DateTimeOffset vinculadoEn)
  ```

- [ ] **Paso 1: Pruebas que fallan**
  - `"009/RF-02: un grupo nuevo está activo y con el nombre recortado"`: `Crear(rid, new("  Picoso ", 0, 1), t)` da `Nombre == "Picoso"`, `NombreNormalizado == "picoso"`, `Activo` y `EliminadaEn == null`.
  - `"009/RF-02: valida mínimo y máximo"` (Theory sobre `ReglaSeleccion.Errores`):
    - `(null, 1)` → `minimo: El mínimo es obligatorio`.
    - `(0, null)` → `maximo: El máximo es obligatorio`.
    - `(-1, 1)` y `(11, 11)` → `minimo: El mínimo debe estar entre 0 y 10`.
    - `(0, 0)` y `(0, 11)` → `maximo: El máximo debe estar entre 1 y 10`.
    - `(3, 2)` → `minimo: El mínimo no puede ser mayor que el máximo`.
    - `(0, 1)`, `(2, 2)` y `(10, 10)` → sin errores.
  - `"009/RF-02: Crear y Editar rechazan nombres o reglas inválidas"` (Theory): lanza `ArgumentException` con nombre `""`, `"   "`, 25 × `"a"` o regla `(3, 2)`; acepta un nombre de 24. Un `Editar` inválido no cambia nada.
  - `"009/RF-04: es obligatorio sólo si el mínimo es mayor que 0"`: con `(0, 3)` da `false`; con `(1, 3)` da `true`.
  - `"009/RF-07: eliminar marca la fecha y conserva los datos"`.
  - `"009/RF-10: un vínculo guarda grupo, destino, restaurante y fecha"` (`VinculosGrupoTests`, para los dos tipos).
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~009/"` → no compila.
- [ ] **Paso 3:** implementar en `Restaurante.Domain/Menu`.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): entidades del grupo de modificadores y regla de selección (T-01)"`.

### T-02 [RF-03, RF-04, RF-08, RF-15]: Persistencia de grupos y vínculos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IGrupoModificadoresRepository.cs`, `apps/api/src/Restaurante.Application/Features/GruposModificadores/MensajesGrupo.cs`
- Crear: `apps/api/src/Restaurante.Infrastructure/Persistencia/GrupoModificadoresConfiguration.cs`, `GrupoPlatilloConfiguration.cs`, `GrupoVarianteConfiguration.cs`, `GrupoModificadoresRepository.cs`
- Modificar: `RestauranteDbContext.cs` (tres `DbSet`), `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs`
- Crear: migración `GruposModificadores`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/GruposModificadoresIntegracionTests.cs`
- Docs: `docs/context/architecture-map.md` (las tres tablas)

**Interfaces:**
- Consume: `GrupoModificadores`, `GrupoPlatillo`, `GrupoVariante` (T-01); `Platillo`, `Variante`; `ConflictoCamposException`.
- Produce `MensajesGrupo`:
  ```csharp
  static class MensajesGrupo
  {
      const string NombreRepetido = "Ya existe un grupo con ese nombre";
      const string NoEncontrado = "Grupo no encontrado";
      const string VinculoNoEncontrado = "Vínculo no encontrado";
      const string EnUso = "El grupo está en uso: desvincúlalo primero o desactívalo";
      const string YaVinculado = "El grupo ya está vinculado";
      const string YaEnPlatillo = "El grupo ya aplica a todo el platillo";
  }
  ```
- Produce `sealed record GrupoConUso(GrupoModificadores Grupo, int PlatillosQueLoUsan)` y `sealed record GrupoDeVariante(Guid VarianteId, GrupoConUso Grupo)`.
- Produce `IGrupoModificadoresRepository`. Todo queda dentro del restaurante y sin eliminados, por el filtro global:
  ```csharp
  Task<GrupoModificadores?> ObtenerPorIdAsync(Guid id, CancellationToken ct);          // con seguimiento
  Task<IReadOnlyList<GrupoConUso>> ListarConUsoAsync(CancellationToken ct);            // Nombre, Id; una consulta
  Task<int> ContarPlatillosQueLoUsanAsync(Guid grupoId, CancellationToken ct);
  Task<bool> ExisteNombreAsync(string nombreNormalizado, Guid? excluirId, CancellationToken ct);
  Task<bool> TieneVinculosAsync(Guid grupoId, CancellationToken ct);
  Task<IReadOnlyList<GrupoConUso>> ListarDePlatilloAsync(Guid platilloId, CancellationToken ct);       // VinculadoEn, GrupoId
  Task<IReadOnlyList<GrupoDeVariante>> ListarDeVariantesAsync(IReadOnlyCollection<Guid> varianteIds, CancellationToken ct); // VinculadoEn, GrupoId
  Task<GrupoPlatillo?> ObtenerVinculoPlatilloAsync(Guid grupoId, Guid platilloId, CancellationToken ct);  // con seguimiento
  Task<GrupoVariante?> ObtenerVinculoVarianteAsync(Guid grupoId, Guid varianteId, CancellationToken ct);  // con seguimiento
  Task<IReadOnlyList<GrupoPlatillo>> ListarVinculosDePlatilloParaModificarAsync(Guid platilloId, CancellationToken ct);
  Task<IReadOnlyList<GrupoVariante>> ListarVinculosDeVariantesParaModificarAsync(IReadOnlyCollection<Guid> varianteIds, CancellationToken ct);
  void Agregar(GrupoModificadores grupo);
  void AgregarVinculo(GrupoPlatillo vinculo);
  void AgregarVinculo(GrupoVariante vinculo);
  void QuitarVinculo(GrupoPlatillo vinculo);
  void QuitarVinculo(GrupoVariante vinculo);
  Task GuardarCambiosAsync(CancellationToken ct);
  ```
- `platillosQueLoUsan` cuenta los platillos no eliminados distintos que aparecen en la unión de `grupos_platillo.platillo_id` con `variantes.platillo_id` (join `grupos_variante` → `variantes` no eliminadas). Se calcula en SQL, en una sola consulta para toda la lista.
- Esquema del diseño:
  - `ck_grupos_modificadores_regla`: `minimo >= 0 and maximo between 1 and 10 and minimo <= maximo`.
  - Índice único parcial `ix_grupos_modificadores_restaurante_nombre`.
  - Claves primarias compuestas `(grupo_id, platillo_id)` y `(grupo_id, variante_id)`; índices `ix_grupos_platillo_platillo` e `ix_grupos_variante_variante` con `vinculado_en`; FKs `Restrict`.
  - Las tres tablas quedan cubiertas por el filtro global de restaurante; `grupos_modificadores` además por el de eliminados.
- `GuardarCambiosAsync` traduce `UniqueViolation` del índice de nombre a `ConflictoCamposException` en `nombre`. Un `UniqueViolation` de una clave primaria de vínculo se traduce a `ConflictoException(MensajesGrupo.YaVinculado)`.

- [ ] **Paso 1: Pruebas de integración que fallan**
  - `"009/RF-03: el índice único traduce a ConflictoCamposException en nombre"`: dos grupos con `Picoso` y `PICOSO ` en el mismo restaurante → `nombre`. El mismo nombre en otro restaurante se guarda, y también tras eliminar el primero.
  - `"009/RF-04: el conteo de uso no cuenta dos veces el mismo platillo"`. Grupo G vinculado al platillo P1 y a la variante V1 de P1, y a la variante V2 de P2 → `ListarConUsoAsync` da `G: 2`. Un grupo sin vínculos da 0 (Foco 1).
  - `"009/RF-04: la base rechaza reglas inválidas"`: SQL directo con `(3, 2)` y `(0, 11)` falla por `ck_grupos_modificadores_regla`.
  - `"009/RF-08: TieneVinculos detecta vínculos de platillo y de variante"`.
  - `"009/RF-15: quitar vínculos con seguimiento los borra de la base"`. `ListarVinculosDeVariantesParaModificarAsync` + `QuitarVinculo` + `GuardarCambiosAsync` → la fila ya no está al consultar con un `DbContext` nuevo (Foco 2).
  - `"009/RF-17: los vínculos se listan por fecha de vínculo"`.
  - `"009/RNF-01: los grupos y vínculos de otro restaurante no se ven"`.
  - Las pruebas de integración de 003–008 siguen en verde.
- [ ] **Paso 2:** `dotnet test apps/api --filter "Category=Integracion&DisplayName~009/"` → no compila.
- [ ] **Paso 3:** implementar; `dotnet tool run dotnet-ef -- migrations add GruposModificadores …`; registrar el repositorio.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): persistencia de grupos de modificadores y vínculos (T-02)"`.

### T-03 [RF-01, RF-02, RF-03, RF-04, RF-18]: Alta y catálogo de grupos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/GruposModificadores/GrupoModificadoresDto.cs`, `DatosGrupoDto.cs`, `ValidadorDatosGrupo.cs`, `CrearGrupo/*`, `ListarGrupos/*`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/GruposModificadoresController.cs`
- Crear: dobles `GrupoModificadoresRepositoryEnMemoria` en `apps/api/tests/Restaurante.Application.Tests/Dobles/` y `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/`. Filtran por restaurante y no eliminados, calculan el uso como la base, y se exponen como `FabricaApi.Grupos`.
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/GruposModificadores/CrearGrupoTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/GruposModificadores/GruposModificadoresEndpointsTests.cs`
- Docs: `docs/context/http/modificadores.http` (nuevo), glosarios (`GrupoModificadoresDto`, `platillosQueLoUsan`)

**Interfaces:**
- Consume: T-01, T-02; `IContextoRestaurante`, `IReloj`, `ConflictoCamposException`, `RespuestasProblema`.
- Produce: `sealed record DatosGrupoDto(string? Nombre, int? Minimo, int? Maximo)` con `DatosGrupoModificadores ADominio()`; `ValidadorDatosGrupo : AbstractValidator<DatosGrupoDto>`, con claves `nombre`, `minimo` y `maximo` sin prefijo y la regla tomada de `ReglaSeleccion.Errores`.
- Produce: `sealed record GrupoModificadoresDto(Guid Id, string Nombre, int Minimo, int Maximo, bool EsObligatorio, bool Activo, int PlatillosQueLoUsan)` con `static Desde(GrupoConUso)`.
- Produce: `CrearGrupoCommand(DatosGrupoDto Datos) : IRequest<GrupoModificadoresDto>` y `ListarGruposQuery : IRequest<IReadOnlyList<GrupoModificadoresDto>>`.
- Produce `GruposModificadoresController`:
  - `[Route("api/r/{slug}/grupos-modificadores")]` y `[RequiereRol(Rol.AdministradorGeneral)]` en la clase.
  - `POST` con `GrupoPeticion(string? Nombre, [JsonNumberHandling(Strict)] int? Minimo, [JsonNumberHandling(Strict)] int? Maximo)` → 201, `Location: /api/r/{slug}/grupos-modificadores/{id}`.
  - `GET` → 200.

- [ ] **Paso 1: Pruebas que fallan**
  - `"009/RF-01: crea el grupo activo del restaurante"` (handler): restaurante del contexto, `CreadoEn` del reloj y un solo guardado.
  - `"009/RF-01: POST devuelve 201 con Location y el grupo"`: `{ nombre: "Elige 2 guisos", minimo: 2, maximo: 2 }` → `esObligatorio: true`, `activo: true`, `platillosQueLoUsan: 0`.
  - `"009/RF-02: POST valida nombre, mínimo y máximo"` (Theory con los mensajes de las restricciones globales). Incluye `minimo: 1.5` y `minimo: "2"` → 400 en `minimo` (Foco 4).
  - `"009/RF-03: un nombre repetido da 409 en nombre"`, sin distinguir mayúsculas ni espacios exteriores.
  - `"009/RF-04: GET lista los grupos por nombre con su uso y su tipo"`, con activos e inactivos, y sin eliminados ni grupos de otro restaurante (RNF-01).
  - `"009/RF-18: otros roles reciben 403"` (Theory: `administrador_sucursal`, `cajero`, `cocinero`, en `POST` y `GET`).
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api --filter "DisplayName~009/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; actualizar `.http` y glosarios.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): alta y catálogo de grupos de modificadores (T-03)"`.

### T-04 [RF-05, RF-06, RF-07, RF-08, RF-09]: Edición, estado y eliminación de grupos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/GruposModificadores/GrupoDelContexto.cs`, `EditarGrupo/*`, `CambiarEstadoGrupo/*`, `EliminarGrupo/*`
- Modificar: `GruposModificadoresController.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/GruposModificadores/EditarGrupoTests.cs`, `EliminarGrupoTests.cs`, `GruposModificadoresEndpointsTests.cs`
- Docs: `modificadores.http`, glosarios

**Interfaces:**
- Consume: T-01 a T-03; `ConflictoException`, `NoEncontradoException`.
- Produce: `static class GrupoDelContexto { static Task<GrupoModificadores> ObtenerAsync(IGrupoModificadoresRepository grupos, Guid id, CancellationToken ct); }` → `NoEncontradoException(MensajesGrupo.NoEncontrado)`.
- Produce los comandos:
  - `EditarGrupoCommand(Guid Id, DatosGrupoDto Datos) : IRequest<GrupoModificadoresDto>`.
  - `CambiarEstadoGrupoCommand(Guid Id, bool? Activo) : IRequest<GrupoModificadoresDto>`, con el validador en `activo`.
  - `EliminarGrupoCommand(Guid Id) : IRequest`.
- Las respuestas de edición y estado llevan `platillosQueLoUsan`, tomado de `ContarPlatillosQueLoUsanAsync`.
- Produce los endpoints `PUT {id:guid}` → 200, `PUT {id:guid}/estado` (`EstadoPeticion(bool? Activo)`) → 200 y `DELETE {id:guid}` → 204.

- [ ] **Paso 1: Pruebas que fallan**
  - `"009/RF-05: PUT guarda nombre y regla y el propio grupo no cuenta como repetido"`. Otro grupo con el mismo nombre → 409 en `nombre`, y un cuerpo inválido → 400, como en T-03.
  - `"009/RF-06: PUT estado desactiva y activa sin tocar los vínculos"`: tras desactivar, `TieneVinculosAsync` sigue en `true`. `activo` ausente → 400 `El estado es obligatorio`.
  - `"009/RF-07: DELETE de un grupo sin vínculos responde 204, sale de la lista y libera el nombre"`.
  - `"009/RF-08: DELETE de un grupo en uso responde 409 y no lo elimina"`: un vínculo de platillo y otro solo de variante, cada uno → 409 con el detalle `El grupo está en uso: desvincúlalo primero o desactívalo`.
  - `"009/RF-09: un id inexistente, eliminado o de otro restaurante da 404 Grupo no encontrado"` (Theory en `PUT`, `PUT estado` y `DELETE`).
- [ ] **Paso 2:** el filtro de T-03 → FAIL.
- [ ] **Paso 3:** implementar; actualizar `.http` y glosarios.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): edición, estado y eliminación de grupos (T-04)"`.

### T-05 [RF-10, RF-11, RF-12, RF-13, RF-14]: Vincular y desvincular grupos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/GruposModificadores/VincularGrupoAPlatillo/*`, `VincularGrupoAVariante/*`, `DesvincularGrupoDePlatillo/*`, `DesvincularGrupoDeVariante/*`, `VinculoPeticionValidator.cs`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/ModificadoresMenuController.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/GruposModificadores/VincularGrupoTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/GruposModificadores/VinculosEndpointsTests.cs`
- Docs: `modificadores.http`, glosarios

**Interfaces:**
- Consume: T-02, T-04 (`GrupoDelContexto`); `IPlatilloRepository`, `MensajesPlatillo.NoEncontrado` (006); `IVarianteRepository`, `VarianteDelContexto.ObtenerAsync`, `MensajesVariante.NoEncontrada` (007); `ConflictoException`.
- Produce los comandos:
  - `VincularGrupoAPlatilloCommand(Guid PlatilloId, Guid? GrupoId) : IRequest`.
  - `VincularGrupoAVarianteCommand(Guid VarianteId, Guid? GrupoId) : IRequest`.
  - `DesvincularGrupoDePlatilloCommand(Guid PlatilloId, Guid GrupoId) : IRequest`.
  - `DesvincularGrupoDeVarianteCommand(Guid VarianteId, Guid GrupoId) : IRequest`.
  - Un `grupoId` ausente o `Guid.Empty` da 400 `El grupo es obligatorio`; un formato inválido da 400 con `MensajeCuerpoInvalido`.
- Orden de comprobación al vincular:
  1. Validación (400).
  2. Platillo o variante, que debe ser de un platillo no eliminado (404).
  3. Grupo (404); un grupo inactivo es válido.
  4. Ya vinculado ahí (409 `YaVinculado`).
  5. Sólo en variante: ya vinculado a su platillo (409 `YaEnPlatillo`).
  6. Sólo en platillo: quitar los `GrupoVariante` del mismo grupo en las variantes no eliminadas del platillo, con `ListarVinculosDeVariantesParaModificarAsync` (con seguimiento).
  7. Agregar el vínculo con `VinculadoEn = reloj.Ahora` y guardar una sola vez.
- Desvincular comprueba primero el destino (404) y después el vínculo (404 `Vínculo no encontrado`), y lo quita.
- Produce `ModificadoresMenuController`:
  - `[Route("api/r/{slug}")]` y `[RequiereRol(Rol.AdministradorGeneral)]` en la clase.
  - `POST platillos/{platilloId:guid}/grupos-modificadores` y `POST variantes/{varianteId:guid}/grupos-modificadores`, con `VinculoPeticion(Guid? GrupoId)` → 201 sin cuerpo.
  - `DELETE …/grupos-modificadores/{grupoId:guid}` → 204.

- [ ] **Paso 1: Pruebas que fallan**
  - `"009/RF-10: vincular a un platillo responde 201 y el grupo aplica al platillo"`.
  - `"009/RF-10: vincular al platillo absorbe los vínculos de sus variantes"`: el grupo estaba en V1 y V2 del platillo → queda 1 vínculo de platillo y 0 de variante, con un solo guardado (Foco 3).
  - `"009/RF-11: vincular a una variante responde 201 sólo para esa variante"`.
  - `"009/RF-12: vincular dos veces al mismo destino da 409 El grupo ya está vinculado"`, en platillo y en variante.
  - `"009/RF-12: vincular a una variante un grupo de su platillo da 409 El grupo ya aplica a todo el platillo"`.
  - `"009/RF-13: grupoId ausente da 400 y destinos o grupos inexistentes dan 404"` (Theory):
    - platillo de otro restaurante → `Platillo no encontrado`;
    - variante eliminada → `Variante no encontrada`;
    - grupo eliminado → `Grupo no encontrado`.
  - `"009/RF-13: un grupo inactivo sí se puede vincular"`.
  - `"009/RF-14: desvincular responde 204 y un vínculo inexistente da 404 Vínculo no encontrado"`, en platillo y en variante.
  - `"009/RF-18: otros roles reciben 403 al vincular y desvincular"`.
  - `"009/RNF-01: no se vincula un grupo del restaurante A a un platillo del B"` → 404.
- [ ] **Paso 2:** el filtro de T-03 → FAIL.
- [ ] **Paso 3:** implementar; actualizar `.http` y glosarios.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): vincular y desvincular grupos de platillos y variantes (T-05)"`.

### T-06 [RF-15, RF-16, RF-17]: Grupos de un platillo y de una variante, y limpieza al eliminar

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/GruposModificadores/GruposDePlatilloDto.cs`, `ObtenerGruposDePlatillo/*`, `ObtenerGruposDeVariante/*`
- Modificar: `ModificadoresMenuController.cs` (dos `GET`), `apps/api/src/Restaurante.Application/Features/Platillos/EliminarPlatillo/EliminarPlatilloHandler.cs`, `apps/api/src/Restaurante.Application/Features/Variantes/EliminarVariante/EliminarVarianteHandler.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/GruposModificadores/ObtenerGruposTests.cs`, `apps/api/tests/Restaurante.Application.Tests/Features/Platillos/EliminarPlatilloTests.cs` y `Variantes/EliminarVarianteTests.cs` (se amplían), `VinculosEndpointsTests.cs`, `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/GruposModificadoresIntegracionTests.cs` (se amplía)
- Docs: `modificadores.http`, glosarios (grupos efectivos)

**Interfaces:**
- Consume: T-02, T-05; `IVarianteRepository.ListarPorPlatilloAsync`, que sigue el orden de RF-05 de 007.
- Produce:
  ```csharp
  sealed record GruposDeVarianteDto(Guid VarianteId, string Nombre, IReadOnlyList<GrupoModificadoresDto> Grupos);
  sealed record GruposDePlatilloDto(IReadOnlyList<GrupoModificadoresDto> Platillo, IReadOnlyList<GruposDeVarianteDto> Variantes);
  ObtenerGruposDePlatilloQuery(Guid PlatilloId) : IRequest<GruposDePlatilloDto>;
  ObtenerGruposDeVarianteQuery(Guid VarianteId) : IRequest<IReadOnlyList<GrupoModificadoresDto>>; // platillo primero, luego propios
  ```
- Las variantes sin grupos aparecen con la lista vacía. Hay una consulta para la lista de variantes y una por tipo de vínculo, nunca una por grupo (RNF-02).
- Produce los endpoints `GET platillos/{platilloId:guid}/grupos-modificadores` y `GET variantes/{varianteId:guid}/grupos-modificadores` → 200, con 404 como en T-05.
- Cambia `EliminarPlatilloHandler`: antes del guardado único quita los `GrupoPlatillo` del platillo y los `GrupoVariante` de todas sus variantes, con los métodos `…ParaModificarAsync`.
- Cambia `EliminarVarianteHandler`: quita los `GrupoVariante` de la variante, después de la comprobación de la única variante.

- [ ] **Paso 1: Pruebas que fallan**
  - `"009/RF-16: GET de platillo devuelve sus grupos y los de cada variante"`, con dos variantes, una sin grupos (`grupos: []`), en el orden de las variantes y de los vínculos.
  - `"009/RF-17: GET de variante devuelve primero los del platillo y después los propios"`.
  - `"009/RF-17: el grupo de una variante sólo aparece al consultar esa variante"` (prueba clave del backlog).
  - `"009/RF-15: eliminar un platillo quita sus vínculos y los de sus variantes"` (handler y endpoint). Después, `DELETE` del grupo → 204.
  - `"009/RF-15: eliminar una variante quita sus vínculos"`. Si es la única variante, se mantiene el 409 de 007 y los vínculos no cambian.
  - Integración `"009/RF-15: eliminar un platillo con variantes vinculadas borra los vínculos en la base"`, con un `DbContext` nuevo para comprobarlo (Foco 2).
  - Las pruebas de eliminación de 006/007 siguen en verde con su prefijo.
- [ ] **Paso 2:** el filtro de T-03 (y `Category=Integracion&DisplayName~009/RF-15`) → FAIL.
- [ ] **Paso 3:** implementar; actualizar `.http` y glosarios.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): grupos de platillo y variante y limpieza al eliminar (T-06)"`.

### T-07 [RF-19, RF-20, RF-21]: Pantalla del catálogo de grupos
UI: sí

**Archivos:**
- Crear: `apps/web/src/menu/reglaSeleccion.ts`, `apiModificadores.ts`, `GruposModificadoresPagina.tsx` (+ `.module.css`), `FormularioGrupo.tsx` (+ `.module.css`)
- Crear: `apps/web/e2e/apiSimuladaModificadores.ts`, `apps/web/e2e/modificadores.spec.ts`
- Modificar: `apps/web/src/App.tsx` (ruta `menu/modificadores` con `RutaProtegida` y `redirigirSinRol` al inicio), `apps/web/src/restaurante/InicioRestaurante.tsx` (enlace `Modificadores` sólo para `esGeneral`)
- Test: `apps/web/src/menu/reglaSeleccion.test.ts`, `FormularioGrupo.test.tsx`, `GruposModificadoresPagina.test.tsx`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: los endpoints de T-03 y T-04; `pedirApi`, `mensajeError`, `DialogoConfirmacion`, `useSesion`.
- Produce `reglaSeleccion.ts`:
  ```ts
  textoRegla(minimo: number, maximo: number): string
  // "Elige N" si minimo === maximo; "Hasta N" si minimo === 0; "Elige N a M" en otro caso.
  tipoGrupo(minimo: number): 'Obligatorio' | 'Opcional'
  erroresRegla(minimo: string, maximo: string): { minimo?: string; maximo?: string }
  // mismos mensajes y límites que el servidor, sobre el texto escrito
  ```
- Produce `apiModificadores.ts`:
  ```ts
  type GrupoModificadores = { id; nombre; minimo; maximo; esObligatorio; activo; platillosQueLoUsan }
  claveGrupos(slug)
  listarGrupos(token, slug)
  crearGrupo(token, slug, datos)
  editarGrupo(token, slug, id, datos)
  cambiarEstadoGrupo(token, slug, id, activo)
  eliminarGrupo(token, slug, id)
  ```
  T-08 añade a este mismo archivo las funciones de vínculos.
- Produce `apiSimuladaModificadores.ts`: `simularGrupos(page, slug, grupos)`, con estado, que registra los cuerpos de `POST`/`PUT` y permite forzar un 409; y `grupo(parcial)`.

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("009/RF-19: el inicio enlaza a Modificadores y la tabla muestra regla, tipo y uso")`. Con `{ Picoso 0..1, 2 platillos }` y `{ Guisos 2..2 }` → `Hasta 1` / `Opcional` / `2` y `Elige 2` / `Obligatorio`.
  - `test("009/RF-19: sin grupos se ve el aviso")`.
  - `test("009/RF-20: el alta valida la regla en el navegador y crea el grupo")`: mínimo 3 y máximo 2 → error sin petición; con 0 y 1 → `POST` con `{ nombre, minimo: 0, maximo: 1 }`.
  - `test("009/RF-20: editar un grupo en uso avisa a cuántos platillos afecta")`.
  - `test("009/RF-21: eliminar pide confirmación y un grupo en uso muestra el aviso")`.
  - `test("009/RF-21: desactivar y activar no piden confirmación")`.
  - `test("009/RF-24: otro rol vuelve al inicio")`.
  - Vitest:
    - `reglaSeleccion.test.ts` `"009/RF-19: textos de regla y tipo"` (Theory: `(0,1)` → `Hasta 1`; `(2,2)` → `Elige 2`; `(1,3)` → `Elige 1 a 3`; `(0,0)` no ocurre).
    - `"009/RF-20: errores de regla del cliente"`.
    - `FormularioGrupo.test.tsx` `"009/RF-20: el aviso va en singular con un platillo"` (Foco 5), `"009/RF-20: muestra el 409 en nombre"` y `"009/RF-20: contador N/24"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/modificadores.spec.ts)` → FAIL; se hace commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; el resto de la suite sigue verde; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): pantalla del catálogo de grupos de modificadores (T-07)"`.

### T-08 [RF-22, RF-23, RF-24]: Pantalla de modificadores de un platillo
UI: sí

**Archivos:**
- Crear: `apps/web/src/menu/ModificadoresPlatilloPagina.tsx` (+ `.module.css`), `AgregarGrupo.tsx` (+ `.module.css`)
- Modificar: `apps/web/src/menu/apiModificadores.ts`, `apps/web/src/menu/PlatillosPagina.tsx` (acción `Modificadores` por fila, junto a `Variantes`), `apps/web/src/App.tsx` (ruta `menu/platillos/:platilloId/modificadores`), `apps/web/e2e/apiSimuladaModificadores.ts`, `apps/web/e2e/modificadores.spec.ts`
- Test: `apps/web/src/menu/AgregarGrupo.test.tsx`, `ModificadoresPlatilloPagina.test.tsx`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume: los endpoints de T-05 y T-06; `obtenerPlatillo` (006, para el enlace `Platillos de {categoría}`); T-07 (`reglaSeleccion.ts`, `listarGrupos`).
- Produce, en `apiModificadores.ts`:
  ```ts
  type GruposDePlatillo = { platillo: GrupoModificadores[]; variantes: { varianteId; nombre; grupos: GrupoModificadores[] }[] }
  claveGruposDePlatillo(slug, platilloId)
  obtenerGruposDePlatillo(token, slug, platilloId)
  vincularAPlatillo(token, slug, platilloId, grupoId)
  vincularAVariante(token, slug, varianteId, grupoId)
  desvincularDePlatillo(token, slug, platilloId, grupoId)
  desvincularDeVariante(token, slug, varianteId, grupoId)
  ```
- Produce `AgregarGrupo({ grupos, gruposDePlatillo, onVincular })`. Ofrece los destinos `Todo el platillo` y cada variante, y para el destino elegido sólo los grupos que no están en él. Si el destino es una variante, tampoco ofrece los que ya están en el platillo.
- Tras vincular o desvincular, invalida `claveGruposDePlatillo` y `claveGrupos`.
- Produce `simularGruposDePlatillo(page, slug, platilloId, estado)`, con estado y que registra las peticiones de vínculo.

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("009/RF-22: desde platillos se abre la pantalla con las secciones del platillo y de cada variante")`, con `Sin grupos.` en la que no tiene ninguno.
  - `test("009/RF-23: agregar un grupo a todo el platillo y a una variante")`: comprueba las peticiones y que las secciones se actualizan.
  - `test("009/RF-23: el selector no ofrece grupos ya vinculados a ese destino")`.
  - `test("009/RF-23: un 409 de redundancia se muestra como aviso")`.
  - `test("009/RF-22: desvincular quita el grupo sin confirmación")`.
  - `test("009/RF-24: un platillo que no existe muestra Platillo no encontrado")` y `test("009/RF-24: otro rol vuelve al inicio")`.
  - Vitest `AgregarGrupo.test.tsx`:
    - `"009/RF-23: filtra los grupos por destino"`;
    - `"009/RF-23: en una variante no ofrece los grupos del platillo"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/modificadores.spec.ts)` → FAIL en las nuevas; se hace commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; las de platillos y variantes (006/007) siguen verdes; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(009): pantalla de modificadores de un platillo (T-08)"`.

### T-09 [RF-04, RF-08, RF-10, RF-19, RF-22]: Prueba de punta a punta de los modificadores

**Archivos:**
- Crear: `apps/web/e2e-stack/modificadores.spec.ts`
- Docs: `docs/ONBOARDING.md` (qué cubre la suite completa)

**Interfaces:**
- Consume: todo lo anterior y el arranque de `e2e-stack/variantes.spec.ts`: restaurante `e2e-mod-<marca de tiempo>`, `ADMIN_USERNAME`/`ADMIN_PASSWORD` con el mensaje `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`, y `E2E_BASE_URL`.

- [ ] **Paso 1: Prueba que falla**
  - `test("009/RF-10: un grupo vinculado a un platillo se ve en el platillo y bloquea su eliminación")`. Flujo:
    1. La plataforma crea el restaurante con su administrador.
    2. El administrador crea una categoría y un platillo con precio.
    3. En `Modificadores` crea `Picoso` con mínimo 0 y máximo 1.
    4. Desde la fila del platillo, `Modificadores` → `Agregar grupo` a `Todo el platillo`.
    5. Comprueba que `Picoso` aparece en `Todo el platillo`.
    6. Vuelve al catálogo y ve `1` en `Platillos`.
    7. Pulsa `Eliminar` → confirma → ve el aviso `El grupo está en uso: desvincúlalo primero o desactívalo`.
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/modificadores.spec.ts)` → FAIL antes de tener todo desplegado. Si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor.
- [ ] **Paso 3:** ajustar lo necesario, sólo si la prueba revela un fallo real del sistema.
- [ ] **Paso 4:** el mismo comando → PASS; `comando_e2e_stack` completo → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(009): prueba de punta a punta de los modificadores (T-09)"`.

## Cobertura RF → tareas

| RF | Tareas | RF | Tareas | RF | Tareas |
|---|---|---|---|---|---|
| RF-01 | T-03 | RF-09 | T-04 | RF-17 | T-06 |
| RF-02 | T-01, T-03 | RF-10 | T-05, T-09 | RF-18 | T-03, T-05 |
| RF-03 | T-02, T-03 | RF-11 | T-05 | RF-19 | T-07, T-09 |
| RF-04 | T-01, T-02, T-03, T-09 | RF-12 | T-05 | RF-20 | T-07 |
| RF-05 | T-04 | RF-13 | T-05 | RF-21 | T-07 |
| RF-06 | T-04 | RF-14 | T-05 | RF-22 | T-08, T-09 |
| RF-07 | T-01, T-04 | RF-15 | T-02, T-06 | RF-23 | T-08 |
| RF-08 | T-02, T-04, T-09 | RF-16 | T-06 | RF-24 | T-07, T-08 |

- RNF-01 → T-02, T-03, T-05.
- RNF-02 → T-02 (conteo en una consulta), T-06.
- RNF-03 → proyectos `escritorio`/`movil` (T-07, T-08).
- RNF-04 → migración aditiva (T-02); las pruebas de 005–008 siguen en verde (T-06, T-08).
