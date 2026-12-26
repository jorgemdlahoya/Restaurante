# Mapa de arquitectura

Solución .NET en `apps/api/` (`Restaurante.sln`), proyectos `net10.0`.

## Capas

| Capa | Proyecto | Responsabilidad |
|------|----------|-----------------|
| Domain | `src/Restaurante.Domain` | Entidades y reglas de negocio. Sin dependencias. |
| Application | `src/Restaurante.Application` | Casos de uso (commands, handlers, validators) y puertos. |
| Infrastructure | `src/Restaurante.Infrastructure` | Persistencia y servicios externos. |
| WebApi | `src/Restaurante.WebApi` | Controllers, configuración por entorno y `Program.cs`. |

## Dependencias permitidas

```
WebApi → Application, Infrastructure
Infrastructure → Application
Application → Domain
Domain → (nada)
```

Reglas verificadas por `tests/Restaurante.Architecture.Tests` (001/RNF-02):
`Domain` no depende de `Application`, `Infrastructure`, `WebApi`, `MediatR` ni
`Microsoft.EntityFrameworkCore`; `Application` no depende de `Infrastructure` ni `WebApi`.

## Filtros y seguridad (WebApi)

En `src/Restaurante.WebApi/Filtros/` y `Seguridad/`:

- `RequiereRol(...)`: filtro de autorización por rol (claim `role`). Sin token válido responde
  401 y con otro rol 403, ambos como `ProblemDetails`. Todo endpoint lo exige salvo los marcados
  con `EndpointAnonimo` (login; `/health` no es un controller).
- `EndpointAnonimo`: marca explícita de endpoint sin autenticación; una prueba de guarda
  (`GuardaEndpointsTests`) falla si un endpoint no declara ninguna de las dos cosas.
- `FiltroExcepciones`: traduce excepciones de aplicación a `ProblemDetails` (validación 400,
  credenciales 401, no encontrado 404, conflicto 409, resto 500 sin detalles internos).
  `ConflictoCamposException` (005) da 409 `Conflicto` con `errors` por campo en camelCase
  (`RespuestasProblema.ConClavesCamelCase`).
- `RespuestasProblema`: construye los 400 de validación con una única forma (también para los
  fallos de enlace del modelo). Un fallo de enlace de un parámetro de consulta (`?pagina=abc`) conserva su nombre
  como clave (`errors.pagina`); los de cuerpo siguen como `x` (de `$.x`) o `cuerpo`.
- Orden del pipeline: `UseExceptionHandler` → `UseStatusCodePages` → (Swagger en Development) → `UseCors` →
  `UseAuthentication` → `MiddlewareSesionUsuario` → `MiddlewareContextoRestaurante` →
  `MiddlewareContextoSucursal` → controllers.
- `UsuarioActual` (scoped, implementa `IUsuarioActual`: `Id`, `Rol`, `Sucursales`): contenedor por petición que
  fija `MiddlewareSesionUsuario` con `Establecer(usuario)`; lleva los datos vigentes en base de datos, no los
  del token. Leerlo sin usuario fijado lanza `InvalidOperationException`.
- `MiddlewareSesionUsuario` (en `Program.cs` justo después de `UseAuthentication()`, antes del de restaurante y
  también en `/api/plataforma…`; 004/RF-13, RF-14): sólo actúa si la petición está autenticada. Carga al
  usuario del claim `sub` con `IUsuarioRepository.ObtenerParaSesionAsync` (por clave primaria, sin filtro de
  restaurante) y responde 401 `Sesión no válida` / `Vuelve a iniciar sesión.` (constantes
  `TituloSesionInvalida` y `DetalleSesionInvalida`, con `WWW-Authenticate: Bearer`) si falta el claim `sello` o
  no es un Guid, el usuario no existe, está inactivo o su `SelloSesion` es otro. Si todo cuadra,
  `UsuarioActual.Establecer(usuario)`.
- `ContextoRestaurante` (scoped, implementa `IContextoRestaurante`) y `MiddlewareContextoRestaurante`
  (en `Program.cs` justo después de `MiddlewareSesionUsuario`). Reglas en orden: (1) `/api/plataforma…` no fija
  contexto aunque llegue un token de restaurante; (2) token autenticado con `restaurant_id`:
  `ObtenerPorIdAsync`; inexistente o inactivo → 401 `No autenticado` / `El restaurante no está activo.` con
  `WWW-Authenticate: Bearer`; en `/api/r/{slug}…` con un `slug` (en minúsculas) distinto del suyo → 404
  `Restaurante no disponible`; si no, `Establecer(id)`; (3) `/api/r/{slug}…` sin restaurante en el token
  busca por el `slug` en minúsculas y responde 404 `Restaurante no disponible` si no existe o está
  inactivo; si no, `Establecer(id)`; (4) en el resto, ámbito de plataforma. Las respuestas se escriben con
  `RespuestasProblema.EscribirAsync`.
- `MiddlewareContextoSucursal` (tras el de restaurante): fija `ContextoSucursal` en
  `/api/r/{slug}/s/{sucursal}…` o responde 404 `Sucursal no disponible` (ver la sección de sucursales).
- `UsuariosController` bajo `api/r/{slug}/usuarios` (`administrador_general` y `administrador_sucursal`; cajero y
  cocinero → 403). El alcance fino lo deciden los handlers con `ResolutorActor` y `AlcanceGestionUsuarios` (ver la
  sección de la feature 004); el filtro global por contexto aísla los usuarios de cada restaurante (otro
  restaurante → 404).
- `MiSesionController`: `GET /api/r/{slug}/mi-sesion` (cualquier rol de restaurante; 004/RF-16).
- `IdentidadController`: `GET /api/r/{slug}/identidad` (anónimo; nombre, paleta y logo del restaurante).
- Logins: `AuthController` (`POST /api/r/{slug}/auth/login`) y `PlataformaAuthController`
  (`POST /api/plataforma/auth/login`) envían el mismo `IniciarSesionCommand`; el filtro global decide qué
  usuarios existen en cada ámbito.

JWT: HS256, emisor `restaurante-api`, audiencia `restaurante-web`, `ClockSkew = 0`.

## Arranque

Orden en `Program.cs`: **configuración** (`ConfiguracionEntorno.Cargar`, falla sin construir el
host si es inválida) → **host** (servicios y pipeline) → **migraciones** (sólo con
`APPLY_MIGRATIONS=true`) → **administrador inicial** (sólo si no hay usuarios; `ADMIN_USERNAME` /
`ADMIN_PASSWORD`) → **servir peticiones**. Los pasos 3 y 4 los orquesta `SecuenciaArranque`; si
fallan, el proceso termina con código 1.

Variables de entorno: `DB_CONNECTION_STRING`, `JWT_SIGNING_KEY` (>= 32 caracteres),
`CORS_ALLOWED_ORIGINS`, `APPLY_MIGRATIONS`, `ADMIN_USERNAME`, `ADMIN_PASSWORD`. Los errores de
configuración nombran la variable y el motivo, nunca el valor.

## Salud, CORS y Swagger

- `GET /health`: anónimo; 200 si la base de datos responde, 503 si no.
- CORS: política `OrigenesPermitidos` con los orígenes de `CORS_ALLOWED_ORIGINS` (lista separada
  por comas de orígenes `http(s)://host[:puerto]` sin ruta ni barra final). Se rechaza `*`
  (Art. 1.4: nunca `AllowAnyOrigin`).
- Swagger/OpenAPI con esquema Bearer: sólo en el entorno `Development`.

## Despliegue (Docker)

`docker-compose.yml` define `db` (PostgreSQL 16, volumen `datos-db`, healthcheck) y `api`
(`apps/api/Dockerfile`, puerto 5000 -> 8080, `APPLY_MIGRATIONS=true`). La configuración llega por
`.env` (plantilla `.env.example`, sin secretos). Ver `docs/ONBOARDING.md`. La imagen de la API instala
`tzdata` (la imagen base no lo trae): las zonas horarias de las sucursales (`America/Mexico_City`, etc.)
dependen de ella para resolver el horario y el estado de atención.

El servicio `web` (`apps/web/Dockerfile`: etapa `node:22-alpine` con `npm ci && npm run build`, etapa
`nginx:alpine` con `dist/`; puerto 8080 -> 80, `depends_on: api`) sirve la SPA con
`apps/web/nginx.conf`: `/api/` y `/health` se reenvían a `http://api:8080` (cabeceras `Host` y
`X-Forwarded-*`), el resto cae en `index.html`, y `client_max_body_size 10m` deja que el límite de
tamaño del logo lo aplique la API (400) y no nginx (413). La interfaz y la API comparten origen
(`http://localhost:8080`), de modo que las llamadas relativas `/api/...` no necesitan CORS.

## Pruebas

Un proyecto de pruebas por capa (`Domain`, `Application`, `Infrastructure`, `WebApi`) más
`Architecture`. Las pruebas con Testcontainers llevan `[Trait("Category", "Integracion")]`.

## Tablas de restaurantes (feature 002)

Persistencia en `Restaurante.Infrastructure/Persistencia` (`RestauranteRepository`, migración `Restaurantes`):

- `restaurantes`: `id`, `nombre` varchar(80), `slug` varchar(40), `activo`, `color_principal`,
  `color_acento`, `color_oscuro`, `color_fondo`, `color_texto` (`char(7)`, nulos; la `Paleta` es una
  `ComplexProperty`), `creado_en`. Índices únicos `ix_restaurantes_nombre` e `ix_restaurantes_slug`.
- `restaurantes_logo`: `restaurante_id` (PK y FK a `restaurantes`, borrado en cascada), `contenido`
  bytea, `tipo` varchar(20), `etag` varchar(64), `actualizado_en`.
- `GuardarCambiosAsync` traduce la violación de unicidad a `ConflictoException` según el índice
  (nombre, slug u otro).

## Usuarios por restaurante y filtro global (feature 002)

- `usuarios.restaurante_id` (uuid, nulo sólo para el administrador de plataforma) con FK a `restaurantes`
  (`Restrict`). El índice único `ix_usuarios_restaurante_nombre` (`restaurante_id`,
  `nombre_usuario_normalizado`, `NULLS NOT DISTINCT`) sustituye a `ix_usuarios_nombre_usuario_normalizado`
  (migración `UsuariosPorRestaurante`).
- `RestauranteDbContext(options, IContextoRestaurante)` aplica a `Usuario` el filtro global
  `RestauranteId == RestauranteActualId`, con `RestauranteActualId` como propiedad de instancia para que EF
  la parametrice por contexto. Todas las consultas de `UsuarioRepository` (listar, buscar, contar
  administradores, `ExisteAlgunoAsync`) quedan acotadas al restaurante; con contexto `null` sólo ven a
  los administradores de plataforma (así el `InicializadorAdministrador` comprueba "ya hay uno").
- `CrearUsuarioHandler` crea el usuario en `IContextoRestaurante.RestauranteId` y lanza
  `InvalidOperationException` si es `null`.
- Registro: `AddInfrastructureServices` no registra `IContextoRestaurante`; lo hace `AddWebApiServices`
  con el `ContextoRestaurante` por petición. La fábrica de diseño (`dotnet ef`) y las pruebas de
  integración usan `ContextoRestauranteFijo`. Las pruebas de la API usan el contexto y el middleware reales
  con un `UsuarioRepositoryEnMemoria` scoped que filtra el almacén compartido `FabricaApi.Usuarios`.
  `FabricaApi.EmitirToken` firma tokens de usuarios de ese almacén con su sello (siembra uno si no se pasa
  `usuarioId`); `FabricaApi.FirmarToken` firma claims a mano (p. ej. sin `sello`).

## Sucursales y filtro global por convención (feature 003)

Persistencia en `Restaurante.Infrastructure/Persistencia` (migración `Sucursales`, aditiva):

- `sucursales`: `id`, `restaurante_id` (FK a `restaurantes`, `Restrict`), `nombre` varchar(80),
  `direccion` varchar(200), `telefono` y `whatsapp` varchar(13) (E.164), `slug` varchar(40),
  `phone_number_id` varchar(30) nulo, `prefijo` varchar(3), `zona_horaria` varchar(40), `activa`,
  `creada_en`. Índices únicos `ix_sucursales_restaurante_nombre`, `ix_sucursales_restaurante_slug`,
  `ix_sucursales_restaurante_prefijo` (por restaurante), `ix_sucursales_whatsapp` e
  `ix_sucursales_phone_number_id` (filtrado `phone_number_id IS NOT NULL`), únicos en la plataforma.
- `horarios_sucursal`: PK (`sucursal_id`, `dia_semana` smallint 0–6, lunes = 0, con check),
  `restaurante_id`, `apertura` y `cierre` (`time`, nulos), `cerrado` (columna calculada almacenada
  `apertura IS NULL`; el dominio lo deriva igual). FK a `sucursales`.
- `cierres_temporales`: `id`, `restaurante_id`, `sucursal_id` (FK), `inicio` y `fin` (timestamptz, UTC),
  `motivo` varchar(120) nulo, `creado_en`, `cancelado_en` nulo; índice `ix_cierres_temporales_sucursal_fin`.
- `SucursalRepository` y `CierreTemporalRepository` (puertos `ISucursalRepository` e
  `ICierreTemporalRepository` en Application). `GuardarCambiosAsync` de sucursales traduce la violación de
  unicidad por `ConstraintName` a `ConflictoException` ("Ya existe una sucursal con ese nombre / slug /
  prefijo / WhatsApp / phone_number_id"). WhatsApp y `phone_number_id` se comprueban con
  `IgnoreQueryFilters` (toda la plataforma).
- `RestauranteDbContext(options, IContextoRestaurante, IContextoSucursal)`: además del filtro explícito de
  `Usuario` (sin cambios), `FiltrosGlobales.Aplicar` recorre el modelo y, por convención, filtra toda
  entidad `IEntidadDeRestaurante` (`Sucursal`) con `RestauranteId == RestauranteActualId` y toda
  `IEntidadDeSucursal` (`HorarioDia`, `CierreTemporal`) además con `SucursalId == SucursalActualId`. Las
  lambdas se construyen con `System.Linq.Expressions` sobre `Expression.Constant(contexto)` y las
  propiedades de instancia privadas del contexto, como haría una lambda de C#: EF las parametriza por
  contexto y el modelo cacheado sirve para todos. Con sucursal `null` no se ve ningún horario ni cierre;
  con restaurante `null`, ninguna sucursal. Una entidad nueva sólo tiene que implementar la interfaz.
- Registro: `AddInfrastructureServices` registra los repositorios pero no `IContextoSucursal`; lo hace
  `AddWebApiServices` con el `ContextoSucursal` por petición (scoped + reenvío a la interfaz, como
  `ContextoRestaurante`). La fábrica de diseño, `PostgresFixture.CrearContexto(cadena, restauranteId,
  sucursalId)` y las pruebas que construyen el DbContext fuera de la API usan `ContextoSucursalFijo`.
- `ContextoSucursal` (scoped, implementa `IContextoSucursal`) y `MiddlewareContextoSucursal` (en
  `Program.cs` justo después de `MiddlewareContextoRestaurante`): si la ruta cumple
  `^/api/r/[^/]+/s/([^/]+)` (sin distinguir mayúsculas) y hay restaurante en el contexto, busca
  `ObtenerPorSlugAsync(slug en minúsculas)` (el filtro de restaurante ya aplica, así que una sucursal de otro
  restaurante no se encuentra); nula → 404 `Sucursal no disponible` / `La dirección no corresponde a una
  sucursal de este restaurante.` (constantes `TituloNoDisponible` y `DetalleNoDisponible`). Desde 004
  (RF-15, RF-25), con sesión, todo rol salvo el administrador general recibe ese mismo 404 si la sucursal no está
  entre sus asignadas (`IUsuarioActual.Sucursales`) o está inactiva (nunca 403). Sin sesión (p. ej. el `estado`
  público) no cambia nada: si existe, activa o no, `Establecer(id)`; el administrador general también entra a
  cualquiera, activa o no. Fuera de `/s/` el contexto queda en `null`.

## Usuarios, roles y sucursales asignadas (feature 004)

Persistencia (migración `UsuariosSucursales`, aditiva):

- `usuarios.sello_sesion` (uuid, no nulo): sello de sesión del usuario; la migración da a cada usuario existente
  uno propio (`gen_random_uuid()`), así que los tokens anteriores (sin claim `sello`) dejan de valer.
- `usuarios_sucursales`: PK (`usuario_id`, `sucursal_id`), `restaurante_id`; FK a `usuarios` (cascada) y a
  `sucursales` (`Restrict`); índice `ix_usuarios_sucursales_sucursal`. Es la colección `_sucursales` de `Usuario`
  (`Usuario.Sucursales`); `UsuarioRepository` la incluye al leer (`ObtenerPorIdAsync`, `ListarAsync`,
  `ObtenerParaSesionAsync`, éste sin filtro de restaurante y sin seguimiento).
- `Usuario.AsignarRolYSucursales`, `CambiarContrasena` y `Desactivar` renuevan el sello (el primero sólo si cambia el
  rol o el conjunto de sucursales); `Reactivar` no.

Application (`Features/Usuarios`):

- `AlcanceGestionUsuarios`: reglas puras sobre un `ActorUsuarios` (`PuedeOperar`, `PuedeVer`, `PuedeGestionar`,
  `PuedeAsignar`; 004/RF-07..RF-11, RF-26). El general opera siempre; el de sucursal, sólo con su sucursal activa:
  ve a quien tiene su sucursal (sin administradores generales) y sólo gestiona cajeros y cocineros exclusivos de ella.
- `ResolutorActor` (scoped): arma el actor desde `IUsuarioActual` (403 si no puede operar), resuelve slugs de
  sucursal (403 slug ajeno para el de sucursal, 400 inexistente para el general) y proyecta `UsuarioDto` (sucursales
  en el orden de `ISucursalRepository.ListarAsync`). Los handlers de usuarios lo usan en este orden: actor → usuario
  (404) → `PuedeGestionar` (403) → slugs → `PuedeAsignar` (403) → reglas de conflicto (409).
- `ObtenerMiSesionHandler` (`Features/Auth/MiSesion`): nombre desde la base de datos y sucursales activas (todas
  para el general; las asignadas para el resto) en el orden del repositorio.
- `IniciarSesionHandler` lanza `SinSucursalesActivasException` (403 `Sin sucursales activas`) si un usuario que no es
  general no tiene ninguna sucursal activa (004/RF-17); el token lleva el claim `sello`.

## Categorías del menú y borrado lógico en el filtro global (feature 005)

Persistencia en `Restaurante.Infrastructure/Persistencia` (migración `Categorias`, aditiva):

- `categorias`: `id`, `restaurante_id` (FK a `restaurantes`, `Restrict`), `nombre` varchar(60),
  `nombre_normalizado` varchar(60), `nombre_corto` varchar(24) nulo, `nombre_corto_normalizado` nulo, `orden`
  int con check `ck_categorias_orden` (`orden >= 1`), `activa`, `creada_en`, `eliminada_en` nulo (borrado lógico).
- Índices únicos parciales (`eliminada_en IS NULL`): `ix_categorias_restaurante_nombre`
  (`restaurante_id`, `nombre_normalizado`) e `ix_categorias_restaurante_nombre_corto`
  (`restaurante_id`, `nombre_corto_normalizado`, además `nombre_corto IS NOT NULL`): eliminar una categoría
  libera su nombre y su nombre corto. Índice no único `ix_categorias_restaurante_orden_nombre`.
- `FiltrosGlobales.Aplicar` también reconoce `IEliminable` (`Restaurante.Domain.Comun`): a toda entidad que lo
  implemente le añade `e.EliminadaEn == null`, combinado con `AND` al filtro de restaurante/sucursal en la misma
  expresión (cada tipo tiene un único `HasQueryFilter`). `Sucursal`, `HorarioDia` y `CierreTemporal` no cambian.
- `CategoriaRepository` (puerto `ICategoriaRepository` en Application): obtener, listar paginado (`Skip/Take`
  ordenado por `Orden`, `Nombre`), existencia de nombre y de nombre corto normalizados (con `excluirId`), agregar
  y guardar. `GuardarCambiosAsync` traduce `UniqueViolation` por `ConstraintName` a `ConflictoCamposException`
  (`Application/Comun/Excepciones`, con `Errores` por campo: `nombreCorto` para el índice del nombre corto, cualquier
  otro `nombre`); los textos están en `MensajesCategoria`. Application no referencia Npgsql ni EF.

## Platillos del menú (feature 006)

Persistencia en `Restaurante.Infrastructure/Persistencia` (migración `Platillos`, aditiva):

- `platillos`: `id`, `restaurante_id` (FK a `restaurantes`, `Restrict`), `categoria_id` (FK a `categorias`,
  `Restrict`), `nombre` varchar(60), `nombre_normalizado`, `nombre_corto` varchar(24) nulo,
  `nombre_corto_normalizado` nulo, `descripcion` varchar(300) nula, `orden` int con check `ck_platillos_orden`
  (`orden >= 1`), `ingredientes` `text[]` `not null default '{}'` (mapeado sobre el campo de respaldo
  `_ingredientes`; conserva el orden y EF detecta el cambio al reemplazar la lista), `activo`, `creado_en`,
  `eliminada_en` nulo (borrado lógico, filtrado por `FiltrosGlobales` como en categorías).
- Índices únicos parciales (`eliminada_en IS NULL`): `ix_platillos_restaurante_nombre` e
  `ix_platillos_restaurante_nombre_corto` (además `nombre_corto IS NOT NULL`); índice no único
  `ix_platillos_categoria_orden_nombre` (`categoria_id`, `orden`, `nombre`).
- `PlatilloRepository` (puerto `IPlatilloRepository` en Application): obtener, listar por categoría paginado
  (`Orden`, `Nombre`, `Id`; desplazamiento en `long`), existencia de nombre y de nombre corto, contar por categoría
  (activos e inactivos no eliminados), agregar y guardar; `UniqueViolation` → `ConflictoCamposException`
  (`nombreCorto` o `nombre`); textos en `MensajesPlatillo`.

## Variantes de platillo (feature 007)

Persistencia en `Restaurante.Infrastructure/Persistencia` (migración `Variantes`, aditiva):

- `variantes`: `id`, `restaurante_id` (FK a `restaurantes`, `Restrict`), `platillo_id` (FK a `platillos`,
  `Restrict`), `nombre` varchar(24), `nombre_normalizado`, `precio` `numeric(10,2)` con check `ck_variantes_precio`
  (`precio >= 0 and precio <= 99999.99`), `sku` varchar(40) nulo, `sku_normalizado` nulo, `activa`, `creada_en`,
  `eliminada_en` nulo (borrado lógico, filtrado por `FiltrosGlobales`).
- Índices únicos parciales (`eliminada_en IS NULL`): `ix_variantes_platillo_nombre` (`platillo_id`,
  `nombre_normalizado`) e `ix_variantes_restaurante_sku` (`restaurante_id`, `sku_normalizado`; además
  `sku IS NOT NULL`); índice no único `ix_variantes_platillo_precio_nombre`.
- Relleno en el `Up` de la migración (`migrationBuilder.Sql`): una variante `Regular` inactiva, a `0.00` y sin SKU
  por cada platillo no eliminado existente (`gen_random_uuid()`, PostgreSQL 13+). `Down` borra la tabla.
- `VarianteRepository` (puerto `IVarianteRepository` en Application): obtener, listar por platillo (`Precio`,
  `Nombre`, `Id`), listar para modificar (`ListarParaModificarAsync`, con seguimiento de cambios, usada por la
  eliminación en cascada), existencia de nombre (por platillo) y de SKU (por restaurante), contar por platillo,
  agregar y guardar; `UniqueViolation` → `ConflictoCamposException` (`sku` para su índice, otro `nombre`); textos en
  `MensajesVariante`.
- Casos de uso en `Application/Features/Variantes/` (`ListarVariantes`, `CrearVariante`, `EditarVariante`, `CambiarEstadoVariante`,
  `EliminarVariante`) y rutas en `VariantesController` (`GET` y `POST platillos/{platilloId}/variantes`,
  `PUT variantes/{id}`, `PUT variantes/{id}/estado`, `DELETE variantes/{id}`). `EliminarVariante` (borrado lógico)
  lanza `UnicaVarianteException` si es la única variante del platillo, que `FiltroExcepciones` traduce a 409.
- Cambios de la feature 006: `CrearPlatillo` agrega la variante `Regular` en el mismo guardado que el platillo, y
  `EliminarPlatillo` elimina sus variantes en cascada (borrado lógico, vía `ListarParaModificarAsync`). Desde 009 también quita
  los vínculos de grupos de modificadores del platillo y de sus variantes (y `EliminarVariante` los de la variante) en el mismo
  guardado, con `IGrupoModificadoresRepository.…ParaModificarAsync` (con seguimiento).
- Editar y cambiar estado cargan la variante y comprueban que su platillo siga disponible (si no, 404 `Variante no
  encontrada`); la edición comprueba unicidad excluyendo la propia variante.

### Grupos de modificadores: persistencia (009, migración `GruposModificadores`)

- `grupos_modificadores`: `id`, `restaurante_id` (FK `Restrict`), `nombre` varchar(24), `nombre_normalizado`, `minimo`,
  `maximo`, `activo`, `creado_en`, `eliminada_en` nulo (borrado lógico). Check `ck_grupos_modificadores_regla`
  (`minimo >= 0 and maximo between 1 and 10 and minimo <= maximo`) e índice único parcial
  `ix_grupos_modificadores_restaurante_nombre` (`restaurante_id`, `nombre_normalizado`, `eliminada_en IS NULL`).
- `grupos_platillo` (PK compuesta `pk_grupos_platillo` = `grupo_id`, `platillo_id`; `restaurante_id`, `vinculado_en`;
  índice `ix_grupos_platillo_platillo` por `platillo_id`, `vinculado_en`) y `grupos_variante` (PK
  `pk_grupos_variante` = `grupo_id`, `variante_id`; índice `ix_grupos_variante_variante`). Todas las FK son `Restrict`.
- Las tres tablas quedan bajo el filtro global de restaurante (`IEntidadDeRestaurante`); `grupos_modificadores`
  además bajo el de eliminados (`IEliminable`).
- `GrupoModificadoresRepository` (puerto `IGrupoModificadoresRepository`): `platillosQueLoUsan` se calcula en SQL en
  una sola consulta (unión de `grupos_platillo` y `grupos_variante` → `variantes`, platillos no eliminados, sin
  duplicar un platillo vinculado por varias rutas). Obtener, `…ParaModificar` y `ObtenerVinculo…` usan seguimiento
  (necesario para quitar vínculos en cascada); los `Listar…` usan `AsNoTracking`. `opcionesActivas` (011/RF-13) sale en esas
  mismas consultas con una subconsulta de conteo sobre `opciones_modificador` activas (sin una consulta por grupo); las
  respuestas de un solo grupo usan `ContarOpcionesActivasAsync`. `UniqueViolation` del nombre →
  `ConflictoCamposException` (`nombre`); de una PK de vínculo → `ConflictoException` (`MensajesGrupo.YaVinculado`).

### Grupos de modificadores: alta y catálogo (009, T-03)

- Casos de uso en `Application/Features/GruposModificadores/` (`CrearGrupo`, `ListarGrupos`) con `DatosGrupoDto`,
  `ValidadorDatosGrupo` (la regla sale de `ReglaSeleccion.Errores`) y `GrupoModificadoresDto`. `CrearGrupoHandler` comprueba
  la unicidad del nombre normalizado después de la validación (400 antes que 409).
- Rutas en `GruposModificadoresController` (`[RequiereRol(AdministradorGeneral)]`): `GET` y `POST
  /api/r/{slug}/grupos-modificadores`; el cuerpo `GrupoPeticion` usa `[JsonNumberHandling(Strict)]` en `minimo` y `maximo`.
- Dobles de prueba `GrupoModificadoresRepositoryEnMemoria` (Application.Tests y WebApi.Tests, expuesto como `FabricaApi.Grupos`)
  calculan el uso como la base, con los dobles de platillos y variantes.

### Opciones de modificadores: persistencia (011, migración `OpcionesModificador`)

- `opciones_modificador`: `id`, `restaurante_id` (FK `Restrict`), `grupo_id` (FK `Restrict` a `grupos_modificadores`),
  `nombre` varchar(24), `nombre_normalizado`, `precio_extra` `numeric(10,2)`, `orden`, `activa`, `creada_en`,
  `eliminada_en` nulo (borrado lógico). Checks `ck_opciones_modificador_precio_extra` (0 a 99999.99) y
  `ck_opciones_modificador_orden` (`orden >= 1`); índice único parcial `ix_opciones_modificador_grupo_nombre`
  (`grupo_id`, `nombre_normalizado`, `eliminada_en IS NULL`) e índice `ix_opciones_modificador_grupo_orden_nombre`.
- Bajo los filtros globales de restaurante (`IEntidadDeRestaurante`) y de eliminados (`IEliminable`).
- `OpcionModificadorRepository` (puerto `IOpcionModificadorRepository`): `ListarPorGrupo` (sin seguimiento) y
  `ListarParaModificar` (con seguimiento) ordenan por `orden`, `nombre` e `id`; el `UniqueViolation` del índice de nombre
  se traduce a `ConflictoCamposException` (`nombre`, `MensajesOpcion.NombreRepetido`).

## Disponibilidad por sucursal (feature 010)

- `platillos_agotados` (PK compuesta `pk_platillos_agotados` = `sucursal_id`, `platillo_id`; `restaurante_id`,
  `marcado_en`, `marcado_por`; índice `ix_platillos_agotados_platillo`) y `variantes_agotadas` (PK
  `pk_variantes_agotadas` = `sucursal_id`, `variante_id`; índice `ix_variantes_agotadas_variante`). Migración
  `Disponibilidad`. FK `Restrict` a `restaurantes`, `sucursales`, `platillos`/`variantes` y `usuarios`
  (`marcado_por`). La ausencia de fila significa disponible. Son `IEntidadDeSucursal`: el filtro global las acota
  al restaurante y la sucursal del contexto.
- `DisponibilidadRepository` (puerto `IDisponibilidadRepository`): `CargarMenuALaVentaAsync` hace tres consultas
  `AsNoTracking` (categorías activas, sus platillos activos y sus variantes activas, sin eliminados por el filtro) y
  no ordena. Los `…ParaModificarAsync` usan `IgnoreQueryFilters()` y acotan a mano con
  `RestauranteId == IContextoRestaurante.RestauranteId`, para ver las marcas de todas las sucursales del
  restaurante (borrar un platillo limpia todas) sin tocar otro restaurante. `GuardarCambiosAsync` absorbe dos
  carreras de peticiones simultáneas, ambas idempotentes: la violación de la clave primaria al agregar la misma
  marca (`DbUpdateException` con `23505` sobre `pk_platillos_agotados` o `pk_variantes_agotadas`) y el
  `DbUpdateConcurrencyException` al quitar una marca que otra petición ya borró. Sólo se absorben cuando lo
  pendiente son únicamente marcas (`Added` en el primer caso, `Deleted` en el segundo); con cualquier otro cambio
  pendiente se relanza.

## Directorio público de sucursales (feature 008)

- `GET /api/r/{slug}/directorio` (`DirectorioController`, `[EndpointAnonimo]`, sin token): lista las sucursales
  activas del restaurante de la ruta ordenadas por `Nombre` ordinal, sin paginar, como
  `[{ nombre, slug, direccion, whatsApp, abierta, estado, aceptaPedidos }]` (`DirectorioSucursalDto`; `aceptaPedidos`,
  015/RF-17, sale de `CalculadoraEstadoAtencion.AceptaPedidos`, la regla del margen de cierre que también usa
  `RegistrarPedidoWebHandler`). Nunca expone `id`,
  `telefono`, `prefijo`, `phoneNumberId` ni `zonaHoraria`. Restaurante inexistente o inactivo: 404
  `Restaurante no disponible` (lo resuelve `MiddlewareContextoRestaurante`, 002).
- `ObtenerDirectorioHandler` (`Application/Features/Directorio/ObtenerDirectorio/`) filtra `Activa` sobre
  `ISucursalRepository.ListarAsync` y pide el estado de cada una a `IEstadoAtencionPorSucursal`; el texto sale de
  `TextoEstadoDirectorio`.
- Ámbito por sucursal: el estado de atención depende del horario y los cierres de la sucursal del contexto, que en
  esta ruta no existe. `EstadoAtencionPorSucursal` (WebApi, scoped) abre un ámbito hijo con `IServiceScopeFactory`,
  fija en él `ContextoRestaurante` y `ContextoSucursal` y envía `ObtenerDetalleEstadoQuery` con el `IMediator` del
  ámbito; así el filtro global y los repositorios resuelven esa sucursal y ningún horario afecta a otra (RNF-01).
  No crea `DbContext` con `new` (Art. 8.3) ni usa `IgnoreQueryFilters` (Art. 12.3).
- `ObtenerDetalleEstadoHandler` y `ObtenerEstadoAtencionHandler` (003) comparten la carga de horario, cierres y zona en
  `CargadorEstadoAtencion`; el primero devuelve `EstadoAtencionDetalle` y el segundo conserva su mensaje de 003.

## Aviso de privacidad (feature 014)

- `GET /api/r/{slug}/aviso-privacidad` (`AvisoPrivacidadController`, `[EndpointAnonimo]`, sin token): devuelve el
  aviso vigente como `AvisoPrivacidadDto` (`Application/Features/Privacidad/`); `nombreComercial` y `telefonoContacto`
  vacíos o en blanco salen `null`. Restaurante inexistente o inactivo: 404 `Restaurante no disponible`
  (`MiddlewareContextoRestaurante`); sin aviso publicable: 404 `Aviso de privacidad no disponible`
  (`MensajesPrivacidad.NoDisponible`, `NoEncontradoException` que mapea `FiltroExcepciones`).
- `ObtenerAvisoPrivacidadHandler` pide el aviso a `IProveedorAvisoPrivacidad` (Application), que implementa
  `ProveedorAvisoPrivacidadArchivos` (Infrastructure, singleton) leyendo `{AVISOS_PRIVACIDAD_DIR}/{slug}.json` o
  `_predeterminado.json`. En pruebas, `FabricaApi.CarpetaAvisos` es una carpeta temporal por fábrica.

## Pedidos web: persistencia (feature 015, migración `PedidosWeb`)

- Tablas: `pedidos` (`IEntidadDeSucursal`; `numeric(10,2)` en `total`; únicos `ix_pedidos_sucursal_clave` =
  `sucursal_id`, `clave_idempotencia` y `ix_pedidos_sucursal_fecha_numero` = `sucursal_id`, `fecha_local`, `numero`),
  `lineas_pedido` y `opciones_linea_pedido` (tipos propios `OwnsMany` de `Pedido`/`LineaPedido`, sin Id en el dominio:
  clave sombra `id`; FK en cascada `pedido_id` / `linea_id`; `ck_lineas_pedido_cantidad` 1..99; sin FK a
  platillos/variantes/opciones porque son copias), `consentimientos` (`IEntidadDeSucursal`, FK a `pedidos`) y
  `secuencias_pedido` (PK `pk_secuencias_pedido` = `sucursal_id`, `fecha_local`; `ultimo_numero`).
- Los filtros globales por convención (restaurante y sucursal) cubren `pedidos` y `consentimientos`; el endpoint
  público usa la sucursal que fija `MiddlewareContextoSucursal` y el repositorio además acota por `sucursalId`.
- `PedidoRepository` (`IPedidoRepository`): `ObtenerPorClaveAsync` (sin seguimiento, con líneas y opciones);
  `SiguienteNumeroAsync` ejecuta `INSERT … ON CONFLICT DO NOTHING` y `UPDATE … RETURNING ultimo_numero` en la
  transacción (el `UPDATE` bloquea la fila: los números 1..N no se repiten, por sucursal y día local);
  `EnTransaccionAsync` usa `CreateExecutionStrategy()` (hay `EnableRetryOnFailure`); `GuardarCambiosAsync` traduce
  `23505` sobre `ix_pedidos_sucursal_clave` a `PedidoDuplicadoException` (Application). `ConsentimientoRepository`
  sólo agrega: el guardado de pedido, líneas, opciones y consentimiento es uno solo.

## Pedidos web: registro por la API (feature 015, T-05)

- `POST /api/r/{slug}/s/{sucursal}/pedidos` (`PedidosPublicosController`, `[EndpointAnonimo]`, sin token): cuerpo
  `PedidoPeticion` (`cantidad`, `precioUnitario` y `totalVisto` con `JsonNumberHandling.Strict`). 201 con
  `PedidoRegistradoDto { id, numero, estado, total }` (016 añade `codigoEnviado`, `codigoPrueba?` y la cabecera `Location` a `GET …/pedidos/{id}`), 200 si la clave de
  idempotencia ya registró el pedido, 400 (`ValidadorRegistrarPedidoWeb`), 404 (restaurante o sucursal no disponible,
  incluida la inactiva) y 409.
- `RegistrarPedidoWebHandler` (`Application/Features/Pedidos/RegistrarPedidoWeb/`): sucursal activa → idempotencia →
  margen de cierre (`CalculadoraEstadoAtencion.CalcularDetalle` en `ahora` y en `ahora − 30 min`, cierres cargados desde
  `ahora − 30 min`; el texto del 409 es el de `Calcular`) → aviso vigente (`IProveedorAvisoPrivacidad`, slug en minúsculas)
  → `ValidadorPedido` con el `MenuOfrecido` de `ConstructorMenuOfrecido` → `IPedidoRepository.EnTransaccionAsync` (número,
  pedido y consentimiento se crean dentro de cada intento) → `PedidoDuplicadoException` se captura fuera y devuelve el
  pedido existente. El total del navegador no se usa.
- `ConstructorMenuOfrecido` repite las lecturas fijas de `ObtenerMenuPublicoHandler` (menú a la venta, agotados,
  `VariantesOfrecidas`, vínculos `GruposVisibles` y opciones activas de los grupos) sin consultas por línea; no se
  extrajo código común para no tocar el menú público.
- `FiltroExcepciones`: `PedidoCambiadoException` → 409 `El pedido cambió` con `cambios` (`indice`, `tipo`,
  `precioAnterior`/`precioNuevo` sólo si aplican) y `total`; los demás 409 son `ConflictoException` (`Conflicto`).
- Pruebas: `FabricaApi.Pedidos` (`AlmacenPedidos`) con `PedidoRepositoryEnMemoria` y `ConsentimientoRepositoryEnMemoria`;
  el aviso sale de `FabricaApi.CarpetaAvisos`; el reloj de prueba se inyecta con `AjustarServicios`.

## Pedidos web: envío desde "Tu pedido" (feature 015, T-06 a T-08)

- `src/publico/apiPedidos.ts`: `registrarPedido(slug, sucursal, datos)` (sin token; líneas con su `precioUnitario` visto);
  el 409 `El pedido cambió` se convierte en `ErrorCambiosPedido { cambios, total }`, el resto queda como `ErrorApi`.
- `src/publico/datosCliente.ts`: reglas espejo de `NombreCliente` y `TelefonoMexico` (NFC, mismos mensajes).
- `FormularioPedido`: nombre, WhatsApp, casilla con el `textoConsentimiento` del aviso (`obtenerAviso`) y enlace al
  aviso en otra pestaña; valida en el navegador, pinta los 400 por campo (`aria-describedby`), crea la clave de
  idempotencia con `crypto.randomUUID()` al montar y la conserva entre reintentos; ignora clics mientras envía.
- `PedidoPagina`: formulario bajo las líneas (sin aviso cargado no se muestra); éxito → "Pedido #N registrado", total,
  aviso de confirmación por WhatsApp y carrito vacío; 409 de cambios → "Tu pedido cambió" con la lista
  (`textosCambios`, índices de las líneas enviadas), `aplicarCambios` sobre el carrito e invalidación del menú para
  tomar los precios nuevos; otros 409 y errores de red → mensaje sin vaciar; sucursal cerrada según el directorio →
  aviso "La sucursal acaba de cerrar; puedes terminar tu pedido" y envío permitido (el servidor decide el margen).

## Pedidos web: envío del código al registrar (feature 016, T-04)

- `RegistrarPedidoWebHandler` ampliado: sucursal (404) → idempotencia (200, sin generar ni enviar código, sin 429) →
  margen (409) → aviso (409) → `ServicioCodigoPedido.ComprobarLimiteAsync` (429, no escribe nada) → `ValidadorPedido`
  (409) → transacción (número, pedido, consentimiento y `VerificacionPedido` con el código generado una vez antes) →
  `ServicioCodigoPedido.EnviarAsync` tras guardar. La respuesta lleva `CodigoEnviado` y, con
  `OpcionesVerificacion.ModoPruebas`, `CodigoPrueba`; la repetida (y la carrera con `PedidoDuplicadoException`) lleva
  `CodigoEnviado = !UltimoEnvioFallido` (o `false` sin verificación) y nunca `CodigoPrueba`.
- `ServicioCodigoPedido` (Application, scoped): lee la sucursal y llama a `IEnviadorWhatsApp` con
  `OrigenWhatsApp.De(sucursal)` y `AvisoWhatsApp.CodigoPedido(codigo)` (`Features/WhatsApp/Avisos/`, 031; excepción → `false`, log de error con pedido, sucursal y tipo de
  excepción, sin el código), agrega `EnvioCodigo`, `RegistrarEnvio(exito)` y guarda con
  `IVerificacionPedidoRepository.GuardarCambiosAsync` (conflicto → log `Warning` y se ignora).
- `IEnviadorWhatsApp` → `EnviadorWhatsAppRegistro` (Infrastructure/WhatsApp, singleton; log `Information` con sucursal, teléfono enmascarado `•••` + 4 últimos dígitos y longitud del texto; nunca el texto ni el código; 019).
- Configuración: `WHATSAPP_MODO_PRUEBAS` → `ConfiguracionEntorno` → `ResultadoConfiguracion.ModoPruebasWhatsApp` →
  `AddApplicationServices(new OpcionesVerificacion(...))` (singleton); `.env.example` y `docker-compose.yml`
  (`${WHATSAPP_MODO_PRUEBAS:-false}`).
- WebApi: `PedidosPublicosController` responde `PedidoRegistradoRespuesta` (omite `codigoPrueba` nulo);
  `FiltroExcepciones`: `DemasiadasSolicitudesException` → 429 `Demasiadas solicitudes`.
- Pruebas: `AlmacenPedidos` guarda también verificaciones y envíos; `VerificacionPedidoRepositoryEnMemoria`,
  `EnviadorWhatsAppPrueba` (`FabricaApi.WhatsApp`: guarda mensajes, `Fallar`, `Lanzar`) y
  `FabricaApi.AjustarModoPruebas`.

## Pedidos web: verificación, confirmación y expiración (feature 016, T-03 a T-08)

- Persistencia (T-03, migración `VerificacionPedidos`): tablas `verificaciones_pedido` (`IEntidadDeSucursal`, FK única
  a `pedidos`, hash y sal del código, vencimiento, intentos y reenvíos restantes, último envío fallido) y
  `envios_codigo` (envíos por teléfono para el límite de RF-11). `pedidos` y `verificaciones_pedido` usan `xmin` como
  token de concurrencia: `VerificacionPedidoRepository.GuardarCambiosAsync` guarda todo el contexto (también el pedido)
  y traduce los choques a `ConflictoConcurrenciaException`; `Recargar()` = `ChangeTracker.Clear()`.
  `PedidoRepository.ExpirarPendientesAsync(limite)` es un `ExecuteUpdate` que ignora los filtros globales.
- Flujo: registro (T-04, ver arriba) → `POST …/pedidos/{id}/confirmacion` (`ConfirmarPedidoWebHandler`, T-05),
  `POST …/pedidos/{id}/codigo` (`ReenviarCodigoPedidoHandler`, T-06), `GET …/pedidos/{id}`
  (`ObtenerPedidoPublicoHandler`, T-07, estado efectivo sin escribir). Confirmar y reenviar comparten
  `PedidoPorConfirmar` (pedido del contexto, pendiente y vigente, y `ConRecargasAsync`: ante un conflicto recarga y
  repite hasta 3 veces; después, 409 `Inténtalo de nuevo`).
- Expiración (T-08): `ServicioExpiracionPedidos` (`WebApi/Servicios/`, `BackgroundService` registrado en
  `AddWebApiServices`) usa `PeriodicTimer` de 60 s sobre el `TimeProvider` de DI; en cada vuelta crea un ámbito y
  envía `ExpirarPedidosPendientesCommand` (Application, `limite = reloj.Ahora − Pedido.PlazoConfirmacion`); registra
  cuántos expiró (`Information` si hubo, `Debug` si no) y un fallo se registra como error sin detener el servicio.
- Carrera confirmar/expirar: la expiración sólo toca pendientes y cambia `xmin`; una confirmación que leyó antes choca
  al guardar, recarga, ve `Expirada` y responde 409 `Tu pedido expiró. Vuelve a hacerlo`; si la confirmación guardó
  antes, la expiración ya no lo toca. Lo cubren con PostgreSQL real `ConcurrenciaConfirmacionIntegracionTests`
  (también dos códigos incorrectos simultáneos → queda 1 intento) y `PedidoRepositoryExpiracionTests`.
- Pruebas del API: `FabricaApi` quita el `IHostedService` de la expiración; las pruebas envían el comando a mano con
  el reloj de prueba.
- Frontend (T-09 a T-11): `publico/apiPedidos.ts` añade `obtenerPedido`, `confirmarPedido`, `reenviarCodigo` e
  `intentosRestantes` (sin token). Al registrar, `PedidoPagina` vacía el pedido y navega (con `replace`) a
  `/r/{slug}/s/{sucursal}/pedido/{id}/confirmar` pasando `codigoEnviado` y `codigoPrueba` en el estado de navegación.
  `ConfirmarPedidoPagina` lee el pedido con `GET …/pedidos/{id}` (clave `claveConsultaPedido`), así que una recarga
  conserva el estado: pendiente (campo `Código` numérico con `one-time-code`, `Confirmar pedido`, `Reenviar código (te
  quedan n)` o `Reenviar código` si aún no hay verificación, aviso de envío fallido y de modo de pruebas), confirmado o
  expirado (`Ver el menú`). Los 400 se muestran junto al campo; un 409 vuelve a consultar el pedido; un error de red
  conserva lo escrito.

## Frontend (`apps/web`)

React 19 + TypeScript + Vite 7, pruebas con Vitest 3 (jsdom, `globals: false`, limpieza en
`src/pruebas/setup.ts`) y Playwright (proyectos `escritorio` 1440x900 y `movil` 390x844).
`apps/web/pruebas-stack/` contiene la limpieza de datos `e2e-` de la suite completa (034, `globalSetup` y
`globalTeardown` de `playwright.stack.config.ts`) y sus pruebas Vitest.

- `src/main.tsx`: monta `QueryClientProvider` (TanStack Query), `ProveedorSesion` (dentro del primero) y `App`.
  Las consultas no se reintentan ante un `ErrorApi` con estado < 500 (un 403 se muestra en seguida); el resto,
  hasta 3 veces. No hay `ProveedorTema` global: `tema.css` ya fija la paleta por defecto en `:root` y uno externo
  pisaría la del restaurante.
- `src/App.tsx`: enrutador (`react-router`; exporta `rutas`). Rutas: `/` (redirige a `/plataforma/login`),
  `/plataforma/login`, `/plataforma/restaurantes` (`RutaProtegida`, rol `administrador_plataforma`),
  `/r/:slug` con índice `DirectorioPagina` (portada pública, sin `RutaProtegida`), `s/:sucursal` (`SucursalPublicaPagina`, pública) e hijas `login`, `inicio`, `elegir-sucursal`, `sucursales`, `sucursales/:sucursal`, `usuarios`, `menu/categorias` y
  `menu/categorias/:categoriaId/platillos`, `menu/platillos/:platilloId/variantes`, `menu/platillos/:platilloId/modificadores`, `menu/modificadores`, `disponibilidad`, `tablero/cocina` y `tablero/caja` (dentro de `DisenoRestaurante`) y una ruta `*` (también bajo `/r/:slug`) que muestra `PaginaNoEncontrada`.
- `src/api/`: `cliente.ts` (`pedirApi`, `ErrorApi`, `urlApi`; el token se pasa en cada llamada, nunca
  implícito; `TITULO_SESION_INVALIDA` y `alSesionInvalida`, que avisa a los suscritos cuando una petición con
  token recibe 401 "Sesión no válida") y `auth.ts` (login de plataforma y de restaurante).
- `src/sesion/`: `almacenSesion.ts` (persistencia en `sessionStorage`, clave `restaurante.sesion`),
  `ProveedorSesion.tsx` (`useSesion`, cierre automático en `expiraEn`, `elegirSucursal`; se suscribe a
  `alSesionInvalida` y expone `sesionTerminada` para el aviso del login; al cerrar la sesión vacía la caché de
  TanStack Query, leída con `QueryClientContext` para no fallar sin proveedor) y `miSesion.ts` (`obtenerMiSesion`,
  `claveMiSesion`: `GET /api/r/{slug}/mi-sesion`).
- `src/sucursales/`: gestión de sucursales (feature 003), `ElegirSucursalPagina` (`/r/{slug}/elegir-sucursal`, tras
  el login de quien tiene varias sucursales; 004/RF-20) y `SelectorSucursal`, el selector del encabezado para todo
  el personal: el administrador general lo llena con la lista de sucursales activas y va a su detalle; el resto,
  con `mi-sesion` (con una sola sucursal se muestra su nombre; 004/RF-21).
- `src/usuarios/`: `UsuariosPagina` (`/r/{slug}/usuarios`, `ROLES_GESTION_USUARIOS`; lista, activar/desactivar,
  "Nuevo usuario" y "Editar" deshabilitados hasta tener `mi-sesion`), `FormularioUsuario` (alta/edición; para el
  administrador de sucursal, sólo cajero/cocinero y su sucursal fija, tomada de las props al enviar),
  `DialogoContrasena` y `api.ts` (`NOMBRES_ROL`, `claveUsuarios`).
- `src/menu/`: gestión de categorías del menú (feature 005): `CategoriasPagina` (`/r/{slug}/menu/categorias`, sólo
  `administrador_general`; lista paginada, alta/edición, activar/desactivar y eliminar con `DialogoConfirmacion`),
  `FormularioCategoria` (alta/edición con errores por campo; un error sin campo conocido se muestra como aviso
  general), `VistaPreviaWhatsApp`, `api.ts` (`claveCategorias`, tamaño de página 20), `tituloWhatsApp.ts`
  (`LIMITE_TITULO_WHATSAPP`, espejo de `Domain.Menu.TituloWhatsApp`) y `mensajeError.ts` (403 → "No tienes permiso
  para esta acción."). El menú lateral (`MenuLateral`, feature 032) enlaza a la página con la opción "Menú".
  Platillos (feature 006): cada fila de categorías tiene la acción "Platillos", que abre `PlatillosPagina`
  (`/r/{slug}/menu/categorias/{categoriaId}/platillos`, sólo `administrador_general`; título "Platillos de
  {categoría}" con `obtenerCategoria`, aviso y "Nuevo platillo" deshabilitado si la categoría está inactiva, lista
  paginada con la cantidad de ingredientes, "Categoría no encontrada" ante 404), `FormularioPlatillo` (selector de
  categoría en edición con `listarCategoriasActivas`), `EditorIngredientes` y `apiPlatillos.ts` (`clavePlatillos`).
  Variantes (feature 007): cada fila de platillos tiene la acción "Variantes", que abre `VariantesPagina`
  (`/r/{slug}/menu/platillos/{platilloId}/variantes`, sólo `administrador_general`; título "Variantes de {platillo}"
  y enlace "Platillos de {categoría}" con `obtenerPlatillo`, lista ordenada por precio con `formatearPrecio`
  (`$1,234.50`), aviso si no hay variantes activas, "Platillo no encontrado" ante 404), `FormularioVariante`
  (contador N/24, precio validado con `leerPrecio`), `apiVariantes.ts` (`claveVariantes`) y `precio.ts`. El alta de
  platillo pide "Precio" para la variante "Regular".
  Modificadores (feature 009): el menú lateral enlaza con "Modificadores" (sólo `administrador_general`) a
  `GruposModificadoresPagina` (`/r/{slug}/menu/modificadores`; título "Grupos de modificadores", tabla con Nombre,
  Regla, Tipo, Platillos y Estado, aviso sin grupos, activar/desactivar y eliminar con confirmación; el 409 de un
  grupo en uso se muestra como aviso general), `FormularioGrupo` (contador N/24, mínimo y máximo validados en el
  cliente, aviso "Este grupo lo usa(n) N platillo(s)…" al editar uno en uso), `apiModificadores.ts` (`claveGrupos`)
  y `reglaSeleccion.ts` (`textoRegla`: "Elige N", "Hasta N", "Elige N a M"; `tipoGrupo`; `erroresRegla`, espejo de
  `Domain.Menu.ReglaSeleccion`; `avisoUso`). Cada fila de platillos tiene además la acción "Modificadores", que
  abre `ModificadoresPlatilloPagina` (`/r/{slug}/menu/platillos/{platilloId}/modificadores`; título "Modificadores de
  {platillo}", enlace "Platillos de {categoría}", sección "Todo el platillo" y una por variante con sus grupos y
  "Desvincular" sin confirmación, "Platillo no encontrado" ante 404) con `AgregarGrupo` (selectores "Aplicar a" y
  "Grupo"; `gruposDisponibles` no ofrece los ya vinculados al destino ni, en una variante, los del platillo; los 409
  se muestran como aviso general). Tras vincular o desvincular se invalidan `claveGruposDePlatillo` y
  `claveGrupos`. `pedirApi` devuelve `undefined` ante un cuerpo vacío (el 201 de los vínculos).
  Opciones (feature 011): el catálogo de grupos añade la columna "Opciones" (`opcionesActivas`), la etiqueta
  "Incompleto" si `completo` es falso y la acción "Opciones", que abre `OpcionesPagina`
  (`/r/{slug}/menu/modificadores/{grupoId}/opciones`; enlace "Grupos de modificadores", título "Opciones de {grupo}"
  con `textoRegla`, botón "Nueva opción", tabla con Orden, Nombre, Costo extra, Estado y Acciones, activar/desactivar
  sin confirmación, eliminar con `DialogoConfirmacion`, "Grupo no encontrado" si el grupo no está en el catálogo o la
  lista da 404). El grupo se toma de `listarGrupos`; tras cada cambio se invalidan `claveOpciones` y `claveGrupos`.
  `avisoGrupo.ts`: `avisoIncompleto(minimo, activas)` (N = máx(mínimo, 1), singular con 1) y `formatearCostoExtra`
  ("Sin costo" para 0). `apiOpciones.ts`: `claveOpciones`, listar, crear, editar, cambiar estado y eliminar.
  `FormularioOpcion` ("Nueva opción" o "Editar {nombre}"; contador N/24, costo validado con `leerPrecio`, orden con
  `leerOrden` como entero ≥ 1; el alta propone el orden siguiente al último; errores 400/409 junto a su campo).
- `src/publico/` (feature 008, sin sesión): `api.ts` (`obtenerDirectorio` sin token, `claveDirectorio`), `whatsApp.ts`
  (`formatearWhatsApp`, `enlaceWhatsApp`), `TarjetaSucursal` (nombre, dirección, estado, WhatsApp en pestaña nueva y
  "Pedir en línea": enlace a `/r/{slug}/s/{sucursal}` si está abierta, botón deshabilitado si no) y `DirectorioPagina`
  (índice de `/r/:slug`: encabezado de marca propio, "Nuestras sucursales", aviso sin sucursales, error de carga que
  conserva las tarjetas, `refetchInterval: 60_000`, aviso "Esa sucursal no está disponible." si
  `location.state.sucursalNoDisponible`, y pie "Acceso del personal" hacia `login`), `SucursalPublicaPagina`
  (`/r/{slug}/s/{sucursal}`: busca la sucursal en el mismo directorio en caché; si está, nombre, aviso
  `role="status"` con su `estado` si está cerrada, el menú público (feature 012), WhatsApp y "Ver todas las
  sucursales"; si no está o el menú da 404, `Navigate` a `/r/{slug}` con `state.sucursalNoDisponible`; mientras carga
  no redirige) y `EncabezadoPublico` (logo y nombre, sin sesión). Menú público (feature 012): `apiMenu.ts`
  (`claveMenu`, `obtenerMenu` sin token; un solo reintento ante 5xx), `MenuSucursal` (una sección `h2` por categoría,
  tarjetas `article` con nombre, descripción y precio; los configurables con "Desde $X" y "Pronto podrás elegirlo en
  línea"; "Por ahora no hay platillos disponibles en esta sucursal." sin categorías; hueco `controles` para los
  simples) y `carrito.ts` (sessionStorage por sucursal, total en centavos, `conciliar` con el menú). Cotizador:
  `ControlCantidad` ("Quitar uno de {platillo}"/"Agregar uno de {platillo}", 0–99, deshabilitado con la sucursal
  cerrada) y `BarraTotal` (barra `sticky` al pie con "Total a pagar", "N artículos" y "Continuar", habilitado con ≥ 1
  artículo y la sucursal abierta; lleva a `/r/{slug}/s/{sucursal}/pedido`). El carrito se reinicia por sucursal
  (`key`) y al cargar el menú se concilia: lo quitado se guarda y se avisa "Algunos platillos ya no están
  disponibles y se quitaron de tu pedido.". `PedidoPagina` (`/r/{slug}/s/{sucursal}/pedido`, pública): título "Tu
  pedido", tabla Platillo/Cantidad/Precio/Subtotal con las líneas conciliadas con el menú, total, "Seguir pidiendo",
  aviso "Muy pronto podrás enviar tu pedido desde aquí. Mientras tanto, pídelo por WhatsApp" con el WhatsApp de la
  sucursal, "Tu pedido está vacío" con "Ver el menú" y la misma redirección al directorio que la página de la sucursal.
  Feature 013 (web): `seleccion.ts` (reglas puras de grupos que aplican, faltantes, validez, precio en centavos y texto
  de configuración) y `carrito.ts` por líneas (`{ v: 2, lineas }`, convierte el formato de la 012). Los configurables
  muestran "Elegir" (`aria-label` "Elegir {platillo}") y "{N} en tu pedido"; `PanelElegir` es un `role="dialog"`
  modal (pantalla completa a ≤ 600 px, foco atrapado y devuelto, Escape y "Cerrar") con descripción, "Incluye: …",
  variantes (la más barata preseleccionada), grupos como `fieldset` con "Obligatorio/Opcional · regla" y "Elige N
  más", botones de opción si el grupo es de 1 a 1 y casillas (deshabilitadas al máximo) en otro caso, cantidad 1–99,
  precio y "Agregar al pedido" (deshabilitado si la selección no es válida o la sucursal está cerrada). Sumar más de
  99 de la misma configuración se recorta con el aviso "Llegaste al máximo de 99 de este platillo.". `PedidoPagina`
  edita las líneas: nombre con la configuración debajo ("Grande · Salsa: Roja · Extras: Queso"), botones "Quitar uno de
  {platillo}" / "Agregar uno de {platillo}" (1–99, deshabilitados con la sucursal cerrada, que muestra su estado) y
  "Quitar {platillo} del pedido"; concilia al cargar y avisa de las líneas quitadas como el menú.
  Feature 014 (web): `apiAviso.ts` (`claveAviso`, `obtenerAviso` sin token, `fechaLarga` en UTC: `2026-11-10` →
  "10 de noviembre de 2026") y `AvisoPrivacidadPagina` (`/r/{slug}/aviso-de-privacidad`, pública: título, "Última
  actualización: …", bloque "Responsable de los datos" con razón social, nombre comercial y teléfono si los hay,
  domicilio y correo; una sección `h2` por cada una; 404 → "Aviso de privacidad no disponible", otro error → "No se
  pudo cargar el aviso de privacidad. Inténtalo de nuevo."). `PiePublico` (pie con el enlace "Aviso de privacidad" y
  los enlaces propios de cada página, como "Acceso del personal" en el directorio) en `DirectorioPagina`,
  `SucursalPublicaPagina` (dentro del contenido, encima de la barra del total) y `PedidoPagina`.
- `src/disponibilidad/` (feature 010): `DisponibilidadPagina` (`/r/{slug}/disponibilidad`, los cuatro roles de
  restaurante; título "Agotados"; selector "Sucursal" con las activas para el general y las de `mi-sesion` para el resto,
  que arranca en la sucursal activa de la sesión; con una sola, "Sucursal: {nombre}"; oculta el selector del
  encabezado con `MarcoRestaurante sinSelectorSucursal`; aviso de sólo lectura para el cajero; "Sucursal no
  disponible" ante 404), `ListaDisponibilidad` (secciones por categoría con una lista plana de filas nombradas
  `{platillo}` y `{platillo} · {variante}`; botones "Agotado"/"Disponible"; "Agotado por el platillo" en las variantes
  de un platillo agotado; aviso si no hay nada a la venta), `api.ts` (`claveDisponibilidad`, `obtenerDisponibilidad`,
  `cambiarDisponibilidadPlatillo`, `cambiarDisponibilidadVariante`, y `conPlatillo`/`conVariante`, que aplican la
  respuesta del PUT a la caché con `setQueryData`; un error se muestra como aviso y el estado no cambia) y
  `buscarPlatillos.ts` (`normalizar` sin mayúsculas ni acentos, `filtrarPorNombre` para "Buscar platillo", con el
  aviso "Ningún platillo coincide con la búsqueda.").
  El menú lateral muestra "Agotados" a los cuatro roles de restaurante.
- `src/rutas/`: `RutaProtegida.tsx` (exige rol y, en restaurante, el `slug`; si no, redirige al login).
- `src/restaurante/`: `DisenoRestaurante` (layout de `/r/:slug`: carga la identidad con `api.ts`, aplica el
  tema con `ProveedorTema` y muestra `RestauranteNoDisponible` ante 404), `LoginRestaurante`,
  `InicioRestaurante`, `EncabezadoMarca` (prop `menu`), `MarcoRestaurante`, `MenuLateral` y `seccionesRestaurante` (feature 032).
- `src/plataforma/`: `LoginPlataforma`, `RestaurantesPagina` (lista, activar/desactivar con
  `DialogoConfirmacion`), `FormularioRestaurante` (alta/edición con logo), `VistaPreviaPaleta` y `api.ts`.
- `src/componentes/`: piezas compartidas (`FormularioLogin`, `PaginaNoEncontrada`).
- `src/tema/`: `paleta.ts` (`Paleta`, `PALETA_POR_DEFECTO`, `resolverPaleta`, `aplicarPaleta`),
  `ProveedorTema.tsx` (escribe la paleta en variables CSS de `:root` en `useLayoutEffect` y restaura la
  paleta por defecto al desmontarse) y `tema.css` (variables `--color-principal`, `--color-acento`,
  `--color-oscuro`, `--color-fondo`, `--color-texto`, tipografía Nunito y estilos base).
- Regla RNF-02: ningún componente usa colores literales; sólo `var(--color-*)` (lo verifica
  `sinColoresLiterales.test.ts`, que excluye `paleta.ts` y `tema.css`).
- Desarrollo: `vite.config.ts` hace proxy de `/api` y `/health` a `http://localhost:5000`.

## Menú público (feature 012)

- `GET /api/r/{slug}/s/{sucursal}/menu` (`MenuPublicoController`, `[EndpointAnonimo]`, sin token) devuelve `MenuPublicoDto`
  (`Application/Features/MenuPublico/`). Restaurante y sucursal los fijan los middlewares (404 `Restaurante no disponible` /
  `Sucursal no disponible`, nunca 401/403); el handler, además, rechaza una sucursal inactiva con `SucursalNoDisponibleException`.
- `ObtenerMenuPublicoHandler` hace seis lecturas fijas, sin importar el tamaño del menú (012/RNF-04, 013/RNF-04): la sucursal del
  contexto, `IDisponibilidadRepository.CargarMenuALaVentaAsync`, `ListarPlatillosAgotadosAsync`, `ListarVariantesAgotadasAsync`,
  `IGrupoModificadoresRepository.ListarVinculosDeGruposActivosAsync` e `IOpcionModificadorRepository.ListarActivasDeGruposAsync` (con los
  ids de los grupos visibles). Combina `VariantesOfrecidas` (010), `GruposVisibles` y `TipoPlatilloPublico`; un grupo sólo cuenta si está
  vinculado al platillo o a una variante ofrecida (no a una agotada).
- Feature 013 (RF-01..RF-03): los platillos `configurable` de `MenuPublicoDto` añaden `Ingredientes`, `Grupos` y `Variantes`
  (`MenuPublicoGrupoDto`, `MenuPublicoOpcionDto`, `MenuPublicoVarianteDto`; nulos en los `simple`). El handler reordena en memoria grupos
  (nombre ordinal, id) y opciones (orden, nombre ordinal, id) para no depender de la colación de Postgres, y no repite en una variante un
  grupo ya vinculado al platillo.

## Consultas del tablero (feature 017, T-03)

- `Application/Features/Tablero/ObtenerTableroCocina` y `ObtenerTableroCaja`: query + handler + DTO por tablero. Cada handler hace dos lecturas
  (`IPedidoRepository.ListarActivosAsync(estados)` y `ObtenerZonaHorariaSucursalAsync`): Cocina pide `Confirmada` y `EnPreparacion`; Caja
  suma `ListaParaEntrega`. Los DTO de Cocina no llevan cliente ni importes; los de Caja no llevan líneas. `Canal`/`Estado` salen con `ToString()`.
- `TableroController` (`api/r/{slug}/s/{sucursal}/tablero`): `GET cocina` (`RequiereRol` administradores y cocinero) y `GET caja` (administradores
  y cajero). El aislamiento por restaurante y sucursal lo dan los middlewares (404) y los filtros globales del repositorio.
- `Application/Features/Tablero/Reimpresion` (030): `ReimprimirTicketCommand` + validador + handler + `ReimpresionDto`. Con él el tablero también
  crea trabajos de impresión: `TableroController` expone `POST pedidos/{id:guid}/reimpresion` (`RequiereRol` administradores, cajero y cocinero; el
  handler limita al cocinero a `Cocina`), recibe `ReimpresionPeticion(Estacion)` como texto y el handler guarda el `TrabajoImpresion` y avisa a los
  teléfonos por `INotificadorImpresion`. `FiltroExcepciones` traduce `ReimpresionNoPermitidaException` a 400.
- Frontend de Caja (030): `PedidoCaja` añade "Reimprimir" en todos sus pedidos y abre `DialogoReimpresion` (`web/src/tablero`, «¿Qué ticket
  reimprimir?» con Mostrador, Cocina y Cancelar; Escape cierra). `TableroCajaPagina` envía `reimprimir` (`apiTablero`) con una mutación propia que no
  recarga el tablero; el aviso «Reimpresión enviada a {estación}» (`role="status"`) y el error (`mensajeDeReimpresion`: el `detail` o «No se pudo
  reimprimir el ticket.») se muestran sólo en ese pedido y se limpian al empezar otra acción.
- Frontend de Cocina (030): `TarjetaCocina` añade "Reimprimir" sin pregunta; `PedidosCocina` (`TableroCocinaPagina`) envía `reimprimir` con
  estación `Cocina` y muestra aviso y error por pedido igual que Caja, sin recargar el tablero.

## Tiempo real del tablero (feature 017, T-04)

- `Application/Abstracciones/INotificadorTablero` (`PedidoCambioAsync(restauranteId, sucursalId, pedidoId, TipoCambioTablero, ct)`,
  `TipoCambioTablero { Nuevo, Actualizado }`): las implementaciones nunca lanzan (RF-20). `ConfirmarPedidoWebHandler` (016) avisa `Nuevo`
  tras guardar la confirmación que pasa de `PendienteConfirmacion` a `Confirmada` (la repetida no avisa) y, por defensa, si el aviso lanza lo registra como `Warning` (sólo el id del pedido) y responde igual.
- `WebApi/TiempoReal/TableroHub` (`MapHub` en `TableroHub.Ruta` = `/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`, `[Authorize(Roles =
  administrador_general, administrador_sucursal, cocinero, cajero)]`, con `UseAuthorization()` después de los middlewares de contexto): sin
  métodos públicos; `OnConnectedAsync` une la conexión al grupo `"{restauranteId}:{sucursalId}"`. La sucursal la lee de `SucursalFijada`
  (`HttpContext.Items`, que escribe `MiddlewareContextoSucursal` junto con `ContextoSucursal`): SignalR conserva los `Items` de la petición de
  conexión pero le da al hub otro ámbito de DI, donde `ContextoSucursal` llega vacío. Sin sucursal fijada o con rol ajeno → `Context.Abort()`.
  Orden de rechazo: sucursal no asignada o de otro restaurante 404 (middlewares) → sin token 401 → rol de otro tipo 403.
- `WebApi/TiempoReal/NotificadorTableroSignalR` (singleton, `IHubContext<TableroHub>`): envía `PedidoCambio` `{ pedidoId, tipo }` (`"nuevo"` /
  `"actualizado"`, RNF-03) al grupo; captura cualquier excepción y la registra (`Warning`, sólo el id del pedido).
- JWT (`AddJwtBearer` → `OnMessageReceived`): acepta `?access_token=` sólo si la ruta es la del hub o su `/negotiate` (RNF-02); en cualquier
  otra ruta se ignora y la petición sin cabecera responde 401.
- nginx (`apps/web/nginx.conf`): `map $http_upgrade $connection_upgrade` y, en `location /api/`, `proxy_http_version 1.1`, `Upgrade`,
  `Connection` y `proxy_read_timeout 1h`. Vite: `'/api': { target, ws: true }`.

## Tiempo real y alerta sonora en el cliente (feature 017, T-07)

- `apps/web/src/tablero/useTiempoRealTablero.ts`: conexión SignalR (`@microsoft/signalr` 8.x) a `/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`
  con `accessTokenFactory` (token de la sesión, enviado como `access_token`). `PedidoCambio` invalida `claveTablero(vista, slug, sucursal)` y
  llama a `alAvisar(tipo)`. Reintentos 0/2/5/10 s y luego cada 30 s sin límite (`withAutomaticReconnect` nunca devuelve `null`; `onclose` y un
  `start()` fallido reinician con la misma pauta); tras reconectar o un `start()` posterior a una caída se invalida para recuperar lo ocurrido
  sin conexión. Un 401 en la negociación llama a `notificarSesionInvalida()` (`api/cliente.ts`, mismos manejadores que `alSesionInvalida`).
  Se detiene al desmontar o al cambiar de sucursal; devuelve `{ conectado }`.
- `apps/web/src/tablero/useAlertaSonora.ts`: `{ activado, alternar, sonar }`; `sessionStorage` `tablero.sonido`; `alternar` crea/reanuda el
  `AudioContext` (requiere gesto) y `sonar` emite dos tonos con `OscillatorNode` sólo si está activado. Todo acceso al almacenamiento y al audio va en `try/catch`.

## Pantallas de Cocina y Caja (feature 017, T-08 y T-09)

- Rutas `/r/{slug}/tablero/cocina` (`TableroCocinaPagina`, `ROLES_COCINA`: administradores y cocinero) y `/r/{slug}/tablero/caja`
  (`TableroCajaPagina`, `ROLES_CAJA`: administradores y cajero); el menú lateral enlaza "Cocina" y "Caja" según esos roles (RF-23).
- `VistaTablero`: parte común de las dos vistas. `useSucursalTablero` elige la sucursal (el general, todas las activas; el resto, las de
  `mi-sesion`) y la recuerda en `sessionStorage` `tablero.sucursal.{slug}`; `SelectorSucursalTablero` sólo aparece con más de una. La vista de
  la sucursal se monta con `key` = sucursal, así que cambiarla cierra la conexión anterior. Abre `useTiempoRealTablero` y `useAlertaSonora`
  (un aviso `nuevo` llama a `sonar()`); `BarraTablero` muestra título, selector, "Activar sonido" / "Silenciar" y el aviso de conexión.
- Cocina: `TarjetaCocina` (número, hora `HH:mm` en la zona recibida, canal, `hace {n} min` con `useReloj(30 s)`, estado, líneas y
  opciones; "Iniciar preparación" / "Lista"). Caja: `PedidoCaja` (cliente, teléfono, total con `formatearPrecio`, "Por cobrar" / "Pagado";
  "Entregada" deshabilitado con "Cobra antes de entregar" mientras no esté cobrado) y `DialogoCobro` (confirmación del cobro).
- Acciones con `useMutation`: el botón se deshabilita mientras espera, el `detail` del servidor se muestra en la tarjeta del pedido y siempre
  se invalida la consulta de la vista (`claveTablero`). Textos visibles comunes en `presentacion.ts` (`NOMBRES_ESTADO`, `NOMBRES_CANAL`).
- Pruebas simuladas: `e2e/apiSimuladaTablero.ts` (estado en memoria compartido por las dos vistas, cola de errores de las acciones) y
  `e2e/hubSimulado.ts` (negociación con `page.route`, servidor SignalR con `page.routeWebSocket`, protocolo JSON con separador `\x1e`).

## Cancelación de pedidos (feature 018)

- `TableroController`: `POST pedidos/{id:guid}/cancelacion` (`RequiereRol` administradores y cajero) recibe `CancelacionPeticion(Motivo,
  Detalle)` y envía `CancelarPedidoCajaCommand` (`Application/Features/Tablero/Cancelacion`, sobre `AccionTablero`: guardado, un reintento y
  aviso `actualizado` a los tableros; WhatsApp al cliente por `IEnviadorWhatsApp`). `Motivo` llega como texto y `MotivoComoEnum()` lo traduce:
  sin `JsonStringEnumConverter` en el proyecto, un enum en el cuerpo haría que un valor desconocido lo rechazara el enlace del modelo (error en
  `cuerpo`); así lo rechaza el validador con el error en `motivo`.
- `PedidosPublicosController`: `POST pedidos/{id:guid}/cancelacion` (`[EndpointAnonimo]`, sin cuerpo) envía `CancelarPedidoClienteCommand`
  (`Application/Features/Pedidos/CancelarPedidoCliente`, reglas y recargas de `PedidoPorConfirmar`) y responde `PedidoPublicoDto`.
- `AccionTablero.AplicarAsync` (`Application/Features/Tablero/Acciones`): carga, transición, guardado con un reintento y aviso `actualizado`, como
  `EjecutarAsync`, pero devuelve `(Pedido, Cambio)` para que el llamador (la cancelación de Caja) envíe el WhatsApp sólo tras un cambio real.
- `PedidoPublicoMapeo.AsDtoAsync` (`Application/Features/Pedidos/ObtenerPedidoPublico`, interno): arma el `PedidoPublicoDto` con el estado efectivo;
  lo comparten la consulta del pedido (016) y la cancelación del cliente.
- Frontend de Caja: `PedidoCaja` añade el botón "Cancelar"; `DialogoCancelacion` (`web/src/tablero`) pide el motivo (lista fija, texto libre con
  "Otro", aviso de devolución si el pedido está cobrado), atrapa el foco, y devuelve el foco a "Cancelar" de la tarjeta al cerrar.
  `TableroCajaPagina` guarda sólo el id del pedido a cancelar (el diálogo lo deriva de la lista, se cierra si desaparece) y muestra el aviso
  `role="status"` con `textoAvisoCancelacion` (más "Devuelve {total} al cliente." si estaba cobrado) y el botón "Cerrar aviso".
- Frontend del cliente: `ConfirmarPedidoPagina` (`web/src/publico`) añade "Cancelar pedido" con la pregunta de confirmación ("Sí, cancelar" /
  "Volver"); `cancelarPedido` (`publico/apiPedidos`) envía la cancelación; ante un 409 o 404 se vuelve a consultar el pedido. Un pedido `Cancelada` muestra
  "Pedido #{numero} cancelado".
- Concurrencia: la expiración masiva (`PedidoRepository.ExpirarPendientesAsync`, `ExecuteUpdate`) cambia `xmin`; la cancelación del cliente que
  leyó antes choca al guardar, recarga, ve `Expirada` y responde 409 (prueba `CancelacionClienteConcurrenciaTests`, PostgreSQL real).

## Aviso de orden lista (feature 020)

- `Pedido.AvisoListaFallido` (Domain, `MarcarAvisoListaFallido()`) con la columna `aviso_lista_fallido` (migración `AgregarAvisoListaFallido`,
  falso por defecto).
- `MarcarListaHandler` (`Application/Features/Tablero/Acciones`): tras `AccionTablero.AplicarAsync` y sólo si hubo cambio, envía por
  `IEnviadorWhatsApp` el aviso `AvisoWhatsApp.OrdenLista(nombre, numero)` (texto simulado: `MensajeLista.Texto`) desde `OrigenWhatsApp.De(sucursal)`; si devuelve `false`, lanza o no se encuentra la sucursal, registra
  sólo el id del pedido y llama a `AccionTablero.MarcarAsync`. La respuesta (`AccionTableroDto`) se toma antes y no cambia (017).
- `AccionTablero.MarcarAsync(id, marca)`: marca sin cambiar estado ni pago, con un reintento por `xmin`, aviso `actualizado` y sin lanzar.
- `ObtenerTableroCajaHandler` mapea `PedidoCajaDto.AvisoListaFallido` → JSON `avisoListaFallido` en `GET …/tablero/caja`.
- Pruebas: `Restaurante.Domain.Tests/Pedidos/PedidoAvisoListaTests`, `Restaurante.Application.Tests/Features/Tablero/AvisoListaTests`,
  `Restaurante.Infrastructure.Tests/Pedidos/PedidoAvisoListaPersistenciaTests`, `Restaurante.WebApi.Tests/Tablero/AvisoListaTableroTests`
  (`FabricaApi.WhatsApp`, `EnviadorWhatsAppPrueba`), Vitest en `apps/web`, `apps/web/e2e/avisoLista.spec.ts` (simulada) y
  `apps/web/e2e-stack/avisoLista.spec.ts` (sistema completo).

## Impresión: dominio y persistencia (feature 021, T-01 a T-03 y T-05)

- Dominio (`Domain/Impresion`): `DispositivoImpresion` (impresora de una sucursal: nombre, `AnchoPapel` 58/80, `EstacionImpresion` como `[Flags]`
  Mostrador/Cocina, huella SHA-256 del código, `EliminadaEn` para el borrado lógico; `Crear`, `Editar`, `CambiarCodigo`, `DarDeBaja`) y
  `TrabajoImpresion` (un original por pedido y estación; además puede haber reimpresiones (030);
  `EstadoTrabajoImpresion` Pendiente/Enviado/Impreso/Fallido/Descartado; `Reclamar`, `InformarResultado`,
  `Descartar`; `VigenciaReclamo` = 2 min). `TrabajoNoDisponibleException` y `TrabajoNoReclamadoException` son los errores de reclamo y resultado.
- Persistencia (T-02, migración `AgregarColaImpresion`): tablas `dispositivos_impresion` y `trabajos_impresion` (ambas `IEntidadDeSucursal`, con los filtros
  globales de restaurante y sucursal; la primera, además, por `eliminada_en`). Sólo se guarda la huella en `huella_codigo` (`char(64)`): el código en claro no
  tiene columna. `xmin` es el token de concurrencia de ambas. Índices: `huella_codigo` único; `(pedido_id, estacion)` único sólo entre originales
  (`TrabajoImpresionConfiguration.IndicePedidoEstacion`) y único entre trabajos `Pendiente`, `Enviado` o `Fallido`
  (`IndicePedidoEstacionEsperando`, 030, migración `ReimpresionTickets`, que añade `es_reimpresion` y `solicitado_por_usuario_id`); y
  `(sucursal_id, estado, creado_en)`. `ListarPorPedidoAsync` lista los trabajos de un pedido y estación, y el choque con el índice de espera sale como
  `TrabajoEsperandoException`. `trabajos_impresion.dispositivo_id` no tiene FK, así que dar
  de baja una impresora no rompe trabajos ya reclamados. Repositorios `DispositivoImpresionRepository` y `TrabajoImpresionRepository`:
  `GuardarCambiosAsync` traduce `DbUpdateConcurrencyException` a `ConflictoConcurrenciaException`.
- `Infrastructure/Seguridad/GeneradorCodigoVinculacion` (`IGeneradorCodigoVinculacion`): código de 32 bytes de `RandomNumberGenerator` en base64url sin
  relleno (43 caracteres) y su huella SHA-256 en hexadecimal minúsculo (64 caracteres). El código nunca se guarda ni se registra.
- Gestión (T-03, `Application/Features/Impresoras`): `ListarImpresorasQuery`, `CrearImpresoraCommand`, `EditarImpresoraCommand`,
  `RegenerarCodigoImpresoraCommand`, `DarDeBajaImpresoraCommand`; `ValidadorDatosImpresora` (nombre, ancho, estaciones) y `MensajesImpresoras`.
  `ImpresoraDto` e `ImpresoraConCodigoDto` (el código sale sólo en el alta y la regeneración; su `ToString()` lo omite). Nombre repetido en la sucursal
  (sin distinguir mayúsculas) → 409.
- Creación de trabajos (T-05, `Application/Features/Impresion/CreadorTrabajosImpresion`): sólo agrega al contexto compartido un trabajo por estación
  atendida por alguna impresora activa de la sucursal (orden Mostrador, Cocina). `ConfirmarPedidoWebHandler` lo llama en la transición real a `Confirmada`
  y guarda pedido y trabajos con `IVerificacionPedidoRepository.GuardarCambiosAsync` (una transacción). Si dos confirmaciones compiten y la perdedora
  choca con el índice único `(pedido_id, estacion)` (SqlState 23505), ese guardado lo traduce a `ConflictoConcurrenciaException`: el handler recarga y
  responde con lo que quedó guardado (021/RF-12).
- Pruebas: `Restaurante.Domain.Tests/Impresion`, `Restaurante.Infrastructure.Tests/Impresion/ColaImpresionPersistenciaTests` y
  `Persistencia/ConcurrenciaConfirmacionIntegracionTests` (PostgreSQL), `Restaurante.Application.Tests/Features/Impresoras` y `Features/Impresion`.

## Impresoras de la sucursal (feature 021, T-04)

- `WebApi/Controllers/ImpresorasController` (`api/r/{slug}/s/{sucursal}/impresoras`, `RequiereRol` administrador general y de sucursal): delgado, sólo MediatR sobre
  `ListarImpresorasQuery`, `CrearImpresoraCommand` (201 con `Location` a `…/impresoras/{id}`), `EditarImpresoraCommand`, `RegenerarCodigoImpresoraCommand`
  (`POST …/{id}/codigo`, 200) y `DarDeBajaImpresoraCommand` (204). Cuerpo `DatosImpresoraPeticion { nombre, ancho, estaciones }`. 400 "Datos inválidos" por campo,
  409 nombre repetido y 404 vía `FiltroExcepciones`; la sucursal ajena ya es 404 por `MiddlewareContextoSucursal`. OpenAPI con `ProducesResponseType`.
- Pruebas: `Restaurante.WebApi.Tests/Impresion/ImpresorasApiTests`; dobles `AlmacenImpresion`, `DispositivoImpresionRepositoryEnMemoria` y
  `TrabajoImpresionRepositoryEnMemoria` (`Infraestructura/ImpresionEnMemoria.cs`, `FabricaApi.Impresion`) que emulan los filtros de restaurante, sucursal y `EliminadaEn`.
  `IGeneradorCodigoVinculacion` es el real de Infrastructure.
- Ejemplos HTTP: `docs/context/http/impresion.http` (sección de impresoras).

## Cola del teléfono (feature 021, T-06)

- `WebApi/Seguridad/AutenticacionDispositivo`: `AuthenticationHandler` del esquema `Dispositivo` (registrado con `AddScheme`; el esquema por defecto sigue
  siendo el JWT). Corre al autorizar —después de `MiddlewareContextoSucursal`—, lee `SucursalFijada` de `Items` (sin ella falla), calcula la huella de
  `X-Codigo-Dispositivo` con `IGeneradorCodigoVinculacion.Huella` y busca la impresora activa con `IDispositivoImpresionRepository.ObtenerPorHuellaAsync`
  (filtros de restaurante, sucursal y bajas). Emite los claims `dispositivo_id`, `estaciones` y `ancho` (ancho del papel, 022); el desafío escribe el 401 "Dispositivo no autorizado" con
  `RespuestasProblema` y `WWW-Authenticate: Dispositivo`. Nunca registra el código (RNF-02).
- `WebApi/Seguridad/DispositivoActual` (scoped) implementa `Application/Abstracciones/IDispositivoActual` desde esos claims.
- `WebApi/Controllers/ImpresionController` (`api/r/{slug}/s/{sucursal}/impresion/trabajos`, `[Authorize(AuthenticationSchemes = "Dispositivo")]`):
  delgado sobre `ListarTrabajosDisponiblesQuery` (`GET`), `ReclamarTrabajoCommand` (`POST /{id}/reclamo`) e `InformarResultadoTrabajoCommand`
  (`POST /{id}/resultado`, cuerpo `ResultadoTrabajoPeticion { impreso }`, validador → 400). La guarda del Art. 9 (`GuardaEndpointsTests`) acepta este
  esquema como decisión explícita. OpenAPI: esquema `Dispositivo` (apiKey en cabecera) y `RequisitoDispositivoOperationFilter`.
- `Application/Features/Impresion/`: `TrabajoImpresionDto`, la consulta y los dos comandos. Trabajo inexistente, de otra sucursal (filtro del repositorio) o
  de una estación que el dispositivo no atiende → `NoEncontradoException` (404). `ConflictoConcurrenciaException` al guardar el reclamo → `ConflictoException`
  con el mensaje de RF-16 (sin reintento); `FiltroExcepciones` mapea `TrabajoNoDisponibleException` y `TrabajoNoReclamadoException` a 409 "Conflicto".
- Pruebas: `Restaurante.Application.Tests/Features/Impresion/ColaImpresionTests`, `Restaurante.WebApi.Tests/Impresion/ColaImpresionApiTests` (incluye un
  `ILoggerProvider` de captura para RNF-02 y el OpenAPI).
- Ejemplos HTTP: `docs/context/http/impresion.http` (sección del teléfono).

### Aviso en tiempo real a los teléfonos (feature 021, T-07)

- `Application/Abstracciones/INotificadorImpresion.NuevoPedidoGuardadoAsync(restauranteId, sucursalId, pedidoId, ct)`: las implementaciones nunca lanzan.
- `WebApi/TiempoReal/ImpresionHub` (`MapHub` en `ImpresionHub.Ruta` = `/api/r/{slug}/s/{sucursal}/impresion/tiempo-real`,
  `[Authorize(AuthenticationSchemes = "Dispositivo")]`): sin código válido la negociación responde 401. `OnConnectedAsync` lee `SucursalFijada` de
  `Items` (como `TableroHub`), aborta si falta o no hay claim `dispositivo_id` y une la conexión al grupo `ImpresionHub.Grupo` =
  `impresion:{restauranteId}:{sucursalId}`. Evento `ImpresionHub.Evento` = `NuevoPedidoGuardado` con `{ pedidoId }`. El código viaja en la cabecera
  `X-Codigo-Dispositivo` (no se acepta `access_token` en la query: esa excepción es sólo del `TableroHub`).
- `WebApi/TiempoReal/NotificadorImpresionSignalR` (singleton, `IHubContext<ImpresionHub>`): envía el evento al grupo; ante un fallo registra una
  advertencia sólo con el id del pedido. Registrado en `DependencyInjection`.
- `ConfirmarPedidoWebHandler` recibe `INotificadorImpresion`: tras guardar y avisar a los tableros, si `CreadorTrabajosImpresion.AgregarAsync` devolvió
  trabajos avisa con `CancellationToken.None` dentro de un `try/catch` que registra una advertencia con el id del pedido (RF-20).
- Pruebas: `Restaurante.Application.Tests/Features/Impresion/AvisoImpresionTests` (con el doble `Dobles/NotificadorImpresionEspia`),
  `Restaurante.WebApi.Tests/Impresion/ImpresionHubTests` (cliente SignalR con la cabecera por LongPolling).
- Limitación conocida: la autenticación ocurre al conectar; un teléfono dado de baja o con código regenerado sigue recibiendo el evento (sólo un id) hasta
  desconectarse. Cerrar esas conexiones queda diferido (PRN-03).
- Ejemplos HTTP: `docs/context/http/impresion.http` (negociación del hub).

## Pantalla de impresoras (feature 021, T-08)

- Ruta `/r/{slug}/impresoras` (`apps/web/src/App.tsx`) → `apps/web/src/impresoras/ImpresorasPagina` bajo `RutaProtegida` con `ROLES_IMPRESORAS`
  (`administrador_general` y `administrador_sucursal`); el menú lateral enlaza "Impresoras" según esos roles.
- `ImpresorasPagina`: lista de la sucursal elegida (ancho y estaciones), alta/edición con `FormularioImpresora` (58/80 mm; Mostrador y Cocina marcadas;
  409 junto al nombre y 400 por campo) y confirmaciones de `Regenerar código` y `Dar de baja` (`textoRegenerar`, `textoBaja`). `DialogoCodigo` muestra el
  código una sola vez con `AVISO_CODIGO` y `Copiar`; al cerrarlo se limpia el estado local y se reinician las mutaciones para que el código no quede en la
  caché de TanStack Query.
- `impresoras/api.ts`: llamadas a `api/r/{slug}/s/{sucursal}/impresoras` (listar, crear, editar, regenerar, dar de baja) con tipos `Impresora` e
  `ImpresoraConCodigo`.
- Pruebas: `impresoras/ImpresorasPagina.test.tsx` (Vitest, `021/RF-09`), `apps/web/e2e/impresoras.spec.ts` (simulada, `apiSimuladaImpresoras`) y
  `apps/web/e2e-stack/impresion.spec.ts` (sistema completo).

## Ticket ESC/POS (feature 022)

- `Application/Features/Impresion/Tickets/`: `GeneradorTicket.Armar(pedido, DatosTicketSucursal, estacion, ancho, reimpresionEn?)` produce un `Ticket` (renglones con
  `AlineacionRenglon` y `EstiloRenglon`; `ComoTexto()` para pruebas y depuración) con `MaquetadorColumnas` (ancho 32/48, columna de precio, continuaciones con
  sangría de 2) y `FormatoMonto` (cultura invariante, `$1,234.50`, IVA `TasaIva` = 16). `CodificadorEscPos.Codificar(ticket)` lo convierte a bytes CP858
  (NFC antes de codificar; un `?` por carácter no representable). `TextoImprimible.Sanear` aplica ese saneado a los textos del pedido ANTES de
  maquetar, para que `Length` sea igual a las columnas impresas y el precio quede alineado. Funciones puras: sin acceso a datos ni logs del contenido (Art. 1.5).
- Reclamo (`ReclamarTrabajoCommand`): carga el pedido con `IPedidoRepository.ObtenerPorIdAsync` y `ObtenerDatosTicketSucursalAsync`, arma y codifica el ticket ANTES de reclamar
  con el ancho de la impresora (`IDispositivoActual.Ancho`; una reimpresión, 030, lleva la leyenda «REIMPRESIÓN» con el `CreadoEn` del trabajo) y responde `TrabajoReclamadoDto { id, pedidoId, numeroOrden, estacion,
  estado, intentos, ticket }` (base64). Pedido `Cancelada` o trabajo `Descartado` → `PedidoCanceladoException` → 409 "El pedido de este
  trabajo fue cancelado." vía `FiltroExcepciones`; el trabajo disponible pasa a `Descartado` (`TrabajoImpresion.Descartar`), salvo uno `Enviado` vigente de
  otra impresora, que no cambia. Repetir el reclamo del mismo dispositivo devuelve el mismo ticket sin tocar el trabajo.
- Cola (`ListarTrabajosDisponiblesQuery`, `TrabajoImpresionRepository`): omite los trabajos de pedidos cancelados; la forma de `TrabajoImpresionDto` no cambia.
- `WebApi/Controllers/ImpresionController`: el reclamo devuelve `TrabajoReclamadoDto` (OpenAPI actualizado, con el 409).
- Pruebas: `Restaurante.Application.Tests/Features/Impresion/Tickets/*` y `ColaImpresionTests`, `Restaurante.Infrastructure.Tests/Impresion/
  ColaImpresionPersistenciaTests`, `Restaurante.WebApi.Tests/Impresion/ColaImpresionApiTests` y `apps/web/e2e-stack/ticket.spec.ts` (sistema completo:
  ticket de Mostrador y de Cocina decodificados, cancelación en caja y 409).
- Ejemplos HTTP: `docs/context/http/impresion.http` (reclamo con el ticket).

## Menú por WhatsApp: webhook, configuración y buzón (feature 023, T-09)

- `Application/Abstracciones/IVerificadorFirmaWhatsApp` + `Infrastructure/WhatsApp/VerificadorFirmaWhatsApp` (singleton): HMAC-SHA256 del cuerpo exacto con
  `WHATSAPP_APP_SECRET`, `FixedTimeEquals`. `Application/Features/WhatsApp/Recepcion/OpcionesWebhookWhatsApp(TokenVerificacion, SecretoApp)` (`Habilitado`).
- `WebApi/Controllers/WebhookWhatsAppController` (`api/whatsapp/webhook`, `[EndpointAnonimo]`): sin restaurante ni sucursal en la ruta, así que
  `MiddlewareContextoRestaurante`/`MiddlewareContextoSucursal` no intervienen (el tenant sale del `phone_number_id` en `RecibirMensajesWhatsAppCommand`).
  OpenAPI con 200/401/403/404/413/500. El registro sólo lleva el tipo de la excepción (Art. 1.5).
- `WebApi/Controllers/PruebasWhatsAppController` (`api/pruebas/whatsapp/mensajes`): 404 si `OpcionesVerificacion.ModoPruebas` es falso; envía
  `Application/Features/WhatsApp/Buzon/ListarBuzonWhatsAppQuery` (validador del teléfono E.164 mexicano, DTO `MensajeBuzonWhatsAppDto`).
- `WebApi/Configuracion/ConfiguracionEntorno`: `WHATSAPP_VERIFY_TOKEN`, `WHATSAPP_APP_SECRET` (opcionales) y `WEB_PUBLIC_URL` (opcional, validada; si falta,
  `OrigenesCors[0]`) → `ResultadoConfiguracion.UrlWebPublica` llena `OpcionesWhatsApp`. `Program.cs` avisa al arrancar si el webhook queda desactivado.
- `DependencyInjection.AddWebApiServices(..., OpcionesWebhookWhatsApp?)` registra las opciones y el verificador.
- Pruebas: `Restaurante.WebApi.Tests/WhatsApp/WebhookWhatsAppTests`, `PruebasWhatsAppTests`, `Configuracion/ConfiguracionEntornoTests` y `ArranqueTests`,
  `Restaurante.Infrastructure.Tests/WhatsApp/VerificadorFirmaWhatsAppTests`; `FabricaApi.AjustarWebhookWhatsApp` (token `token-prueba`, secreto `secreto-prueba`).
- Ejemplos HTTP: `docs/context/http/whatsapp.http`; configuración: `.env.example`, `docker-compose.yml`, `docs/ONBOARDING.md`.
- E2E con el sistema real (T-10): `apps/web/e2e-stack/whatsappMenu.spec.ts` firma el cuerpo con `WHATSAPP_APP_SECRET` (`node:crypto`; los specs WhatsApp de e2e-stack fallan con un mensaje claro si faltan las variables de entorno),
  asigna el `phone_number_id` desde la edición de la sucursal y sondea `GET /api/pruebas/whatsapp/mensajes` (requiere `WHATSAPP_MODO_PRUEBAS=true`).

## Carrito por WhatsApp (feature 024)

- Domain (`WhatsApp/`): `CarritoWhatsApp` (`MaximoPorLinea` 99, `MaximoLineas` 20, `Vigencia` 2 h desde `UltimoCambio`) + `LineaCarritoWhatsApp`;
  `ConversacionWhatsApp` gana `VarianteEnEspera` (la variante a la que se le pregunta la cantidad).
- Application (`Features/WhatsApp/`): `ICarritoWhatsAppRepository`; `InterpreteMensajeCliente` y los ids (`agr:`, `var:`, `cant:`, `carrito`, `terminar`);
  `MenuWhatsApp` con las variantes pedibles; `ResumenCarritoWhatsApp` (resumen y total con `FormatoMonto`); `BotCarritoWhatsApp` (agregar, cantidad, topes, ver,
  terminar, cancelar); `BotMenuWhatsApp` con el orden de decisión BAJA → inactiva → CANCELAR → reintento → horario → CARRITO/TERMINAR → bienvenida (+ recordatorio)
  → selección → espera de cantidad → ayuda; `PurgarCarritosWhatsAppCommand` (carritos caducados).
- Infrastructure: tablas `carritos_whatsapp` y `lineas_carrito_whatsapp` (`xmin`), columna de `VarianteEnEspera` en las conversaciones, migración
  `WhatsAppCarrito` y `CarritoWhatsAppRepository`.
- WebApi: `ProcesadorBandejaWhatsApp` lanza la purga de carritos junto a la del buzón.
- Registros (Art. 1.5): sólo ids; nunca el teléfono completo, el texto de los mensajes ni el contenido del carrito.
- E2E con el sistema real: `apps/web/e2e-stack/whatsappCarrito.spec.ts` (024/RF-13); helpers compartidos con la 023 en `apps/web/e2e-stack/whatsappComun.ts`.
- Ejemplos HTTP: `docs/context/http/whatsapp.http` (agregar con `agr:`/`cant:` y `CARRITO`).

## Cierre por WhatsApp (feature 025)

- Domain (`WhatsApp/`): `CarritoWhatsApp` gana el estado del cierre (`PasoCierre`, `NombreCliente`, `VersionResumen`, `PrecioMostrado` por línea).
- Application: `AvisosPedidoConfirmado` (avisos tras confirmar, extraído de la confirmación web); `AtencionWhatsApp` (sucursal cerrada y margen de 30 min, compartido por el bot y el
  comando); `ResumenFinalWhatsApp` (precios con `ConstructorMenuOfrecido` + `ValidadorPedido`, textos del resumen final, ticket y cambios); `CerrarPedidoWhatsAppCommand`
  (registro del pedido `Confirmada` con canal `WhatsAppBot`, límite de 3 por hora, transacción y clave de idempotencia); `BotCierreWhatsApp` (petición del nombre, resumen
  y confirmación); `BotMenuWhatsApp` con el nuevo orden de decisión de 12 pasos. Ids nuevos: `usar-nombre` y `confirmar:{carritoId:N}:{version}`.
- Infrastructure: columnas del cierre en `carritos_whatsapp` y `lineas_carrito_whatsapp`, migración `WhatsAppCierre` y dos consultas nuevas de `IPedidoRepository`
  (pedidos recientes del teléfono por canal y nombre recordado).
- Sin cambios en tablero, impresión, aviso de lista, bandeja ni buzón: el pedido entra por los mismos avisos que el de la web.
- Registros (Art. 1.5): sólo ids; nunca el teléfono, el nombre, el texto de los mensajes ni el contenido del pedido.
- E2E con el sistema real: `apps/web/e2e-stack/whatsappCierre.spec.ts` (025/RF-07); `whatsappCarrito.spec.ts` ahora termina en la petición del nombre. Los helpers de
  conversación (`conversacion`, `botonDe`, `botonesDe`, `textoPlano`, `cuerpoDe`) viven en `whatsappComun.ts`.
- Ejemplos HTTP: `docs/context/http/whatsapp.http` (terminar, nombre y confirmar).

## Elección de opciones por WhatsApp (feature 026)

- Domain (`WhatsApp/`): `ConversacionWhatsApp` gana la elección en curso (`GrupoEnCurso`, `OpcionesElegidas`); `CarritoWhatsApp.Agregar` combina por variante + conjunto de opciones (`LineaCarritoWhatsApp.OpcionIds`); el cierre
  de la 025 pasa de «por variante» a «por línea».
- Application (`Features/WhatsApp/`): `ConstructorMenuOfrecido` (orden de grupos de 013/RF-02), `ReglaGrupoWhatsApp`, `PaginadorListasWhatsApp.Opciones` + ids nuevos (`opc:{opcionId}`, `opc-listo:{grupoId}`, `opc-rehacer:{grupoId}`, `opcs:{grupoId}:{pagina}`),
  `EleccionWhatsApp`, `BotOpcionesWhatsApp` (lista por grupo, toques, «Volver a elegir», páginas) y ajustes en `MenuWhatsApp`, `BotCarritoWhatsApp`, `ResumenCarritoWhatsApp`, `ResumenFinalWhatsApp`,
  `CerrarPedidoWhatsAppCommand`, `TextosBotWhatsApp` (se elimina `NoSePuedePedir`) y el orden de decisión de `BotMenuWhatsApp`.
- Infrastructure: dos columnas en `conversaciones_whatsapp`, migración `WhatsAppOpciones`.
- Sin cambios en la web, el backoffice, el tablero ni la impresión: el pedido lleva las opciones como el de la web.
- Registros (Art. 1.5): sólo ids; nunca el teléfono, el texto del cliente ni las opciones.
- E2E con el sistema real: `apps/web/e2e-stack/whatsappOpciones.spec.ts` (026/RF-07); helpers en `whatsappComun.ts`.
- Ejemplos HTTP: `docs/context/http/whatsapp.http` (elegir una opción con `opc:`, «Ninguno», «Volver a elegir» y más páginas).

## Edición del carrito por WhatsApp (feature 027)

- Domain (`WhatsApp/`): `CarritoWhatsApp.QuitarLinea` y `CambiarCantidad` (reinician el cierre, `UltimoCambio` y `UltimoMensajeAplicado`); `ConversacionWhatsApp.LineaEnEspera`.
- Application (`Features/WhatsApp/`): seis selecciones e ids nuevos en `PaginadorListasWhatsApp` (`editar`, `edls:{pagina}`, `edl:{lineaId}`, `qtl:{lineaId}`, `cql:{lineaId}`, `sqt:{lineaId}`) y su lista `Lineas`; «cero» en
  `InterpreteMensajeCliente`; `LineaVista` gana el id de la línea; bot nuevo `BotEdicionCarritoWhatsApp` (lista de líneas, detalle, quitar, cambiar cantidad); tres botones en los resúmenes (`BotCarritoWhatsApp`,
  `BotCierreWhatsApp`); ruteo y espera de la cantidad en `BotMenuWhatsApp`; textos en `TextosBotWhatsApp`.
- Infrastructure: columna `linea_en_espera` en `conversaciones_whatsapp`, migración `WhatsAppEdicionCarrito`.
- Sin cambios en la web, el backoffice, el tablero ni la impresión.
- Registros (Art. 1.5): sólo ids; nunca el teléfono, el texto del cliente ni el contenido del carrito.
- Pruebas de flujo por la bandeja: `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/EdicionCarritoWhatsAppTests.cs` (027/RF-06, RF-08, RF-09, RF-14).
- E2E con el sistema real: `apps/web/e2e-stack/whatsappEditarCarrito.spec.ts` (027/RF-08); helpers en `whatsappComun.ts`.
- Ejemplos HTTP: `docs/context/http/whatsapp.http` (`editar`, `edl:`, `qtl:`, `cql:`, `sqt:`).

## App Android de impresión (feature 028, PRN-03a)

- `apps/android/` (Gradle, Kotlin 2.0.21, JVM 17) con dos módulos. `nucleo` (Kotlin/JVM puro, sin `android.*`) tiene toda la lógica detrás de puertos inyectables: `SesionVinculacion` +
  `ServicioVinculacion` (vinculación y 401), `ClienteImpresionApi` (OkHttp: `trabajos`, `reclamo`, `resultado`), `ClienteTiempoReal` + `ConexionHubSignalR` (hub, reconexión), `ProcesadorCola`
  (ciclos de la cola), `ServicioImpresoras`, `EstadoApp`, `Orquestador` y `PoliticaPantalla`. Las pruebas automáticas viven aquí (`./gradlew :nucleo:test`, sin SDK de Android).
- `app` (Android): `AppImpresion` (Application; construye el grafo y mantiene el `CoroutineScope` SupervisorJob + Default), `MainActivity` + Compose (`ui/Vincular`, `ui/Principal`, `ui/Impresoras`,
  `ui/Navegacion`), `ImpresoraBluetoothSpp` (SPP/RFCOMM) y `AlmacenCifrado` (`EncryptedSharedPreferences`). Compila con `./gradlew :app:assembleDebug` (necesita SDK y JDK 17).
- Flujo con el servidor: la app se vincula con el código de dispositivo (cabecera `X-Codigo-Dispositivo`, 021/022) y abre el hub `…/impresion/tiempo-real`. El `Orquestador` pide un ciclo al abrir, en cada
  conexión y en cada `NuevoPedidoGuardado`; el `ProcesadorCola` lista `trabajos`, reclama cada `Pendiente`/`Enviado`, manda los bytes ESC/POS tal cual a la impresora Activa e informa el `resultado`
  (hasta 3 intentos). Un 401 invalida la vinculación y la interfaz vuelve a «Vincular» con aviso.
- Registros (Art. 1): nunca el código de vinculación ni los bytes del ticket (`RegistroSeguro` oculta el código).
- Verificación manual con teléfono e impresora reales: `apps/android/README.md`.

### Segundo plano, retención y alarma (feature 029, PRN-03b)

- `nucleo`: `MotorImpresion` une lo que vive mientras hay vinculación (`Orquestador`, `ProgramadorComprobaciones`, `PoliticaAlarma`, `ObservadorFallos`) y lo detiene al desvincular o con un 401; `iniciar()` es
  idempotente. `ProcesadorCola` retiene (no reclama) si la impresora no está disponible o no tiene papel (`ConexionImpresora`, `EstadoPapel`). `RegistroFallos` persiste por el puerto `AlmacenEventos`.
- `app`: `ServicioImpresion` (servicio `connectedDevice`: arranca el motor, notificaciones, bloqueos de CPU y wifi), `ReceptorArranque` (encendido y actualización), `SonidoAlarma`, `AlmacenEventosArchivo` y las
  pantallas `ui/Principal` (avisos, alarma, retenidos) y `ui/Registro`; `ui/Sistema` reúne la exclusión de batería y el permiso de notificaciones.
- El servicio lo arrancan `ui/Principal` (cada vez que vuelve al frente), `ui/Vincular` (tras vincular) y `ReceptorArranque`. `AppImpresion.despachador` es de un solo hilo y en él corre el motor.
- Sin cambios en `apps/api` ni `apps/web`.

## Envío real por la Cloud API de WhatsApp (feature 031)

- `Infrastructure/WhatsApp/ClienteCloudApiWhatsApp` (excepción del Art. 8): único punto que llama a `graph.facebook.com`; `CrearHttpClient()` (10 s,
  TLS por defecto, conexiones renovadas cada 5 min) y `EnviarAsync(phoneNumberId, cuerpoJson, ct) → ResultadoEnvioCloud`. Pruebas con `ManejadorHttpFalso`.
- `Infrastructure/WhatsApp/EnviadorWhatsAppCloud`: `IEnviadorWhatsApp` real; arma las plantillas `codigo_pedido`, `orden_lista` y `pedido_cancelado`
  y las manda con `ClienteCloudApiWhatsApp`; el fallo queda en el log (`Warning`) sin datos sensibles.
- `Infrastructure/WhatsApp/SerializadorMensajeWhatsApp`: JSON de `/messages` de las respuestas del bot (`Tipo`, `Serializar`).
- `Infrastructure/WhatsApp/MensajeroWhatsAppCloud`: `IMensajeroWhatsApp` real; lee la sucursal (`ISucursalRepository`), envía con el cliente y no
  escribe en el buzón ni propaga errores (salvo cancelación pedida).
- Selección (T-06): `ConfiguracionEntorno` lee `WHATSAPP_ACCESS_TOKEN` (recortado; vacío = ausente) → `ResultadoConfiguracion.TokenAccesoWhatsApp`
  → `AddInfrastructureServices(..., tokenWhatsApp)`. Con token: `ClienteCloudApiWhatsApp` (singleton), `EnviadorWhatsAppCloud` y
  `MensajeroWhatsAppCloud`; sin él: `EnviadorWhatsAppRegistro` y `MensajeroWhatsAppBuzon`. `Program.cs` registra al arrancar el modo (sin el token).
- Con la Cloud API enviar no guarda nada: `AtenderMensajeWhatsAppHandler` confirma el estado en su guardado final (el buzón, en cada envío).
- Configuración: `.env.example`, `docker-compose.yml` (`${WHATSAPP_ACCESS_TOKEN:-}`); trámite con Meta en `docs/guias/whatsapp-meta.md`.
- Pruebas de la selección: `Restaurante.Infrastructure.Tests/WhatsApp/SeleccionEnviadorWhatsAppTests` y `ConfiguracionEntornoTests`.

## Menú lateral del portal del restaurante (feature 032)

- `apps/web/src/restaurante/seccionesRestaurante.ts`: lista única y ordenada de secciones (Sucursales, Menú, Modificadores, Agotados,
  Cocina, Caja, Impresoras, Usuarios) con su ruta, sus roles (`ROLES_RESTAURANTE`, `ROLES_COCINA`, `ROLES_CAJA`, `ROLES_IMPRESORAS`, `ROLES_GESTION_USUARIOS`, leídos al llamar) y sus
  patrones de ruta; `seccionesVisibles(rol)`, `seccionActual(rutaRelativa)` y `rutaRelativa(pathname)`.
- `apps/web/src/restaurante/MenuLateral.tsx`: botón «Abrir menú» y `<dialog aria-label="Menú">` abierto con `showModal()`, que deja inerte
  el resto de la página; `atraparFoco` hace que Tab y Mayús+Tab den la vuelta dentro del panel. «Cerrar menú», Esc, el clic en el fondo, elegir una opción o cambiar de ruta lo cierran y el foco vuelve al botón. La
  sección actual lleva `aria-current="page"`.
- `MarcoRestaurante` lo pasa, con sesión, a `EncabezadoMarca` (prop `menu`, antes del logo), así que aparece en todas las pantallas con
  sesión. `InicioRestaurante` ya no tiene botones de secciones: muestra «Abre el menú para ver las secciones.».
- Pruebas: Vitest en `seccionesRestaurante.test.ts`, `MenuLateral.test.tsx`, `MarcoRestaurante.test.tsx` e `InicioRestaurante.test.tsx`
  (`src/pruebas/setup.ts` suple `showModal`/`close` en jsdom); Playwright en `e2e/menuLateral.spec.ts`, con `e2e/navegacion.ts`
  (`abrirMenu`, `abrirSeccion`) para navegar en las demás suites.
