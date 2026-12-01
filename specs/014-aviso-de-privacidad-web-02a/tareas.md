---
feature: 014-aviso-de-privacidad-web-02a
estado: borrador
---
# Tareas: Aviso de privacidad (WEB-02a)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que cada restaurante publique su aviso de privacidad desde un archivo JSON que se
recarga sin reiniciar, consultable por API y en la página `/r/{slug}/aviso-de-privacidad`.

**Arquitectura:**
- Domain: `AvisoPrivacidad` y `ValidadorAvisoPrivacidad` (reglas de P-44).
- Application: `IProveedorAvisoPrivacidad` y `ObtenerAvisoPrivacidad`.
- Infrastructure: `ProveedorAvisoPrivacidadArchivos` (singleton, caché por fecha de modificación).
- WebApi: `AvisoPrivacidadController` anónimo; variable `AVISOS_PRIVACIDAD_DIR`.
- Frontend público: `AvisoPrivacidadPagina` y `PiePublico`.

**Stack:** .NET 10, MediatR 12.x, System.Text.Json, xUnit; React + TypeScript + Vite, TanStack
Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/014-aviso-de-privacidad-web-02a/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Base de patrones:
- 008: `DirectorioController` (`[EndpointAnonimo]`, middleware de restaurante), `publico/api.ts`, `DirectorioPagina`, `EncabezadoPublico`, `e2e/apiSimuladaDirectorio.ts`.
- 001: `ConfiguracionEntorno` (variables de entorno), `FabricaApi` (entorno de prueba).
- 012/013: `SucursalPublicaPagina`, `PedidoPagina`.

**Decisión de plan (ubicación de la carpeta de ejemplo):** el diseño dice `avisos/` en la raíz,
pero el gate SDD sólo permite escribir en `apps/web/`, `apps/api/`, `docker-compose.yml` y
`.env.example`. La carpeta del repositorio queda en **`apps/api/avisos/`** y Docker Compose monta
`./apps/api/avisos:/app/avisos:ro`. En producción el servidor puede montar otra carpeta cambiando ese
volumen.

## Restricciones globales

- **Nombres de las pruebas:** `[Fact(DisplayName = "014/RF-NN: …")]`, `it("014/RF-NN: …")`, `test("014/RF-NN: …")`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Archivo (P-44):** `version`, `fechaActualizacion` (`AAAA-MM-DD`), `titulo`, `responsable { razonSocial, nombreComercial?, domicilio, correoContacto, telefonoContacto? }`, `secciones [{ titulo, parrafos[] }]` (≥ 1, cada una con ≥ 1 párrafo no vacío), `textoConsentimiento`, `textoBienvenidaWhatsApp`. Obligatorios con texto no vacío tras `Trim`.
- **Archivos:** `{carpeta}/{slug}.json`; si no existe, `{carpeta}/_predeterminado.json`. La ruta final debe quedar dentro de la carpeta (`Path.GetFullPath` + prefijo).
- **Variable:** `AVISOS_PRIVACIDAD_DIR`; si falta, `avisos` relativo a `AppContext.BaseDirectory`. No es obligatoria (no falla el arranque).
- **API:** `GET /api/r/{slug}/aviso-privacidad`, anónimo; `AvisoPrivacidadDto { version, fechaActualizacion, titulo, responsable { razonSocial, nombreComercial, domicilio, correoContacto, telefonoContacto }, secciones [{ titulo, parrafos }], textoConsentimiento, textoBienvenidaWhatsApp }` (opcionales vacíos → `null`); 404 `Restaurante no disponible` (middleware) y `Aviso de privacidad no disponible`.
- **Log:** archivo inválido con versión anterior → `LogWarning` con ruta y errores; sin versión anterior → `LogError`.
- **Textos de pantalla (exactos):** `Última actualización: {fecha}` con `Intl.DateTimeFormat('es-MX', { dateStyle: 'long' })` (`2026-11-10` → `10 de noviembre de 2026`, sin desfase de zona); `Aviso de privacidad no disponible`; `No se pudo cargar el aviso de privacidad. Inténtalo de nuevo.`; enlace `Aviso de privacidad`.
- **Art. 5:** `docs/context/http/aviso-privacidad.http`, glosarios y `docs/context/architecture-map.md`; `docs/ONBOARDING.md` explica la carpeta de avisos y `_predeterminado.json` (sólo QA/staging).
- **Frontend:** sólo variables de tema; 1440 y 390 px; sin token; `encodeURIComponent` en el slug.

## Foco de revisión

1. **Cambiar el archivo por uno con JSON roto:** se sigue sirviendo la versión anterior y queda una alerta; al corregirlo, se sirve la nueva (T-02).
2. **Slug con `..` o `/`:** nunca se lee fuera de la carpeta (el middleware ya exige un restaurante existente, pero el proveedor también se defiende) (T-02).
3. **Restaurante con archivo propio y también `_predeterminado.json`:** gana el propio (T-02).
4. **`fechaActualizacion` `2026-11-10`:** se muestra `10 de noviembre de 2026` en cualquier zona horaria del navegador (T-04).
5. **Muchas peticiones simultáneas tras cambiar el archivo:** una sola relectura, sin excepciones (T-02).

---

### T-01 [RF-02]: Aviso de privacidad en el dominio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Privacidad/AvisoPrivacidad.cs`, `ValidadorAvisoPrivacidad.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Privacidad/ValidadorAvisoPrivacidadTests.cs`
- Docs: glosarios (aviso de privacidad, versión del aviso)

**Interfaces:**
- Produce:
  ```csharp
  sealed record ResponsableAviso(string? RazonSocial, string? NombreComercial, string? Domicilio, string? CorreoContacto, string? TelefonoContacto);
  sealed record SeccionAviso(string? Titulo, IReadOnlyList<string?>? Parrafos);
  sealed record AvisoPrivacidad(string? Version, string? FechaActualizacion, string? Titulo, ResponsableAviso? Responsable,
      IReadOnlyList<SeccionAviso?>? Secciones, string? TextoConsentimiento, string? TextoBienvenidaWhatsApp);
  static class ValidadorAvisoPrivacidad { static IReadOnlyList<string> Errores(AvisoPrivacidad? aviso); } // "campo: motivo"
  ```

- [ ] **Paso 1: Pruebas que fallan** — `"014/RF-02: valida los campos obligatorios del aviso"` (Theory): el ejemplo del backlog no tiene errores; falta o está en blanco cada obligatorio → un error que nombra el campo; `fechaActualizacion` `10/11/2026` o `2026-02-30` → error; sin secciones, sección sin título o sin párrafos no vacíos → error; `nombreComercial` y `telefonoContacto` vacíos → sin error; `null` → error.
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~014/"` → no compila.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(014): aviso de privacidad en el dominio (T-01)"`.

### T-02 [RF-01, RF-03, RF-04, RF-07]: Lectura de avisos desde archivos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IProveedorAvisoPrivacidad.cs`, `apps/api/src/Restaurante.Infrastructure/Privacidad/ProveedorAvisoPrivacidadArchivos.cs`, `OpcionesAvisosPrivacidad.cs`
- Modificar: `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs`, `apps/api/src/Restaurante.WebApi/Configuracion/ConfiguracionEntorno.cs` (variable opcional), `docker-compose.yml` (volumen y variable), `.env.example` (comentario)
- Crear: `apps/api/avisos/_predeterminado.json` (ejemplo del backlog con datos ficticios), `apps/api/avisos/README.md`
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Privacidad/ProveedorAvisoPrivacidadArchivosTests.cs` (carpeta temporal; no es `Integracion`)
- Docs: `docs/ONBOARDING.md`

**Interfaces:**
- Consume: T-01.
- Produce:
  ```csharp
  interface IProveedorAvisoPrivacidad { Task<AvisoPrivacidad?> ObtenerAsync(string slugRestaurante, CancellationToken ct); }
  sealed record OpcionesAvisosPrivacidad(string Carpeta);
  // ProveedorAvisoPrivacidadArchivos(OpcionesAvisosPrivacidad opciones, ILogger<ProveedorAvisoPrivacidadArchivos> log) : singleton
  ```
- Lee con `System.Text.Json` (`PropertyNameCaseInsensitive = true`), caché por ruta `(fechaModificacionUtc, ultimoValido)`; recarga sólo si cambia la fecha; bloqueo por ruta para que muchas peticiones hagan una sola relectura.

- [ ] **Paso 1: Pruebas que fallan**
  - `"014/RF-01: usa el archivo del restaurante y si falta el predeterminado"` (Foco 3); sin ninguno → `null`.
  - `"014/RF-03: un cambio en el archivo se usa en la siguiente consulta"` (cambia `version` y la fecha de modificación).
  - `"014/RF-04: un archivo nuevo inválido conserva la versión anterior y registra una alerta"` (Foco 1), con un `ILogger` de prueba; sin versión válida previa → `null` y `LogError`; al corregirlo se usa la nueva.
  - `"014/RNF-02: sin cambios no relee el archivo"` (borrar el contenido sin cambiar la fecha no afecta, o contador de lecturas con un envoltorio).
  - `"014/RNF-01: un slug con '..' no sale de la carpeta"` (Foco 2).
  - `"014/RF-07: muchas consultas simultáneas tras un cambio devuelven la versión nueva"` (Foco 5).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~014/"` → no compila.
- [ ] **Paso 3:** implementar; registro en DI; variable en `ConfiguracionEntorno`; Compose y ejemplo.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(014): lectura de avisos de privacidad desde archivos (T-02)"`.

### T-03 [RF-05, RF-06, RF-07]: Endpoint público del aviso

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Privacidad/AvisoPrivacidadDto.cs`, `ObtenerAvisoPrivacidad/ObtenerAvisoPrivacidadQuery.cs`, `ObtenerAvisoPrivacidadHandler.cs`, `MensajesPrivacidad.cs`
- Crear: `apps/api/src/Restaurante.WebApi/Controllers/AvisoPrivacidadController.cs`
- Modificar: `FabricaApi` (carpeta temporal de avisos en el entorno de prueba)
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Privacidad/ObtenerAvisoPrivacidadTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Privacidad/AvisoPrivacidadEndpointsTests.cs`
- Docs: `docs/context/http/aviso-privacidad.http`, glosarios, `docs/context/architecture-map.md`

**Interfaces:**
- Consume: T-02.
- Produce `ObtenerAvisoPrivacidadQuery(string Slug) : IRequest<AvisoPrivacidadDto>`; `MensajesPrivacidad.NoDisponible = "Aviso de privacidad no disponible"`; `AvisoPrivacidadController` en `[Route("api/r/{slug}")]`, `[HttpGet("aviso-privacidad")]`, `[EndpointAnonimo]`.

- [ ] **Paso 1: Pruebas que fallan**
  - `"014/RF-05: GET sin token devuelve el aviso vigente"` con los campos exactos (opcionales vacíos → `null`).
  - `"014/RF-06: restaurante inexistente o inactivo y aviso no disponible dan 404"` (Theory).
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~014/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar; `.http`, glosarios y mapa.
- [ ] **Paso 4:** PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(014): endpoint público del aviso de privacidad (T-03)"`.

### T-04 [RF-08, RF-09]: Página del aviso
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/apiAviso.ts`, `AvisoPrivacidadPagina.tsx` (+ `.module.css`, `.test.tsx`), `apps/web/e2e/apiSimuladaAviso.ts`, `apps/web/e2e/avisoPrivacidad.spec.ts`
- Modificar: `apps/web/src/App.tsx` (ruta `aviso-de-privacidad` bajo `/r/:slug`)

**Interfaces:**
- Consume: T-03.
- Produce `claveAviso(slug)`, `obtenerAviso(slug)` (sin token), `fechaLarga(iso: string): string`; `simularAviso(page, slug, aviso | { estado })`.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)**
  - `test("014/RF-08: la página muestra título, fecha, responsable y secciones")`.
  - `test("014/RF-09: aviso no disponible y error de carga")`.
  - Vitest: `"014/RF-08: fecha larga sin desfase de zona"` (Foco 4), `"014/RF-08: responsable sin opcionales"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/avisoPrivacidad.spec.ts)` → FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(014): página del aviso de privacidad (T-04)"`.

### T-05 [RF-10]: Enlace al aviso en las páginas públicas
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/PiePublico.tsx` (+ `.module.css`)
- Modificar: `DirectorioPagina.tsx`, `SucursalPublicaPagina.tsx`, `PedidoPagina.tsx`, `apps/web/e2e/avisoPrivacidad.spec.ts`
- Docs: `docs/context/architecture-map.md`

**Interfaces:**
- Produce `PiePublico({ slug, children? })`: pie con el enlace "Aviso de privacidad" (y los enlaces que cada página ya tenía, como "Acceso del personal").

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas)** — `test("014/RF-10: el directorio, la sucursal y Tu pedido enlazan al aviso")`: en cada página el enlace lleva a `/r/la-esquina/aviso-de-privacidad`; las pruebas de 008, 012 y 013 siguen verdes sin tocarlas.
- [ ] **Paso 2:** FAIL; commit de la prueba sola.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(014): enlace al aviso en las páginas públicas (T-05)"`.

### T-06 [RF-05, RF-08, RF-10]: Prueba de punta a punta del aviso

**Archivos:**
- Crear: `apps/web/e2e-stack/avisoPrivacidad.spec.ts`
- Docs: `docs/ONBOARDING.md` (qué cubre la suite completa)

**Interfaces:**
- Consume: el arranque de `e2e-stack/directorio.spec.ts` (008): restaurante `e2e-aviso-<marca de tiempo>`, `ADMIN_USERNAME`/`ADMIN_PASSWORD` con `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`; el sistema levantado con `apps/api/avisos/_predeterminado.json` montado.

- [ ] **Paso 1: Prueba que falla** — `test("014/RF-08: un restaurante nuevo muestra el aviso de ejemplo")`: la plataforma crea el restaurante; el cliente abre `/r/{slug}`, pulsa "Aviso de privacidad" y ve el título y la primera sección del ejemplo.
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/avisoPrivacidad.spec.ts)` → FAIL antes de desplegar. Si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor.
- [ ] **Paso 3:** ajustar sólo si revela un fallo real.
- [ ] **Paso 4:** PASS; `comando_e2e_stack` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(014): prueba de punta a punta del aviso de privacidad (T-06)"`.

## Cobertura RF → tareas

| RF | Tareas |
|---|---|
| RF-01 | T-02 |
| RF-02 | T-01 |
| RF-03 | T-02 |
| RF-04 | T-02 |
| RF-05 | T-03, T-06 |
| RF-06 | T-03 |
| RF-07 | T-02, T-03 |
| RF-08 | T-04, T-06 |
| RF-09 | T-04 |
| RF-10 | T-05, T-06 |
