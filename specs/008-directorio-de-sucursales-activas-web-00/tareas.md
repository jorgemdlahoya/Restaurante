---
feature: 008-directorio-de-sucursales-activas-web-00
estado: borrador
---
# Tareas: Directorio de sucursales activas (WEB-00)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** que la portada pública `/r/{slug}` muestre las sucursales activas del restaurante con
su WhatsApp y su estado de atención, y que cada sucursal tenga su página `/r/{slug}/s/{sucursal}`.

**Arquitectura:** un endpoint anónimo `GET /api/r/{slug}/directorio` lista las sucursales activas
del restaurante del contexto y calcula el estado de cada una reutilizando la calculadora de 003.
Para no saltarse los filtros globales (horario y cierres son de sucursal), el estado de cada
sucursal se pide en un ámbito de servicios propio con el contexto de restaurante y de sucursal
fijados, y dentro se usa el mismo flujo de 003. En el frontend, `apps/web/src/publico/` aporta la
portada y la página de sucursal.

**Stack:** .NET 10, MediatR 12.x, xUnit con `FabricaApi`; React + TypeScript + Vite, TanStack Query,
Vitest + Testing Library, Playwright.

**Spec:** `specs/008-directorio-de-sucursales-activas-web-00/requerimiento.md` y `diseno.md`;
constitución en `specs/000-constitucion/`. Código base: 002 (`MiddlewareContextoRestaurante`,
`ContextoRestaurante`, `DisenoRestaurante`, `RestauranteNoDisponible`, `EndpointAnonimo`) y 003
(`CalculadoraEstadoAtencion`, `ObtenerEstadoAtencionHandler`, `ContextoSucursal`,
`EstadoSucursalController`, `ISucursalRepository`).

**Ubicación del cálculo por sucursal:** el diseño lo sitúa en Infrastructure; se coloca en
**WebApi** (`WebApi/Directorio/EstadoAtencionPorSucursal.cs`) porque los contextos ajustables
(`ContextoRestaurante.Establecer`, `ContextoSucursal.Establecer`) viven ahí y así no hace falta crear
un `DbContext` con `new` (Art. 8.3). La interfaz sigue en Application.

## Restricciones globales

- Tests con el RF calificado: `[Fact(DisplayName = "008/RF-NN: …")]`, `it("008/RF-NN: …")`, `test("008/RF-NN: …")`. Las pruebas de 002/003 que haya que tocar conservan su prefijo.
- `dotnet`: anteponer `PATH=/root/.dotnet:$PATH`. Ejecutar `npx` desde `apps/web`, nunca desde la raíz del repositorio.
- API: `GET /api/r/{slug}/directorio` con `[EndpointAnonimo]`; respuesta `[{ nombre, slug, direccion, whatsApp, abierta, estado }]` ordenada por nombre, sin paginar, sólo sucursales activas. Nunca incluye `id`, `telefono`, `prefijo`, `phoneNumberId` ni `zonaHoraria`.
- Textos de estado (backend): `Abierto`, `Cerrado · abre {día} a las {hora}` (`{día}` = `hoy`, `mañana` o el nombre del día en minúsculas de 003; `{hora}` = `HH:mm`), `Cerrado por el momento`. El mensaje de 003 (`Estamos cerrados, abrimos …` / `Estamos cerrados por el momento`) no cambia.
- 404 de restaurante inexistente o inactivo: título `Restaurante no disponible` (middleware de 002).
- WhatsApp: guardado como `+52XXXXXXXXXX`; mostrado `+52 55 1234 5678` (grupos 2-4-4 tras `+52`); enlace `https://wa.me/525512345678?text=Hola` con `target="_blank"` y `rel="noopener noreferrer"`.
- Textos de pantalla: título `Nuestras sucursales`; botón `Pedir en línea` (enlace a `/r/{slug}/s/{sucursal}` si está abierta; botón deshabilitado si está cerrada); `Por ahora no hay sucursales disponibles.`; enlace `Acceso del personal` a `/r/{slug}/login`; error `No se pudo cargar el directorio. Inténtalo de nuevo.`; página de sucursal: `El menú en línea estará disponible pronto` y enlace `Ver todas las sucursales` a `/r/{slug}`; aviso tras redirección: `Esa sucursal no está disponible.`
- La portada vuelve a pedir el directorio cada 60 s (`refetchInterval: 60_000`); las peticiones públicas no llevan token.
- Art. 5: el endpoint nuevo actualiza `docs/context/http/directorio.http` (nuevo) y los glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`); las rutas y componentes nuevos, `docs/context/architecture-map.md`.
- Frontend: sólo variables de tema; escritorio 1440 px y móvil 390 px.

## Foco de revisión

1. **Turno que cruza la medianoche consultado de madrugada**: la sucursal sale `Abierto` en el directorio (T-02).
2. **Dos sucursales del mismo restaurante con horarios distintos**: cada una muestra su propio estado; el horario de una nunca afecta a la otra (T-02, RNF-01).
3. **Personal con sesión abierta que visita `/r/{slug}`**: ve el directorio sin errores y la petición no lleva token (T-04).
4. **El refresco cada minuto falla**: las tarjetas ya mostradas siguen en pantalla y se ve el aviso de error (T-04).
5. **Abrir directamente `/r/{slug}/s/{sucursal}` de una sucursal desactivada**: vuelve a la portada con `Esa sucursal no está disponible.` (T-05).

---

### T-01 [RF-02]: Próxima apertura y texto de estado del directorio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Sucursales/EstadoAtencion/EstadoAtencionDetalle.cs`
- Crear: `apps/api/src/Restaurante.Application/Features/Directorio/TextoEstadoDirectorio.cs`
- Modificar: `apps/api/src/Restaurante.Application/Features/Sucursales/EstadoAtencion/CalculadoraEstadoAtencion.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Directorio/TextoEstadoDirectorioTests.cs`, `apps/api/tests/Restaurante.Application.Tests/Features/Sucursales/CalculadoraEstadoAtencionTests.cs` (casos nuevos)
- Docs: glosarios (`EstadoAtencionDetalle`, `TextoEstadoDirectorio`)

**Interfaces:**
- Produce: `sealed record EstadoAtencionDetalle(bool Abierta, string? DiaApertura, string? HoraApertura)` — ambos nulos si está abierta o si no abre en `DiasDeBusqueda`.
- Produce: `CalculadoraEstadoAtencion.CalcularDetalle(DateTimeOffset ahora, TimeZoneInfo zona, IReadOnlyList<HorarioDia> horario, IReadOnlyList<CierreTemporal> cierres) : EstadoAtencionDetalle`; `Calcular(...)` existente pasa a construir su `EstadoAtencionDto` a partir de `CalcularDetalle` con los mismos textos.
- Produce: `static class TextoEstadoDirectorio { const string Abierto = "Abierto"; const string SinApertura = "Cerrado por el momento"; static string De(EstadoAtencionDetalle detalle); }`.

- [ ] **Paso 1: Pruebas que fallan**
  - `"008/RF-02: el texto del directorio según el estado"` (Theory) → abierta → `Abierto`; `("hoy","18:00")` → `Cerrado · abre hoy a las 18:00`; `("mañana","09:00")` → `Cerrado · abre mañana a las 09:00`; `("lunes","13:30")` → `Cerrado · abre lunes a las 13:30`; cerrada sin apertura → `Cerrado por el momento`.
  - `"008/RF-02: el detalle trae la próxima apertura"` → con el reloj y horario de un caso de 003 cerrado, `CalcularDetalle` devuelve `Abierta == false`, `DiaApertura == "mañana"`, `HoraApertura == "09:00"`; abierto → ambos nulos.
  - Todas las pruebas de 003 de la calculadora siguen en verde sin cambios.
- [ ] **Paso 2:** `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~008/|DisplayName~003/"` → no compila.
- [ ] **Paso 3:** implementar (refactor de la calculadora sin cambiar su resultado).
- [ ] **Paso 4:** el mismo filtro → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(008): próxima apertura y texto de estado del directorio (T-01)"`.

### T-02 [RF-01, RF-02, RF-03, RF-04]: Endpoint público del directorio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IEstadoAtencionPorSucursal.cs`
- Crear: `apps/api/src/Restaurante.Application/Features/Sucursales/EstadoAtencion/ObtenerDetalleEstadoQuery.cs` (+ handler)
- Crear: `apps/api/src/Restaurante.Application/Features/Directorio/DirectorioSucursalDto.cs`, `ObtenerDirectorio/ObtenerDirectorioQuery.cs`, `ObtenerDirectorioHandler.cs`
- Crear: `apps/api/src/Restaurante.WebApi/Directorio/EstadoAtencionPorSucursal.cs`, `apps/api/src/Restaurante.WebApi/Controllers/DirectorioController.cs`
- Modificar: `apps/api/src/Restaurante.WebApi/DependencyInjection.cs` (registro scoped de `IEstadoAtencionPorSucursal`)
- Test: `apps/api/tests/Restaurante.WebApi.Tests/Directorio/DirectorioEndpointsTests.cs`, `apps/api/tests/Restaurante.Application.Tests/Features/Directorio/ObtenerDirectorioTests.cs`
- Docs: `docs/context/http/directorio.http` (nuevo), glosarios, `docs/context/architecture-map.md` (endpoint y ámbito por sucursal)

**Interfaces:**
- Consume: `EstadoAtencionDetalle`, `CalculadoraEstadoAtencion.CalcularDetalle`, `TextoEstadoDirectorio` (T-01); `ISucursalRepository` (`ListarAsync`, `ObtenerHorarioAsync`), `ICierreTemporalRepository.ListarDesdeAsync`, `IReloj`, `IContextoRestaurante`.
- Produce: `ObtenerDetalleEstadoQuery() : IRequest<EstadoAtencionDetalle>` (mismo cálculo que `ObtenerEstadoAtencionHandler` para la sucursal del contexto; comparten la carga de horario y cierres sin duplicarla).
- Produce: `interface IEstadoAtencionPorSucursal { Task<EstadoAtencionDetalle> CalcularAsync(Guid restauranteId, Guid sucursalId, CancellationToken ct); }`. Implementación en WebApi: crea un ámbito con `IServiceScopeFactory`, llama a `ContextoRestaurante.Establecer(restauranteId)` y `ContextoSucursal.Establecer(sucursalId)` de ese ámbito y envía `ObtenerDetalleEstadoQuery` con su `IMediator`. Así funcionan igual los repositorios reales y los dobles de `FabricaApi`.
- Produce: `sealed record DirectorioSucursalDto(string Nombre, string Slug, string Direccion, string WhatsApp, bool Abierta, string Estado)`; `ObtenerDirectorioQuery() : IRequest<IReadOnlyList<DirectorioSucursalDto>>` (activas del restaurante del contexto, por `Nombre` ordinal).
- Produce: `DirectorioController` con `[Route("api/r/{slug}")]`, `[HttpGet("directorio")]` y `[EndpointAnonimo]`.

- [ ] **Paso 1: Pruebas que fallan**
  - `"008/RF-01: el directorio sin sesión lista las activas por nombre"` → `Norte` y `Centro` activas, `Sur` inactiva → `["Centro", "Norte"]` con `nombre`, `slug`, `direccion`, `whatsApp`, `abierta`, `estado`; petición sin `Authorization`.
  - `"008/RF-02: cada sucursal trae su estado con su propio horario"` (Foco 2) → con `IReloj` fijo, `Centro` abierta (`Abierto`) y `Norte` cerrada (`Cerrado · abre mañana a las 09:00`).
  - `"008/RF-02: un turno que cruza la medianoche está abierto de madrugada"` (Foco 1) y `"008/RF-02: sin apertura en 14 días dice Cerrado por el momento"`.
  - `"008/RF-03: no expone datos internos"` → el JSON de cada elemento tiene exactamente las seis propiedades; no hay `id`, `telefono`, `prefijo`, `phoneNumberId` ni `zonaHoraria`.
  - `"008/RF-01: el directorio de A no muestra sucursales de B"` (RNF-01).
  - `"008/RF-04: restaurante inexistente o inactivo da 404 Restaurante no disponible"` (Theory).
  - `"008/RF-01: sin sucursales activas devuelve una lista vacía"`.
  - Las pruebas de 003 de `…/estado` siguen en verde.
- [ ] **Paso 2:** filtro `DisplayName~008/` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** el mismo filtro y `DisplayName~003/` → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(008): endpoint público del directorio (T-02)"`.

### T-03 [RF-06, RF-07]: Formato de WhatsApp, API pública y tarjeta de sucursal

**Archivos:**
- Crear: `apps/web/src/publico/whatsApp.ts`, `apps/web/src/publico/api.ts`, `apps/web/src/publico/TarjetaSucursal.tsx` (+ `.module.css`)
- Test: `apps/web/src/publico/whatsApp.test.ts`, `TarjetaSucursal.test.tsx`

**Interfaces:**
- Produce (`whatsApp.ts`): `formatearWhatsApp(numero: string): string` (`"+525512345678"` → `"+52 55 1234 5678"`; un valor que no tenga 12 dígitos tras `+` se devuelve tal cual); `enlaceWhatsApp(numero: string): string` (`"https://wa.me/525512345678?text=Hola"`).
- Produce (`api.ts`): `type SucursalDirectorio = { nombre: string; slug: string; direccion: string; whatsApp: string; abierta: boolean; estado: string }`; `claveDirectorio(slug: string)`; `obtenerDirectorio(slug: string): Promise<SucursalDirectorio[]>` (sin token).
- Produce: `TarjetaSucursal({ slugRestaurante, sucursal })`: `article` con encabezado del nombre, dirección, enlace de WhatsApp (texto formateado, `target="_blank"`, `rel="noopener noreferrer"`), estado y "Pedir en línea" (`Link` a `/r/{slug}/s/{sucursal}` si `abierta`; `button` deshabilitado si no).

- [ ] **Paso 1: Pruebas que fallan**
  - `"008/RF-06: formatea el WhatsApp y arma el enlace"` (`it.each`) → `"+525512345678"` → `"+52 55 1234 5678"` y `"https://wa.me/525512345678?text=Hola"`; `"5512345678"` → se devuelve igual.
  - `"008/RF-06: la tarjeta enlaza al WhatsApp en una pestaña nueva"` → `href`, `target`, `rel`.
  - `"008/RF-07: abierta, Pedir en línea lleva a la página de la sucursal"`; `"008/RF-07: cerrada, el botón está deshabilitado y se ve el estado"`.
- [ ] **Paso 2:** `(cd apps/web && npx vitest run src/publico)` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** el mismo comando → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(008): formato de WhatsApp y tarjeta de sucursal (T-03)"`.

### T-04 [RF-05, RF-07, RF-08, RF-09]: Portada pública con el directorio
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/DirectorioPagina.tsx` (+ `.module.css`), `apps/web/e2e/apiSimuladaDirectorio.ts`, `apps/web/e2e/directorio.spec.ts`
- Modificar: `apps/web/src/App.tsx` (el índice de `/r/:slug` pasa a `DirectorioPagina`)
- Test: `apps/web/src/publico/DirectorioPagina.test.tsx`
- Docs: `docs/context/architecture-map.md` (ruta y componentes)

**Interfaces:**
- Consume: `obtenerDirectorio`, `claveDirectorio`, `TarjetaSucursal` (T-03), la identidad de `DisenoRestaurante` (`useOutletContext<Identidad>()`) y su encabezado de marca.
- Produce: `DirectorioPagina` (pública, sin `RutaProtegida`): título `Nuestras sucursales`, tarjetas, aviso sin sucursales, error de carga, enlace `Acceso del personal`, `refetchInterval: 60_000`, y el aviso `Esa sucursal no está disponible.` cuando `location.state?.sucursalNoDisponible` es `true` (lo usa T-05).
- Produce (`apiSimuladaDirectorio.ts`): `type SucursalDirectorioSimulada`, `sucursalDirectorio(parcial)`, `simularDirectorio(page, slug, sucursales)` con registro de peticiones (incluida la cabecera `authorization`).

- [ ] **Paso 1: Pruebas Playwright que fallan (commit sola)**
  - `test("008/RF-05: la portada muestra las sucursales con su estado")` → `/r/la-esquina`: título, dos tarjetas en orden, dirección, `+52 55 1234 5678`, `Abierto` y `Cerrado · abre mañana a las 09:00`.
  - `test("008/RF-07: Pedir en línea lleva a la sucursal abierta y está deshabilitado en la cerrada")`.
  - `test("008/RF-08: sin sucursales activas se ve el aviso")`.
  - `test("008/RF-09: el enlace Acceso del personal lleva al login")`.
  - `test("008/RF-05: con sesión del personal la portada se ve y no envía token")` (Foco 3).
  - Vitest `DirectorioPagina.test.tsx`: `"008/RF-09: si falla el refresco las tarjetas siguen y se ve el error"` (Foco 4).
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/directorio.spec.ts)` → FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; el resto de la suite (incluidas 002/003) sigue verde; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(008): portada pública con el directorio (T-04)"`.

### T-05 [RF-10, RF-11]: Página pública de una sucursal
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/SucursalPublicaPagina.tsx` (+ `.module.css`)
- Modificar: `apps/web/src/App.tsx` (ruta hija `s/:sucursal` de `/r/:slug`), `apps/web/e2e/directorio.spec.ts`
- Test: `apps/web/src/publico/SucursalPublicaPagina.test.tsx`

**Interfaces:**
- Consume: `obtenerDirectorio`, `claveDirectorio`, `formatearWhatsApp`, `enlaceWhatsApp` (T-03), `simularDirectorio` (T-04).
- Produce: `SucursalPublicaPagina`: busca `:sucursal` en el directorio; si está, muestra su nombre, `El menú en línea estará disponible pronto`, el WhatsApp y `Ver todas las sucursales`; si no, `Navigate` a `/r/{slug}` con `state: { sucursalNoDisponible: true }`.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit sola)**
  - `test("008/RF-10: la página de una sucursal activa avisa que el menú llegará pronto")` → nombre, aviso, enlace de WhatsApp y `Ver todas las sucursales` vuelve a la portada.
  - `test("008/RF-11: una sucursal inexistente o inactiva vuelve al directorio con aviso")` (Foco 5).
  - Vitest: `"008/RF-11: mientras carga no redirige"` (no navega antes de tener el directorio).
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/directorio.spec.ts)` → FAIL en las nuevas; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** las pruebas → PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(008): página pública de una sucursal (T-05)"`.

### T-06 [RF-01, RF-05]: Prueba de punta a punta del directorio

**Archivos:**
- Crear: `apps/web/e2e-stack/directorio.spec.ts`
- Docs: `docs/ONBOARDING.md` (qué cubre la suite completa)

**Interfaces:**
- Consume: todo lo anterior y el arranque de `e2e-stack/sucursales.spec.ts` (restaurante `e2e-dir-<marca de tiempo>`, `ADMIN_USERNAME`/`ADMIN_PASSWORD` con `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`, `E2E_BASE_URL`).

- [ ] **Paso 1: Prueba que falla**
  - `test("008/RF-05: la portada pública muestra sólo las sucursales activas")`. Flujo: la plataforma crea el restaurante con su administrador; el administrador crea `Centro` y `Norte` (WhatsApp únicos derivados de la marca de tiempo) y desactiva `Norte`; en un contexto de navegador nuevo, sin sesión, `/r/<slug>` muestra `Centro` con su enlace `wa.me` y no muestra `Norte`.
- [ ] **Paso 2:** `docker compose up -d --build`, `set -a; . ./.env; set +a` y `(cd apps/web && npx playwright test --config playwright.stack.config.ts e2e-stack/directorio.spec.ts)` → FAIL antes de tener todo desplegado (si el contenedor no alcanza NuGet, se valida en la aceptación en el servidor).
- [ ] **Paso 3:** ajustar lo necesario (sólo si la prueba revela un fallo real del sistema).
- [ ] **Paso 4:** el mismo comando → PASS; `comando_e2e_stack` completo → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(008): prueba de punta a punta del directorio (T-06)"`.

## Cobertura RF → tareas

| RF | Tareas | RF | Tareas | RF | Tareas |
|---|---|---|---|---|---|
| RF-01 | T-02, T-06 | RF-05 | T-04, T-06 | RF-09 | T-04 |
| RF-02 | T-01, T-02 | RF-06 | T-03 | RF-10 | T-05 |
| RF-03 | T-02 | RF-07 | T-03, T-04 | RF-11 | T-05 |
| RF-04 | T-02 | RF-08 | T-04 | | |

RNF-01 → T-02 · RNF-02 → T-02 (`[EndpointAnonimo]`) · RNF-03 → proyectos `escritorio`/`movil` (T-04, T-05) · RNF-04 → sin migración; pruebas de 002/003 en verde (T-01, T-02, T-04).
