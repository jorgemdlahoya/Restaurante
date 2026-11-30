---
feature: 010-marcar-platillo-o-variante-como-agotado
estado: borrador
---
# Diseño: Marcar platillo o variante como agotado por sucursal (HU-6)

## Enfoque elegido y alternativas descartadas

- **Elegido (decisión del usuario, A): dos tablas de marcas por sucursal.**
  - `platillos_agotados` (sucursal + platillo) y `variantes_agotadas` (sucursal + variante): que exista la fila significa "agotado" y sin fila está disponible (backlog).
  - Son entidades de sucursal (`IEntidadDeSucursal`), así que el filtro global las aísla por restaurante y por sucursal, igual que horarios y cierres (003).
- **Descartado (B): una sola tabla con dos destinos.** Exige un `CHECK` de exclusión e índices parciales; es la misma opción que se descartó en la 009.
- **Descartado (C): sólo variantes agotadas.**
  - Agotar el platillo marcaría todas sus variantes, y una variante creada después aparecería disponible.
  - Volver a disponible no distinguiría lo que estaba agotado por separado.
- **Decisión del usuario: roles (A).**
  - El administrador general puede cambiar la disponibilidad en cualquier sucursal.
  - El administrador de sucursal y el cocinero, en sus sucursales.
  - El cajero sólo consulta.
- **Llamadas del agente (aceptadas por el usuario al seguir las propuestas):**
  - Lo agotado no se reinicia solo (RF-08).
  - Volver a disponible borra la fila: es una marca, no una entidad del menú con historia (Art. 13 aplica a las entidades del menú). Cada fila guarda la fecha y el usuario que lo marcó.
  - Los `PUT` son idempotentes y devuelven el estado resultante.
  - La pantalla vive en `/r/{slug}/disponibilidad` con selector de sucursal. No usa `/r/{slug}/s/{sucursal}`, que es la página pública de la 008.
  - Buscar por nombre sin distinguir mayúsculas ni acentos (`normalize('NFD')`).
  - Las variantes de un platillo agotado no tienen botón: de todos modos no se ofrecen.

## Arquitectura

Sobre la Clean Architecture de 001–009:

- **Domain** (`Menu/`): `PlatilloAgotado` y `VarianteAgotada` (`IEntidadDeSucursal`, sin `IEliminable`) y `VariantesOfrecidas` (función pura de RF-06, que compone `VariantesALaVenta` de la 007).
- **Application** (`Features/Disponibilidad/`):
  - casos de uso `ObtenerDisponibilidad`, `CambiarDisponibilidadPlatillo` y `CambiarDisponibilidadVariante`;
  - `IDisponibilidadRepository` y `MensajesDisponibilidad`;
  - cambian `EliminarPlatillo` (006/009) y `EliminarVariante` (007/009).
- **Infrastructure**: tablas, configuraciones EF, repositorio y migración `Disponibilidad`.
- **WebApi**: `DisponibilidadController` (`[Route("api/r/{slug}/s/{sucursal}/disponibilidad")]`). El `GET` admite `[RequiereRol(AdministradorGeneral, AdministradorSucursal, Cocinero, Cajero)]` y los `PUT` los mismos roles sin el cajero. El acceso a la sucursal lo resuelve `MiddlewareContextoSucursal` (004/RF-15).
- **Frontend** (`apps/web/src/disponibilidad/`): `DisponibilidadPagina`, `ListaDisponibilidad`, `api.ts` y `buscarPlatillos.ts`; enlace "Agotados" en el inicio.

## Componentes

- **`PlatilloAgotado` / `VarianteAgotada`** (Domain): `RestauranteId`, `SucursalId`, `PlatilloId` o `VarianteId`, `MarcadoEn` y `MarcadoPor` (id de usuario). `static Crear(...)`. Cubre: RF-02, RF-03
- **`VariantesOfrecidas.De(categoria, platillo, variantes, platilloAgotado, variantesAgotadas)`** (Domain, puro): aplica primero `VariantesALaVenta.De` (007/RF-14). Si el platillo está agotado, no devuelve ninguna; si no, quita las agotadas. Cubre: RF-06
- **`IDisponibilidadRepository`** (Application + Infrastructure):
  - `ListarPlatillosAgotadosAsync()` y `ListarVariantesAgotadasAsync()`: de la sucursal del contexto, por el filtro global.
  - `ObtenerPlatilloAgotadoAsync(platilloId)` y `ObtenerVarianteAgotadaAsync(varianteId)`: con seguimiento.
  - `ListarMarcasDePlatilloParaModificarAsync(platilloId)` y `ListarMarcasDeVariantesParaModificarAsync(varianteIds)`: de **todas** las sucursales, para RF-07, con `IgnoreQueryFilters` acotado al restaurante del contexto.
  - `Agregar`, `Quitar` y `GuardarCambiosAsync`.
  Cubre: RF-01, RF-02, RF-03, RF-07
- **`ObtenerDisponibilidad`** (Application + WebApi): carga categorías activas, platillos activos y variantes activas en tres consultas, más las dos listas de marcas; arma el árbol en memoria en el orden de RF-01. Cubre: RF-01, RNF-02
- **`CambiarDisponibilidadPlatillo`** (Application + WebApi):
  1. Valida `agotado` (400).
  2. Carga el platillo no eliminado del restaurante (404 "Platillo no encontrado").
  3. Agrega o quita la marca de la sucursal del contexto (idempotente), con `MarcadoPor` del `IUsuarioActual` y `MarcadoEn` del reloj.
  4. Responde con el platillo y sus variantes.
  Cubre: RF-02, RF-04
- **`CambiarDisponibilidadVariante`** (Application + WebApi): igual, con `VarianteDelContexto.ObtenerAsync` (404 "Variante no encontrada", también si su platillo está eliminado). Cubre: RF-03, RF-04
- **`DisponibilidadController`** (WebApi): roles por acción (RF-05); cuerpos con `bool?` (un no booleano da 400 por el enlace del modelo). Cubre: RF-01, RF-02, RF-03, RF-05
- **`EliminarPlatillo` y `EliminarVariante` ampliados** (Application): en el mismo guardado borran las marcas del platillo y de las variantes que se eliminan, en todas las sucursales. Cubre: RF-07
- **Sin tarea programada** que limpie marcas: no existe ningún reinicio. Cubre: RF-08
- **`buscarPlatillos.ts`** (Frontend, puro): `normalizar(texto)` (minúsculas y sin acentos) y `filtrarPorNombre(categorias, texto)`, que conserva la categoría de cada platillo que coincide. Cubre: RF-12
- **`DisponibilidadPagina`** (Frontend):
  - ruta hija de `/r/:slug` con `RutaProtegida` para los cuatro roles de restaurante;
  - selector de sucursal (`listarSucursales` activas para el general, `mi-sesion` para el resto) y la consulta de disponibilidad por sucursal;
  - un 404 de la sucursal muestra "Sucursal no disponible";
  - el aviso de solo lectura para el cajero.
  Cubre: RF-09, RF-13, RF-14
- **`ListaDisponibilidad`** (Frontend):
  - grupos por categoría y botones "Agotado"/"Disponible";
  - "Agotado por el platillo" en las variantes de un platillo agotado, y los avisos de vacío y sin coincidencias;
  - al pulsar, una mutación con `setQueryData` del resultado; si falla, el estado no cambia y se muestra el aviso.
  Cubre: RF-10, RF-11, RF-12
- **Navegación** (Frontend `InicioRestaurante`, `App.tsx`): enlace "Agotados" para los cuatro roles de restaurante; ruta `disponibilidad`. Cubre: RF-09

## Datos

- `platillos_agotados`: `restaurante_id`, `sucursal_id`, `platillo_id`, `marcado_en` y `marcado_por`.
  - Claves foráneas a `restaurantes`, `sucursales` y `platillos` (todas `Restrict`), y `marcado_por` a `usuarios` (`Restrict`).
  - Clave primaria `(sucursal_id, platillo_id)` e índice `(platillo_id)`.
- `variantes_agotadas`: igual con `variante_id` (clave foránea a `variantes`), clave primaria `(sucursal_id, variante_id)` e índice `(variante_id)`.
- Filtro global por convención de sucursal (restaurante y sucursal del contexto). Las limpiezas de RF-07 lo ignoran sólo para la sucursal y siguen acotadas al restaurante.
- Migración `Disponibilidad`, aditiva: crea las dos tablas.

## Manejo de errores

- 400 `ValidationProblemDetails`: `agotado` ("El estado es obligatorio") y `agotada` (igual). Un no booleano da 400 en su campo con `RespuestasProblema.MensajeCuerpoInvalido`.
- 403 "Acceso denegado": un cajero en los `PUT`, o un rol fuera de los cuatro de restaurante.
- 404 "Sucursal no disponible" (middleware de 004), "Platillo no encontrado" y "Variante no encontrada". Nunca 403 por otro restaurante o sucursal.
- Frontend: los errores de la mutación se muestran como aviso general ("No tienes permiso para esta acción." ante 403, con `mensajeError`); el estado no cambia.

## Estrategia de pruebas

- **Domain (xUnit)**:
  - `VariantesOfrecidas` en tabla de casos: todo disponible; una variante agotada; platillo agotado; platillo inactivo con agotados; categoría inactiva (`010/RF-06`).
  - Creación de las marcas (`010/RF-02`, `RF-03`).
- **Application (xUnit, dobles en memoria)**:
  - el árbol de RF-01 con su orden y exclusiones (`010/RF-01`);
  - idempotencia en ambos sentidos (`010/RF-02`, `RF-03`);
  - 404 de platillo y variante, también de un platillo eliminado (`010/RF-04`);
  - limpieza al eliminar un platillo y una variante, en dos sucursales (`010/RF-07`).
- **WebApi (xUnit + `FabricaApi`)**:
  - 200/400/403/404 por endpoint y roles (`010/RF-05`): el cajero lee y no escribe, y el cocinero de A recibe 404 en B;
  - agotar en A no agota en B (RNF-01).
- **Integración (PostgreSQL)**:
  - claves primarias y foráneas;
  - el filtro global de sucursal en las dos tablas;
  - la limpieza real de marcas de dos sucursales al eliminar un platillo con variantes (con seguimiento de EF, lección de 007 y 009);
  - el `GET` en un número fijo de consultas (RNF-02).
- **Frontend (Vitest)**:
  - `buscarPlatillos.ts` con acentos y mayúsculas (`010/RF-12`);
  - `ListaDisponibilidad`: botones, "Agotado por el platillo", error que conserva el estado (`010/RF-10`, `RF-11`).
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**:
  - el enlace del inicio y el selector de sucursal con una y con varias;
  - agotar un platillo y una variante, y volver a disponible;
  - buscar y el aviso sin coincidencias;
  - el cajero en sólo lectura, el aviso de sucursal vacía y el error de la API (`010/RF-09`–`RF-14`).
- **Playwright e2e-stack**: el administrador general crea dos sucursales y un platillo, y lo agota en Centro. Un cocinero de Norte lo ve disponible en Norte y no ve Centro en el selector.
- Todos los nombres llevan el prefijo `010/RF-NN:`.
