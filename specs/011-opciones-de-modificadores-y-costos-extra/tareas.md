---
feature: 011-opciones-de-modificadores-y-costos-extra
estado: borrador
---
# Tareas: Opciones de modificadores y costos extra (HU-5)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que cada grupo de modificadores tenga opciones con nombre, costo extra y orden, y
que el catálogo avise de los grupos incompletos.

**Arquitectura:**
- `OpcionModificador` es una entidad del restaurante (`IEntidadDeRestaurante`, `IEliminable`) que pertenece a un grupo de la 009.
- `OpcionesModificadorController` expone `/grupos-modificadores/{grupoId}/opciones` y `/opciones/{id}`, sólo para `administrador_general`.
- `GrupoConUso` (009) gana `OpcionesActivas`, y `GrupoModificadoresDto` gana `opcionesActivas` y `completo`.
- `EliminarGrupo` elimina también las opciones del grupo.
- Pantalla `/r/{slug}/menu/modificadores/{grupoId}/opciones`, con el patrón de la de variantes.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, xUnit, Testcontainers;
React + TypeScript + Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/011-opciones-de-modificadores-y-costos-extra/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Base de patrones:
- 007: `Variante`, `PrecioVariante`, `VarianteRepository`, `VarianteDelContexto`, `VariantesController`, `VariantesPagina`, `FormularioVariante`, `precio.ts`.
- 009: `GrupoModificadores`, `GrupoConUso`, `GrupoModificadoresRepository`, `GrupoModificadoresDto`, `EliminarGrupoHandler`, `GruposModificadoresPagina`, `apiModificadores.ts`, `reglaSeleccion.ts`, `e2e/apiSimuladaModificadores.ts`.

## Restricciones globales

- **Nombres de las pruebas:** llevan el RF calificado: `[Fact(DisplayName = "011/RF-NN: …")]`, `it("011/RF-NN: …")`, `test("011/RF-NN: …")`. Las de 005–010 que haya que tocar conservan su prefijo.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, arranca `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:**
  - `dotnet` va con `PATH=/root/.dotnet:$PATH` delante.
  - Migraciones EF, desde `apps/api`: `dotnet tool run dotnet-ef -- migrations add <Nombre> --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Formatos (RF-02):**
  - Nombre: de 1 a 24 caracteres (UTF-16) tras `Trim()`, normalizado con `Trim().ToLowerInvariant()` y único en el grupo entre las opciones no eliminadas.
  - `precioExtra`: `decimal` de 0.00 a 99,999.99 con hasta 2 decimales (`decimal.Round(p, 2) == p`), número JSON estricto (`[JsonNumberHandling(Strict)]`).
  - `orden`: `int` ≥ 1, número JSON estricto.
- **Mensajes 400:**
  - `nombre`: `El nombre es obligatorio` y `El nombre no puede superar 24 caracteres`.
  - `precioExtra`: `El costo extra es obligatorio`, `El costo extra no puede ser negativo`, `El costo extra no puede superar 99,999.99` y `El costo extra debe tener como máximo 2 decimales`.
  - `orden`: `El orden es obligatorio` y `El orden debe ser un entero mayor o igual que 1`.
  - `activa`: `El estado es obligatorio`.
  - Un valor como texto o no numérico en `precioExtra` u `orden` da 400 en su campo con `RespuestasProblema.MensajeCuerpoInvalido`.
- **409, 404 y 403:**
  - 409 por campo: `nombre: ["Ya existe una opción con ese nombre en este grupo"]` (`ConflictoCamposException`).
  - 404: título `No encontrado`, con detalle `Grupo no encontrado` u `Opción no encontrada`; nunca 403 por otro restaurante.
  - 403: `Acceso denegado`.
- **API:**
  - `OpcionDto { id, grupoId, nombre, precioExtra, orden, activa }`.
  - La lista no se pagina y sale ordenada por `orden`, `nombre` e `id`.
  - `GrupoModificadoresDto` añade `opcionesActivas` (int) y `completo` (bool) en todas sus respuestas.
- **Textos de pantalla:**
  - Catálogo: columna `Opciones`, etiqueta `Incompleto` y acción `Opciones`.
  - Página de opciones:
    - enlace `Grupos de modificadores`, título `Opciones de {grupo}` con la regla (`textoRegla`) y botón `Nueva opción`;
    - columnas `Orden`, `Nombre`, `Costo extra`, `Estado` y `Acciones`; el costo con `formatearPrecio`, o `Sin costo` si es 0;
    - estados `Activa`/`Inactiva`; acciones `Editar`, `Desactivar`/`Activar` y `Eliminar`.
  - Aviso de grupo incompleto: `Este grupo pide elegir {N} y sólo tiene {M} opciones activas: no se muestra a los clientes.`, con N = máx(mínimo, 1). Con M = 1, `… sólo tiene 1 opción activa: …`.
  - Formulario:
    - campos `Nombre`, `Costo extra` y `Orden`, con contador `N/24`;
    - errores del cliente `El costo extra debe ser un número de 0 a 99,999.99 con hasta 2 decimales` y `El orden debe ser un entero mayor o igual que 1`.
  - Confirmación de eliminar: `¿Eliminar {nombre}?` / `No se podrá recuperar. Si sólo quieres ocultarla, desactívala.`
  - Grupo inexistente: `Grupo no encontrado` con el enlace `Grupos de modificadores`.
  - Error 403: `No tienes permiso para esta acción.`
- **Art. 5:** los endpoints van en `docs/context/http/opciones.http` (nuevo) y en los glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`) en la misma tarea. El esquema y las pantallas van en `docs/context/architecture-map.md`.
- **Frontend:**
  - sólo variables de tema;
  - escritorio a 1440 px y móvil a 390 px;
  - el token se pasa siempre explícito a `pedirApi`;
  - ids en las URLs con `encodeURIComponent`.

## Foco de revisión

1. **Costo `10.5` con el formato:** se guarda como 10.50 exacto, se muestra `$10.50`, y un costo `0` se muestra `Sin costo` (T-02, T-06).
2. **Costo `1.005`:** el servidor responde 400 y el cliente muestra error; nunca se redondea (T-01, T-03, T-07).
3. **Grupo de mínimo 2 con 2 opciones, al desactivar una:** pasa a incompleto en el catálogo y aparece el aviso en su pantalla (T-05, T-06).
4. **Eliminar un grupo con opciones y reutilizar después el nombre de una opción en otro grupo:** se acepta; las opciones del grupo eliminado no se ven (T-04).
5. **Un grupo vinculado a un platillo:** `GET /platillos/{id}/grupos-modificadores` (009) también devuelve `opcionesActivas` y `completo` (T-05).

---

### T-01 [RF-02, RF-08, RF-12]: Entidad OpcionModificador, costo extra y grupo completo

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Menu/OpcionModificador.cs`, `DatosOpcionModificador.cs`, `PrecioExtra.cs`, `GrupoCompleto.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Menu/OpcionModificadorTests.cs`, `PrecioExtraTests.cs`, `GrupoCompletoTests.cs`
- Docs: glosarios (opción de modificador, costo extra, grupo completo o incompleto)

**Interfaces:**
- Consume: `IEntidadDeRestaurante`, `IEliminable` (`EliminadaEn`), `PrecioVariante` (007), `GrupoModificadores` (009).
- Produce:
  ```csharp
  sealed record DatosOpcionModificador(string Nombre, decimal PrecioExtra, int Orden);
  static class PrecioExtra { static IReadOnlyList<string> Errores(decimal? precio); }   // mensajes de "costo extra"; límites de PrecioVariante
  sealed class OpcionModificador : IEntidadDeRestaurante, IEliminable
  {
      const int LongitudMaximaNombre = 24;
      static OpcionModificador Crear(Guid restauranteId, Guid grupoId, DatosOpcionModificador datos, DateTimeOffset creadaEn);
      void Editar(DatosOpcionModificador datos); void Activar(); void Desactivar(); void Eliminar(DateTimeOffset ahora);
      static string NormalizarNombre(string nombre); // Trim().ToLowerInvariant()
      // Id, RestauranteId, GrupoId, Nombre, NombreNormalizado, PrecioExtra, Orden, Activa (empieza true), CreadaEn, EliminadaEn
  }
  static class GrupoCompleto { static bool Es(GrupoModificadores grupo, int opcionesActivas); } // RF-12
  ```
  La entidad valida todo antes de asignar, lanza `ArgumentException` y tiene un constructor privado para EF.

- [ ] **Paso 1: Pruebas que fallan**
  - `"011/RF-02: una opción nueva está activa y con el nombre recortado"`: `Crear(rid, gid, new("  Huevo extra ", 10.5m, 1), t)` da `Nombre == "Huevo extra"`, `PrecioExtra == 10.50m`, `Orden == 1` y `Activa`.
  - `"011/RF-02: Crear y Editar rechazan formatos inválidos"` (Theory):
    - lanza `ArgumentException` con nombre `""` o de 25 × `"a"`, precio `-0.01m`, `100_000m` o `1.005m`, y orden `0` o `-1`;
    - acepta nombre de 24, precio `0m` o `99_999.99m` y orden `1`;
    - un `Editar` inválido no cambia nada.
  - `PrecioExtraTests` `"011/RF-02: valida el costo extra"` (Theory), con los cuatro mensajes de las restricciones globales (Foco 2).
  - `GrupoCompletoTests` `"011/RF-12: decide si un grupo está completo"` (Theory, como (mínimo, máximo, activas) → resultado):
    - (0, 1, 0) → `false`;
    - (0, 1, 1) → `true`;
    - (2, 2, 1) → `false`;
    - (2, 2, 2) → `true`;
    - (0, 5, 1) → `true`;
    - (1, 3, 0) → `false`.
  - `"011/RF-08: eliminar marca la fecha y conserva los datos"`.
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~011/"` → no compila.
- [ ] **Paso 3:** implementar en `Restaurante.Domain/Menu`.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): entidad OpcionModificador, costo extra y grupo completo (T-01)"`.

### T-02 [RF-03, RF-04, RF-08]: Persistencia de opciones

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IOpcionModificadorRepository.cs`, `apps/api/src/Restaurante.Application/Features/OpcionesModificador/MensajesOpcion.cs`
- Crear: `apps/api/src/Restaurante.Infrastructure/Persistencia/OpcionModificadorConfiguration.cs`, `OpcionModificadorRepository.cs`
- Modificar: `RestauranteDbContext.cs` (`DbSet<OpcionModificador>`), `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs`
- Crear: migración `OpcionesModificador`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/OpcionesModificadorIntegracionTests.cs`
- Docs: `docs/context/architecture-map.md` (la tabla `opciones_modificador`)

**Interfaces:**
- Consume: T-01; `ConflictoCamposException`.
- Produce:
  ```csharp
  static class MensajesOpcion
  {
      NombreRepetido = "Ya existe una opción con ese nombre en este grupo";
      NoEncontrada = "Opción no encontrada";
  }
  ```
- Produce `IOpcionModificadorRepository`. Todo va dentro del restaurante y sin eliminadas, por el filtro global:
  ```csharp
  Task<OpcionModificador?> ObtenerPorIdAsync(Guid id, CancellationToken ct);                 // con seguimiento
  Task<IReadOnlyList<OpcionModificador>> ListarPorGrupoAsync(Guid grupoId, CancellationToken ct);   // Orden, Nombre, Id; AsNoTracking
  Task<IReadOnlyList<OpcionModificador>> ListarParaModificarAsync(Guid grupoId, CancellationToken ct); // con seguimiento
  Task<bool> ExisteNombreAsync(Guid grupoId, string nombreNormalizado, Guid? excluirId, CancellationToken ct);
  void Agregar(OpcionModificador opcion);
  Task GuardarCambiosAsync(CancellationToken ct);
  ```
- Esquema del diseño:
  - `precio_extra numeric(10,2)` con `ck_opciones_modificador_precio_extra` y `orden` con `ck_opciones_modificador_orden`;
  - índice único parcial `ix_opciones_modificador_grupo_nombre` y `ix_opciones_modificador_grupo_orden_nombre`;
  - FK a `grupos_modificadores` con `Restrict`.
- `GuardarCambiosAsync` traduce el `UniqueViolation` del índice de nombre a `ConflictoCamposException` en `nombre`.

- [ ] **Paso 1: Pruebas de integración que fallan**
  - `"011/RF-04: el costo extra se guarda exacto y la lista ordena por orden y nombre"`:
    - un costo de 10.5 vuelve como `10.50m` (Foco 1);
    - opciones con (orden 2 "B"), (1 "Z") y (1 "A") salen como `["A", "Z", "B"]`.
  - `"011/RF-03: el índice único traduce a ConflictoCamposException en nombre"`:
    - repetir el nombre en el mismo grupo, aunque cambien las mayúsculas, → `nombre`;
    - el mismo nombre en otro grupo se guarda.
  - `"011/RF-08: una opción eliminada no se ve y libera su nombre"`.
  - `"011/RF-02: la base rechaza costos o órdenes fuera de rango"`: SQL directo con `-1` y `0`.
  - `"011/RNF-01: las opciones de otro restaurante no se ven"`.
  - Las pruebas de integración de 003–010 siguen en verde.
- [ ] **Paso 2:** `dotnet test apps/api --filter "Category=Integracion&DisplayName~011/"` → no compila.
- [ ] **Paso 3:** implementar; `dotnet tool run dotnet-ef -- migrations add OpcionesModificador …`; registrar el repositorio.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): persistencia de opciones de modificadores (T-02)"`.

### T-03 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-11]: Alta y lista de opciones

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/OpcionesModificador/OpcionDto.cs`, `DatosOpcionDto.cs`, `ValidadorDatosOpcion.cs`, `ComprobadorUnicidadOpcion.cs`, `CrearOpcion/*`, `ListarOpciones/*`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/OpcionesModificadorController.cs`
- Crear: dobles `OpcionModificadorRepositoryEnMemoria` en `apps/api/tests/Restaurante.Application.Tests/Dobles/` y `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/` (`FabricaApi.Opciones`)
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/OpcionesModificador/CrearOpcionTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/OpcionesModificador/OpcionesEndpointsTests.cs`
- Docs: `docs/context/http/opciones.http` (nuevo), glosarios (`OpcionDto`)

**Interfaces:**
- Consume: T-01 y T-02; `GrupoDelContexto.ObtenerAsync` y `MensajesGrupo.NoEncontrado` (009); `IContextoRestaurante`, `IReloj`.
- Produce:
  ```csharp
  sealed record DatosOpcionDto(string? Nombre, decimal? PrecioExtra, int? Orden) { DatosOpcionModificador ADominio(); }
  ValidadorDatosOpcion : AbstractValidator<DatosOpcionDto>   // claves nombre, precioExtra, orden
  sealed record OpcionDto(Guid Id, Guid GrupoId, string Nombre, decimal PrecioExtra, int Orden, bool Activa) { static Desde(OpcionModificador); }
  ComprobadorUnicidadOpcion.ComprobarAsync(Guid grupoId, string nombre, Guid? excluirId, CancellationToken ct)
  CrearOpcionCommand(Guid GrupoId, DatosOpcionDto Datos) : IRequest<OpcionDto>
  ListarOpcionesQuery(Guid GrupoId) : IRequest<IReadOnlyList<OpcionDto>>
  ```
  El validador toma la regla del costo de `PrecioExtra.Errores`.
- Produce `OpcionesModificadorController`:
  - `[Route("api/r/{slug}")]` y `[RequiereRol(Rol.AdministradorGeneral)]` en la clase;
  - `POST grupos-modificadores/{grupoId:guid}/opciones` → 201 con `Location: /api/r/{slug}/opciones/{id}`;
  - `GET grupos-modificadores/{grupoId:guid}/opciones` → 200.
  - El cuerpo es `OpcionPeticion(string? Nombre, [JsonNumberHandling(Strict)] decimal? PrecioExtra, [JsonNumberHandling(Strict)] int? Orden)`.

- [ ] **Paso 1: Pruebas que fallan**
  - `"011/RF-01: POST crea la opción activa y responde 201 con Location"`: `{ nombre: "Huevo extra", precioExtra: 10.5, orden: 1 }` → `precioExtra: 10.5`.
  - `"011/RF-02: POST valida nombre, costo extra y orden"` (Theory), incluidos `precioExtra: "10"`, `1.005`, `orden: 1.5` y `"2"` → 400 en su campo (Foco 2).
  - `"011/RF-03: un nombre repetido en el grupo da 409 y en otro grupo se acepta"`.
  - `"011/RF-04: GET lista por orden y nombre, con activas e inactivas"`.
  - `"011/RF-05: un grupo inexistente, eliminado o de otro restaurante da 404 Grupo no encontrado"` (Theory en `POST` y `GET`).
  - `"011/RF-11: otros roles reciben 403"` (Theory).
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api --filter "DisplayName~011/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `.http` y glosarios.
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): alta y lista de opciones (T-03)"`.

### T-04 [RF-06, RF-07, RF-08, RF-09, RF-10, RF-11]: Edición, estado y eliminación de opciones

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/OpcionesModificador/OpcionDelContexto.cs`, `EditarOpcion/*`, `CambiarEstadoOpcion/*`, `EliminarOpcion/*`
- Modificar: `OpcionesModificadorController.cs`, `apps/api/src/Restaurante.Application/Features/GruposModificadores/EliminarGrupo/EliminarGrupoHandler.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/OpcionesModificador/EditarOpcionTests.cs`, `EliminarOpcionTests.cs`, `apps/api/tests/Restaurante.Application.Tests/Features/GruposModificadores/EliminarGrupoTests.cs` (se amplía), `OpcionesEndpointsTests.cs`, `OpcionesModificadorIntegracionTests.cs` (se amplía)
- Docs: `opciones.http`, glosarios

**Interfaces:**
- Consume: T-01..T-03; `IGrupoModificadoresRepository.ObtenerPorIdAsync` (009).
- Produce `static class OpcionDelContexto { static Task<OpcionModificador> ObtenerAsync(IGrupoModificadoresRepository grupos, IOpcionModificadorRepository opciones, Guid id, CancellationToken ct); }`. Responde 404 `Opción no encontrada` si no existe o si su grupo está eliminado.
- Produce `EditarOpcionCommand(Guid Id, DatosOpcionDto Datos)`, `CambiarEstadoOpcionCommand(Guid Id, bool? Activa)` → `OpcionDto` y `EliminarOpcionCommand(Guid Id)`.
- Produce los endpoints `PUT opciones/{id:guid}` → 200, `PUT opciones/{id:guid}/estado` (`{ activa }`) → 200 y `DELETE opciones/{id:guid}` → 204.
- Cambia `EliminarGrupoHandler`: inyecta `IOpcionModificadorRepository` y, tras el 409 de "en uso", marca como eliminadas las opciones de `ListarParaModificarAsync(grupo.Id)` con la misma fecha, antes del guardado único (DbContext compartido).

- [ ] **Paso 1: Pruebas que fallan**
  - `"011/RF-06: PUT guarda los cambios y la propia opción no cuenta como repetida"`, más 400/409 como en T-03.
  - `"011/RF-07: PUT estado desactiva y activa"`; `activa` ausente → 400 `El estado es obligatorio`; `"si"` → 400.
  - `"011/RF-08: DELETE responde 204, la quita de la lista y libera el nombre"`.
  - `"011/RF-09: una opción inexistente, eliminada, de un grupo eliminado o de otro restaurante da 404 Opción no encontrada"` (Theory en `PUT`, `estado` y `DELETE`).
  - `"011/RF-10: eliminar un grupo elimina sus opciones"`, en el handler y en el endpoint. Después se puede usar el mismo nombre de opción en otro grupo (Foco 4).
  - Integración `"011/RF-10: eliminar un grupo marca sus opciones en la base"`, comprobado con un `DbContext` nuevo.
  - `"011/RF-11: otros roles reciben 403"` en los tres endpoints.
  - Las pruebas de `EliminarGrupo` de la 009 siguen en verde con su prefijo; se actualiza su constructor.
- [ ] **Paso 2:** el filtro de T-03 (y `Category=Integracion&DisplayName~011/RF-10`) → FAIL.
- [ ] **Paso 3:** implementar; `.http` y glosarios.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): edición, estado y eliminación de opciones (T-04)"`.

### T-05 [RF-12, RF-13]: Opciones activas y grupo completo en el catálogo

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/IGrupoModificadoresRepository.cs` (`GrupoConUso`), `GrupoModificadoresDto.cs`, `apps/api/src/Restaurante.Infrastructure/Persistencia/GrupoModificadoresRepository.cs`, los handlers de 009 que construyen `GrupoConUso` (`CrearGrupo`, `EditarGrupo`, `CambiarEstadoGrupo`), los dobles en memoria de grupos (Application y WebApi)
- Test: `GruposModificadoresEndpointsTests.cs` y `VinculosEndpointsTests.cs` (009, se amplían), `GruposModificadoresIntegracionTests.cs` (se amplía)
- Docs: `modificadores.http`, glosarios (`opcionesActivas`, `completo`)

**Interfaces:**
- Consume: T-01 (`GrupoCompleto.Es`), T-02 (tabla de opciones).
- Cambia:
  ```csharp
  sealed record GrupoConUso(GrupoModificadores Grupo, int PlatillosQueLoUsan, int OpcionesActivas);
  sealed record GrupoModificadoresDto(Guid Id, string Nombre, int Minimo, int Maximo, bool EsObligatorio, bool Activo,
      int PlatillosQueLoUsan, int OpcionesActivas, bool Completo); // Desde(GrupoConUso) usa GrupoCompleto.Es
  ```
- Produce `Task<int> ContarOpcionesActivasAsync(Guid grupoId, CancellationToken ct)` en `IGrupoModificadoresRepository`, para las respuestas de un solo grupo.
- `ListarConUsoAsync`, `ListarDePlatilloAsync` y `ListarDeVariantesAsync` (009) calculan `OpcionesActivas` en la misma consulta, con una subconsulta de conteo, sin una consulta por grupo.

- [ ] **Paso 1: Pruebas que fallan**
  - `"011/RF-13: el catálogo incluye opciones activas y completo"`:
    - grupo de mínimo 2 con 2 opciones activas → `completo: true`;
    - tras desactivar una → `opcionesActivas: 1`, `completo: false` (Foco 3).
  - `"011/RF-13: un grupo sin opciones sale incompleto"`; `"011/RF-13: las opciones inactivas o eliminadas no cuentan"`.
  - `"011/RF-13: los grupos de un platillo y de una variante también llevan opcionesActivas y completo"` (Foco 5).
  - `"011/RF-13: crear, editar y cambiar el estado de un grupo devuelven opcionesActivas y completo"`.
  - Integración `"011/RF-13: el conteo de opciones activas sale en la consulta del catálogo"`, con dos grupos y opciones activas, inactivas y eliminadas.
  - Las pruebas de 009 que comparan el DTO se amplían con los dos campos y conservan su prefijo.
- [ ] **Paso 2:** el filtro de T-03 → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** `dotnet test apps/api --filter "Category=Integracion"` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): opciones activas y grupo completo en el catálogo (T-05)"`.

### T-06 [RF-14, RF-15, RF-17, RF-18]: Pantalla de opciones de un grupo
UI: sí

**Archivos:**
- Crear: `apps/web/src/menu/apiOpciones.ts`, `OpcionesPagina.tsx` (+ `.module.css`), `avisoGrupo.ts`
- Crear: `apps/web/e2e/apiSimuladaOpciones.ts`, `apps/web/e2e/opciones.spec.ts`
- Modificar: `apps/web/src/menu/apiModificadores.ts` (`GrupoModificadores` con `opcionesActivas` y `completo`), `apps/web/src/menu/GruposModificadoresPagina.tsx` (columna, etiqueta y acción), `apps/web/src/App.tsx` (ruta `menu/modificadores/:grupoId/opciones`), `apps/web/e2e/apiSimuladaModificadores.ts` (los dos campos en `grupo()`)
- Test: `apps/web/src/menu/avisoGrupo.test.ts`, `OpcionesPagina.test.tsx`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Consume:
  - endpoints de T-03, T-04 y T-05;
  - `listarGrupos`, `claveGrupos` y `textoRegla` (009);
  - `formatearPrecio` (007);
  - `DialogoConfirmacion`, `mensajeError`, `RutaProtegida` y `MarcoRestaurante`.
- Produce `apiOpciones.ts`:
  ```ts
  type Opcion = { id; grupoId; nombre; precioExtra; orden; activa }
  type DatosOpcion = { nombre; precioExtra; orden }
  claveOpciones(slug, grupoId)
  listarOpciones(token, slug, grupoId)
  crearOpcion(token, slug, grupoId, datos)
  editarOpcion(token, slug, id, datos)
  cambiarEstadoOpcion(token, slug, id, activa)
  eliminarOpcion(token, slug, id)
  ```
- Produce `avisoGrupo.ts`: `avisoIncompleto(minimo: number, activas: number): string`, con el texto exacto de las restricciones globales. N = máx(mínimo, 1); con M = 1 va en singular.
- Produce `formatearCostoExtra(precio: number): string`: `Sin costo` si es 0, `formatearPrecio` en otro caso.
- `OpcionesPagina` toma el grupo de `listarGrupos` (busca por id; si no está, muestra `Grupo no encontrado`). Tras cada cambio invalida `claveOpciones` y `claveGrupos`, así que el aviso y el catálogo se recalculan.
- Produce `simularOpciones(page, slug, grupos, opciones)` con estado. Al cambiar las opciones recalcula `opcionesActivas` y `completo` del grupo simulado, y registra los cuerpos.
- En T-06 el botón `Nueva opción` y `Editar` abren el formulario de T-07. Esta tarea deja un marcador vacío si hace falta, que T-07 sustituye.

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("011/RF-14: el catálogo muestra opciones activas, Incompleto y la acción Opciones")`.
  - `test("011/RF-15: la pantalla muestra la regla, las opciones ordenadas y el costo con formato")`: `$10.50` y `Sin costo` (Foco 1).
  - `test("011/RF-15: un grupo incompleto muestra el aviso en singular y plural")`.
  - `test("011/RF-17: desactivar una opción actualiza la tabla y hace aparecer el aviso")` (Foco 3).
  - `test("011/RF-17: eliminar pide confirmación y quita la fila")`.
  - `test("011/RF-18: otro rol vuelve al inicio")` y `test("011/RF-18: un grupo que no existe muestra Grupo no encontrado")`.
  - Vitest:
    - `avisoGrupo.test.ts` `"011/RF-15: texto del aviso de grupo incompleto"` (Theory: (2, 1), (0, 0), (3, 2));
    - `"011/RF-15: Sin costo para 0 y formato de pesos para el resto"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/opciones.spec.ts)` → FAIL; se hace commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; las de modificadores de 009 siguen verdes; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): pantalla de opciones de un grupo (T-06)"`.

### T-07 [RF-16]: Formulario de opción
UI: sí

**Archivos:**
- Crear: `apps/web/src/menu/FormularioOpcion.tsx` (+ `.module.css`)
- Modificar: `apps/web/src/menu/OpcionesPagina.tsx`, `apps/web/e2e/apiSimuladaOpciones.ts`, `apps/web/e2e/opciones.spec.ts`
- Test: `apps/web/src/menu/FormularioOpcion.test.tsx`

**Interfaces:**
- Consume: T-06 (`apiOpciones.ts`), `leerPrecio` (007) y `CampoFormulario`.
- Produce `FormularioOpcion({ slugRestaurante, token, grupoId, opcion?, onGuardada, onCancelar })`. Su título es `Nueva opción` o `Editar {nombre}`. Valida en el cliente el costo con `leerPrecio` y el orden como entero ≥ 1. Muestra los errores 400/409 en su campo.

- [ ] **Paso 1: Pruebas Playwright que fallan (se hace commit de ellas solas)**
  - `test("011/RF-16: el alta valida en el navegador y crea la opción")`:
    - `1.005` o un orden de `0` muestran el error sin hacer petición (Foco 2);
    - con datos válidos se envía `{ nombre, precioExtra: 10.5, orden: 1 }`.
  - `test("011/RF-16: editar cambia el costo")`.
  - `test("011/RF-16: un nombre repetido muestra el 409 junto al campo")`.
  - Vitest `FormularioOpcion.test.tsx`:
    - `"011/RF-16: contador N/24"`;
    - `"011/RF-16: costo y orden inválidos no llaman a la API"`;
    - `"011/RF-16: errores 400 y 409 junto a su campo"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/opciones.spec.ts)` → FAIL en las nuevas; se hace commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(011): formulario de opción (T-07)"`.

### T-08 [RF-01, RF-13, RF-14]: Prueba de punta a punta de las opciones

**Archivos:**
- Crear: `apps/web/e2e-stack/opciones.spec.ts`
- Docs: `docs/ONBOARDING.md` (qué cubre la suite completa)

**Interfaces:**
- Consume: todo lo anterior y el arranque de `e2e-stack/modificadores.spec.ts`:
  - restaurante `e2e-opc-<marca de tiempo>`;
  - `ADMIN_USERNAME`/`ADMIN_PASSWORD`, con el mensaje `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`;
  - `E2E_BASE_URL`.

- [ ] **Paso 1: Prueba que falla**
  - `test("011/RF-14: un grupo pasa de incompleto a completo al agregarle opciones")`. Flujo:
    1. La plataforma crea el restaurante con su administrador.
    2. En `Modificadores`, crea `Salsas` (mínimo 1, máximo 2) y ve `Incompleto` y `0` en `Opciones`.
    3. En `Opciones`, ve el aviso de grupo incompleto.
    4. Agrega `Verde` (costo 0, orden 1) y `Roja` (costo 5, orden 2) y ve `Sin costo` y `$5.00`.
    5. El aviso desaparece.
    6. En el catálogo, `Salsas` muestra `2` y ya no `Incompleto`.
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/opciones.spec.ts)` → FAIL antes de tener todo desplegado. Si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor.
- [ ] **Paso 3:** ajustar lo necesario, sólo si la prueba revela un fallo real del sistema.
- [ ] **Paso 4:** el mismo comando → PASS; `comando_e2e_stack` completo → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(011): prueba de punta a punta de las opciones (T-08)"`.

## Cobertura RF → tareas

| RF | Tareas | RF | Tareas | RF | Tareas |
|---|---|---|---|---|---|
| RF-01 | T-03, T-08 | RF-07 | T-04 | RF-13 | T-05, T-08 |
| RF-02 | T-01, T-03 | RF-08 | T-01, T-02, T-04 | RF-14 | T-06, T-08 |
| RF-03 | T-02, T-03 | RF-09 | T-04 | RF-15 | T-06 |
| RF-04 | T-02, T-03 | RF-10 | T-04 | RF-16 | T-07 |
| RF-05 | T-03 | RF-11 | T-03, T-04 | RF-17 | T-06 |
| RF-06 | T-04 | RF-12 | T-01, T-05 | RF-18 | T-06 |

- RNF-01 → T-02, T-03.
- RNF-02 → T-02, T-03.
- RNF-03 → proyectos `escritorio`/`movil` (T-06, T-07).
- RNF-04 → migración aditiva (T-02); las pruebas de 005–010 siguen en verde y las del DTO de 009 se amplían (T-05).
