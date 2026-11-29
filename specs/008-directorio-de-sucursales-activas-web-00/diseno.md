---
feature: 008-directorio-de-sucursales-activas-web-00
estado: borrador
---
# Diseño: Directorio de sucursales activas (WEB-00)

## Enfoque elegido y alternativas descartadas

- **Elegido (decisión del usuario, enfoque A): un endpoint público nuevo que trae todo en una
  llamada.** `GET /api/r/{slug}/directorio`, anónimo, devuelve las sucursales activas con su estado
  ya calculado, reutilizando el cálculo de la feature 003. La portada `/r/{slug}` lo muestra en
  tarjetas y la página `/r/{slug}/s/{sucursal}` lo usa para saber si la sucursal está disponible.
- **Descartado (B): lista pública más `…/estado` de cada sucursal.** Son N+1 peticiones por carga y
  la pantalla se completa a pedazos.
- **Decisión del usuario:** "Pedir en línea" lleva a la página de la sucursal, que por ahora dice
  "El menú en línea estará disponible pronto"; WEB-01 la rellenará.
- **Llamadas del agente:**
  - La portada pública es `/r/{slug}` (antes redirigía al login); el personal entra por el enlace
    "Acceso del personal".
  - Texto del estado calculado en el backend (única fuente): "Abierto", "Cerrado · abre {día} a las
    {hora}" o "Cerrado por el momento". La feature 003 sigue devolviendo su propio mensaje en
    `…/estado`; ambos salen de la misma calculadora.
  - **Aislamiento del estado por sucursal sin saltarse los filtros** (Art. 12.3): el horario y los
    cierres son entidades de sucursal (`IEntidadDeSucursal`). En vez de `IgnoreQueryFilters`, el
    estado de cada sucursal se calcula en un ámbito de servicios propio con `ContextoSucursalFijo`
    de esa sucursal, de modo que los filtros globales siguen aplicando. Un restaurante tiene pocas
    sucursales, así que el costo de N consultas pequeñas en el servidor es aceptable.
  - Sucursales ordenadas por nombre. Sin sucursales activas: "Por ahora no hay sucursales
    disponibles.". La portada vuelve a pedir el directorio cada minuto.
  - WhatsApp mostrado como `+52 55 1234 5678` y enlazado a `https://wa.me/52…?text=Hola` en pestaña
    nueva (`target="_blank" rel="noopener noreferrer"`).
  - La página de la sucursal no tiene endpoint propio: busca su slug en el directorio. Si no está
    (inexistente o inactiva), redirige a la portada con el aviso "Esa sucursal no está disponible."
    (pasado en el estado de la navegación).
  - Recordar la última sucursal queda fuera de alcance.

## Arquitectura

Sobre la Clean Architecture de 001–007:

- **Application**: consulta `ObtenerDirectorioQuery` con su handler, `DirectorioSucursalDto` y la
  abstracción `IEstadoAtencionPorSucursal` (calcula el estado de una sucursal dada); la calculadora
  de 003 expone además la próxima apertura para componer el texto.
- **Infrastructure**: `EstadoAtencionPorSucursal`, que crea un ámbito por sucursal con
  `IServiceScopeFactory` y `ContextoSucursalFijo` y usa los repositorios de 003.
- **WebApi**: `DirectorioController` con `[EndpointAnonimo]` bajo `/api/r/{slug}`.
- **Frontend**: `apps/web/src/publico/` (portada, tarjeta, página de sucursal, API y formato de
  WhatsApp) registrado en `App.tsx`: el índice de `/r/:slug` muestra la portada y se añade la ruta
  `s/:sucursal`.

## Componentes

- **`CalculadoraEstadoAtencion` ampliada** (Application, 003): además del mensaje de 003, expone la
  próxima apertura (`día` y `hora`) para que el directorio componga su texto, sin duplicar el
  cálculo. Las pruebas de 003 no cambian. Cubre: RF-02
- **`TextoEstadoDirectorio`** (Application, puro): de `abierta` y la próxima apertura produce
  "Abierto", "Cerrado · abre {día} a las {hora}" o "Cerrado por el momento". Cubre: RF-02
- **`IEstadoAtencionPorSucursal` / `EstadoAtencionPorSucursal`** (Application / Infrastructure):
  `Task<EstadoAtencionDetalle> CalcularAsync(Sucursal sucursal, CancellationToken)`; abre un ámbito
  con el contexto de esa sucursal (`ContextoRestauranteFijo` del mismo restaurante y
  `ContextoSucursalFijo` de la sucursal, porque `RestauranteDbContext` usa los dos) y aplica la calculadora con su horario y sus
  cierres vigentes. Cubre: RF-02, RNF-01
- **`ObtenerDirectorio`** (Application + WebApi): lista las sucursales activas del restaurante del
  contexto (filtro global de restaurante), calcula el estado de cada una y devuelve
  `DirectorioSucursalDto { nombre, slug, direccion, whatsApp, abierta, estado }` ordenado por nombre.
  Cubre: RF-01, RF-02, RF-03
- **`DirectorioController`** (WebApi): `GET /api/r/{slug}/directorio` con `[EndpointAnonimo]`; el
  middleware de restaurante de 002 ya responde 404 "Restaurante no disponible". Cubre: RF-01, RF-04,
  RNF-02
- **Portada pública** (Frontend `publico/DirectorioPagina`, `TarjetaSucursal`, `publico/api.ts`,
  `publico/whatsApp.ts`): marca del restaurante (identidad de `DisenoRestaurante`), título "Nuestras
  sucursales", tarjetas, aviso sin sucursales, enlace "Acceso del personal", `refetchInterval` de
  60 s y el aviso "Esa sucursal no está disponible." cuando llega desde RF-11. `whatsApp.ts` da el
  texto legible y el enlace `wa.me`. Cubre: RF-05, RF-06, RF-07, RF-08, RF-09
- **Página de sucursal** (Frontend `publico/SucursalPublicaPagina`): busca el slug en el directorio;
  si está, muestra nombre, aviso, WhatsApp y "Ver todas las sucursales"; si no, redirige a la
  portada con el aviso. Cubre: RF-10, RF-11
- **Rutas** (Frontend `App.tsx`): el índice de `/r/:slug` pasa de `Navigate` al login a la portada;
  se añade `s/:sucursal`. Cubre: RF-05, RF-10

## Datos

- Sin cambios de esquema ni migración. Lee `sucursales`, `horarios_sucursal` y
  `cierres_temporales` de la feature 003.
- Respuesta: `[{ nombre, slug, direccion, whatsApp, abierta, estado }]` (sin paginar).

## Manejo de errores

- 404 "Restaurante no disponible": restaurante inexistente o inactivo (middleware de 002).
- El endpoint no tiene errores de validación (no recibe cuerpo ni parámetros).
- Frontend: restaurante no disponible → la pantalla existente `RestauranteNoDisponible`; fallo al
  cargar el directorio → "No se pudo cargar el directorio. Inténtalo de nuevo."; sucursal no
  disponible → redirección con aviso (RF-11).

## Estrategia de pruebas

- **Application (xUnit)**: `TextoEstadoDirectorio` en tabla de casos (abierta, hoy, mañana, nombre
  del día, sin apertura en 14 días) (`008/RF-02`); la calculadora devuelve la próxima apertura sin
  cambiar los mensajes de 003; el handler filtra inactivas, ordena por nombre y no expone datos
  internos (`008/RF-01`, `RF-03`).
- **Infrastructure (integración con PostgreSQL)**: `EstadoAtencionPorSucursal` usa sólo el horario y
  los cierres de la sucursal indicada aunque otra sucursal del mismo restaurante tenga otro horario
  (`008/RF-02`, RNF-01).
- **WebApi (xUnit + `FabricaApi`)**: 200 anónimo con el formato de RF-01, inactivas excluidas,
  campos internos ausentes (comprobar que el JSON no tiene `telefono`, `prefijo`, `phoneNumberId`,
  `zonaHoraria` ni `id`), aislamiento A/B, 404 de restaurante inexistente o inactivo, y estados
  abierto/cerrado con `IReloj` fijo (`008/RF-01`–`RF-04`).
- **Frontend (Vitest)**: `whatsApp.ts` (formato y enlace), tarjeta con botón habilitado o
  deshabilitado.
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**: portada con tarjetas, WhatsApp, estado y
  botón; sin sucursales; enlace al personal; página de sucursal activa; redirección con aviso de una
  sucursal inexistente (`008/RF-05`–`RF-11`). Las pruebas de 002 que dependieran del índice se
  actualizan.
- **Playwright e2e-stack**: el administrador crea dos sucursales (una desactivada) y la portada
  pública, sin sesión, muestra sólo la activa con su enlace de WhatsApp.
- Todos los nombres llevan el prefijo `008/RF-NN:`.
