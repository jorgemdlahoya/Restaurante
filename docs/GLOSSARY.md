# Glosario

## Rol

Perfil de permisos de un usuario del sistema (los cinco roles de la constitución). Valores:
`AdministradorPlataforma`, `AdministradorGeneral`, `AdministradorSucursal`, `Cajero` y `Cocinero`.
En la API, el JWT y la base de datos se serializa en snake_case (`administrador_plataforma`,
`administrador_general`, `administrador_sucursal`, `cajero`, `cocinero`); la coincidencia es exacta.
`POST /api/r/{slug}/usuarios` y `PUT /api/r/{slug}/usuarios/{id}` aceptan todos salvo `administrador_plataforma`
(reglas compartidas en `ReglasRolYSucursales`).

## LoginPeticion

Cuerpo de los dos logins, `POST /api/r/{slug}/auth/login` (usuarios de ese restaurante) y
`POST /api/plataforma/auth/login` (sólo administradores de plataforma): `{ nombreUsuario, contrasena }`.
Ambos son anónimos. Los campos vacíos o ausentes dan 400 (validador); credenciales incorrectas, usuario
desactivado o usuario de otro restaurante (o de restaurante en el login de plataforma) dan 401 con el mismo
mensaje. En el login por restaurante, un `slug` inexistente o de un restaurante inactivo da 404
`Restaurante no disponible`; el `slug` no distingue mayúsculas.

## LoginRespuestaDto

Respuesta 200 de los dos logins: `{ token, expiraEn, nombreUsuario, rol }`. `token` es el
JWT (HS256), `expiraEn` su instante de expiración y `rol` va en minúsculas.

## restaurant_id (claim)

Claim del JWT (`EmisorTokensJwt.ClaimRestaurante`) con el id del restaurante del usuario. Sólo se emite si
el usuario tiene restaurante; los tokens de `administrador_plataforma` no lo llevan. Fuera de
`/api/plataforma/…` fija el contexto de restaurante de la petición: si el restaurante no existe o está
inactivo, 401 `No autenticado` / `El restaurante no está activo.` (con `WWW-Authenticate: Bearer`; el token
vuelve a valer al reactivarlo); en `/api/r/{slug}/…` con el `slug` de otro restaurante, 404
`Restaurante no disponible`.

## Sello de sesión

`SelloSesion` (Guid) de cada usuario, que viaja en el token como claim `sello` (`EmisorTokensJwt.ClaimSello`,
formato `D`). Se renueva al desactivar al usuario, al cambiar su contraseña y al cambiar su rol o su conjunto de
sucursales (una edición sin cambios y la reactivación no lo renuevan). `MiddlewareSesionUsuario` lo compara en
toda petición autenticada, incluidas las de `/api/plataforma/…`: si el token no lo trae, el usuario no existe,
está inactivo o el sello no coincide, responde 401 `Sesión no válida` / `Vuelve a iniciar sesión.` con
`WWW-Authenticate: Bearer`. Así se cortan al instante los tokens emitidos antes del cambio (004/RF-13, RF-14).

## JWT (emisor y audiencia)

Los tokens llevan `iss = restaurante-api` y `aud = restaurante-web`, y los claims `sub` (id del
usuario), `unique_name` (nombre de usuario), `role` (rol en minúsculas), `sello` (sello de sesión) y, si el
usuario tiene restaurante, `restaurant_id`. Se validan firma
(HS256 con `JWT_SIGNING_KEY`), emisor, audiencia y expiración, sin tolerancia de reloj
(`ClockSkew = 0`).

## UsuarioDto

Representación pública de un usuario en la API: `{ id, nombreUsuario, rol, activo, sucursales, gestionable }`.
`sucursales` son sus `SucursalAsignadaDto` ordenadas por nombre (activas o no); `gestionable` indica si quien
consulta puede modificarlo (`AlcanceGestionUsuarios.PuedeGestionar`). Nunca incluye
la contraseña ni su hash. Es la respuesta de `GET /api/r/{slug}/usuarios` (lista, sólo los del
restaurante; el administrador de sucursal sólo ve a quien tiene su sucursal, sin administradores generales),
`POST /api/r/{slug}/usuarios` (201, `Location: /api/r/{slug}/usuarios/{id}`),
`PUT /api/r/{slug}/usuarios/{id}/estado` y `PUT /api/r/{slug}/usuarios/{id}`. Un usuario de otro
restaurante da 404. Los endpoints de usuarios admiten `administrador_general` y `administrador_sucursal`;
cajero y cocinero reciben 403 (004/RF-11).

## SucursalAsignadaDto

Sucursal asignada a un usuario: `{ slug, nombre, activa }` (004/RF-01, RF-03).

## ResolutorActor

Servicio scoped de Application que construye el `ActorUsuarios` de la petición desde `IUsuarioActual` (datos de
base de datos) y la sucursal propia del administrador de sucursal (con su `Activa`, de `ISucursalRepository`);
lanza `ProhibidoException` (403 `Acceso denegado`) si el actor no puede operar. También resuelve slugs de sucursal
dentro del restaurante (400 en `sucursales` si alguno no existe; para el administrador de sucursal, 403 ante
cualquier slug que no sea el suyo, exista o no) y proyecta `UsuarioDto`.

## CrearUsuarioPeticion

Cuerpo de `POST /api/r/{slug}/usuarios`: `{ nombreUsuario, contrasena, rol, sucursales }`. El rol va en
minúsculas; `sucursales` son slugs (ausente = ninguna) con la cardinalidad de 004/RF-02: `administrador_general`
ninguna, `administrador_sucursal` exactamente una, `cajero` y `cocinero` al menos una, sin repetir (error 400 en
`sucursales`). El nombre es único sólo dentro del restaurante. Orden de errores: 400 (validador) → 403 si el
administrador de sucursal tiene su sucursal desactivada (004/RF-26) → 403 slug ajeno (administrador de sucursal,
exista o no) / 400 slug inexistente (administrador general) → 403 si no puede asignar ese rol y sucursales → 409
nombre.

## CambiarEstadoPeticion

Cuerpo de `PUT /api/r/{slug}/usuarios/{id}/estado`: `{ activo }` (booleano). Orden de errores: 400 (validador) →
403 si el administrador de sucursal tiene su sucursal desactivada (004/RF-26) → 404 (otro restaurante) → 403 si no
puede gestionarlo → 409 (desactivarse a sí mismo o al último administrador general activo). Desactivar renueva el sello de
sesión; reactivar no.

## CambiarContrasenaPeticion

Cuerpo de `PUT /api/r/{slug}/usuarios/{id}/contrasena` (004/RF-06): `{ contrasena }` (mínimo 8 caracteres, la misma
constante que el alta). Lo atiende `CambiarContrasenaUsuarioCommand(Id, Contrasena)` → 204. Orden de errores: 400 (validador) →
403 si el administrador de sucursal tiene su sucursal desactivada (004/RF-26) → 404 (otro restaurante) → 403 si no
puede gestionarlo. El administrador general puede cambiar la suya (su token anterior da 401 `Sesión no
válida`); el de sucursal sólo la de cajeros y cocineros exclusivos de su sucursal. Guarda sólo el hash y renueva el
sello de sesión (004/RF-13).

## EditarUsuarioPeticion

Cuerpo de `PUT /api/r/{slug}/usuarios/{id}` (004/RF-04; sustituye a `PUT /{id}/rol` de 001): `{ rol, sucursales }`,
con las mismas reglas que `CrearUsuarioPeticion` (rol en minúsculas, sucursales por slug con la cardinalidad de
004/RF-02). El nombre de usuario no se edita (un `nombreUsuario` en el cuerpo se ignora). Lo atiende
`EditarUsuarioCommand(Id, Rol, Sucursales)` → `UsuarioDto`. Orden de errores: 400 (validador) → 404 (usuario de
otro restaurante) → 403 si no puede gestionarlo (el administrador de sucursal sólo edita cajeros y cocineros
exclusivos de su sucursal) → 403 slug ajeno (administrador de sucursal, exista o no) / 400 slug inexistente
(administrador general) → 403 si no puede asignar ese rol y sucursales (el de sucursal sólo asigna cajero o cocinero
con la suya) → 409 (quitarse a sí mismo el rol de administrador general o dejar el restaurante sin administradores
generales activos). Un administrador de sucursal cuya sucursal está desactivada recibe 403 antes que todo lo demás
salvo el 400 del validador (004/RF-26). Sólo si cambian el rol o el conjunto de sucursales se
renueva el sello de sesión del usuario (004/RF-13).

## Restaurante

Entidad de dominio (`Restaurante.Domain.Restaurantes.Restaurante`) que representa un restaurante del
sistema multi-restaurante: `Id`, `Nombre`, `Slug`, `Activo`, `Paleta` y `CreadoEn`. El nombre se guarda
recortado (`Trim()`) y tiene entre 1 y 80 caracteres. Nace activo; `Desactivar()` y `Activar()` sólo
cambian el estado. `CambiarNombre` y `CambiarPaleta` no tocan el `Slug`.

## Slug

Identificador de un restaurante en direcciones (`/r/{slug}`, `/api/r/{slug}/...`). Cumple
`^[a-z0-9-]{3,40}$` y es inmutable: la entidad no ofrece ningún método para cambiarlo.

## Paleta

Registro de dominio con los cinco colores de tema de un restaurante: `Principal`, `Acento`, `Oscuro`,
`Fondo` y `Texto`. Cada color es `#RRGGBB` (hexadecimal, sin distinguir mayúsculas) o ausente (`null`,
se usa el valor por defecto). Un color con otro formato lanza `ArgumentException`. `Paleta.Vacia` no
define ningún color y `Paleta.EsColorHex(color)` valida el formato.

## Logo

Entidad `LogoRestaurante`: imagen del restaurante (una por restaurante, `RestauranteId`) con `Contenido`
(bytes), `Tipo` (tipo MIME), `ETag` y `ActualizadoEn`. `Reemplazar` sustituye contenido, tipo y ETag.

## Contexto de restaurante

Puerto `IContextoRestaurante` (`Restaurante.Application.Abstracciones`) con `Guid? RestauranteId`: el
restaurante en cuyo ámbito se atiende la petición. `null` es el ámbito de plataforma. El
`RestauranteDbContext` lo usa en un filtro global sobre `usuarios` (`RestauranteId == RestauranteActualId`):
con un restaurante sólo se ven sus usuarios; con `null`, sólo los administradores de plataforma.
`ContextoRestauranteFijo` es la implementación de valor fijo (fábrica de diseño y pruebas). En la API lo
resuelve `MiddlewareContextoRestaurante` por petición: el claim `restaurant_id` del token, si lo hay; si no,
el `slug` de `/api/r/{slug}/…`; nunca en `/api/plataforma/…`.

## Usuario por restaurante

Todo `Usuario` tiene `RestauranteId` salvo el administrador de plataforma, que no tiene ninguno:
`Usuario.Crear(restauranteId, ...)` lanza `ArgumentException` si no se cumple. El nombre de usuario es
único dentro de cada restaurante (índice `ix_usuarios_restaurante_nombre`, `NULLS NOT DISTINCT`), y la
regla del último administrador activo se cuenta por restaurante.

## PaletaDto

Paleta de un restaurante en la API: `{ principal, acento, oscuro, fondo, texto }`. Cada color es
`#RRGGBB` o ausente (`null`); el validador `ValidadorPaleta` responde `El color debe tener el formato #RRGGBB`.

## IdentidadDto

Identidad pública de un restaurante: `{ nombre, slug, paleta, logoUrl }`. Es la respuesta anónima de
`GET /api/r/{slug}/identidad`; `logoUrl` es `/api/r/{slug}/logo?v={etag}` o `null` si no hay logo.

## LogoDto

Logo de un restaurante: `{ contenido, tipo, etag }` (bytes, `image/png|jpeg|webp` y SHA-256 en hexadecimal).
Lo devuelve `ObtenerLogoQuery` y `GET /api/r/{slug}/logo` lo sirve con `ETag`, `Cache-Control: public, no-cache`
y 304 si `If-None-Match` coincide. Se sube con `PUT /api/plataforma/restaurantes/{id}/logo` (multipart, campo
`logo`, ≤ 1 MB, tipo detectado por firma con `DetectorTipoImagen`; SVG rechazado).

## RestauranteDto

Representación pública de un restaurante en la API de plataforma: `{ id, nombre, slug, activo, paleta }`.
Es la respuesta de `POST /api/plataforma/restaurantes` (201).

## CrearRestaurantePeticion

Cuerpo de `POST /api/plataforma/restaurantes` (sólo `administrador_plataforma`):
`{ nombre, slug, paleta?, administrador: { nombreUsuario, contrasena } }`. Crea el restaurante activo y
su primer `administrador_general` en una sola transacción. Nombre o slug repetidos dan 409 (el nombre se
compara recortado y distinguiendo mayúsculas, igual que el índice único de la base); los campos inválidos
dan 400 como `slug`, `nombre`, `paleta.principal` o `administrador.contrasena`.

## EditarRestaurantePeticion

Cuerpo de `PUT /api/plataforma/restaurantes/{id}` (sólo `administrador_plataforma`): `{ nombre, paleta? }`.
El nombre se recorta y no puede repetirse (409, exacto); el `slug` no se edita. Una `paleta` ausente o `null`
borra la paleta del restaurante (vuelve a los colores por defecto). Responde un `RestauranteDto`.

## Sesion (frontend)

Datos de la sesión iniciada: `{ token, expiraEn, nombreUsuario, rol, slug }` (`slug` sólo en usuarios de
restaurante). `ProveedorSesion` la guarda en memoria y en `sessionStorage` (clave `restaurante.sesion`) y la
cierra sola al llegar `expiraEn`. El token nunca se envía de forma implícita: cada llamada lo pasa a `pedirApi`.
También guarda `sucursalActiva` (slug elegido con `elegirSucursal`) y, desde 004, expone `sesionTerminada`. Al cerrar la
sesión (`cerrar` o "Sesión no válida") vacía la caché de TanStack Query, para que quien entre después en la misma
pestaña no vea las listas del usuario anterior.

## TITULO_SESION_INVALIDA / alSesionInvalida (frontend)

`TITULO_SESION_INVALIDA` (`'Sesión no válida'`, en `api/cliente.ts`) es el título del 401 con que la API rechaza un
token cuyo usuario cambió de acceso (004/RF-13, RF-14). Cuando una petición **con token** lo recibe, `pedirApi` avisa
a los manejadores suscritos con `alSesionInvalida(manejador)` (devuelve la función para cancelar la suscripción).
`ProveedorSesion` se suscribe: borra la sesión, vacía la caché de consultas y marca `sesionTerminada`.

## sesionTerminada / MENSAJE_SESION_TERMINADA (frontend)

`sesionTerminada` (en `useSesion()`) indica que la API rechazó la sesión con "Sesión no válida"; dura hasta el
siguiente `iniciar`. Mientras vale `true`, `LoginRestaurante` muestra `MENSAJE_SESION_TERMINADA`:
"Tu sesión terminó. Vuelve a iniciar sesión." (004/RF-23).

## MENSAJE_SIN_SUCURSALES (frontend)

"No tienes sucursales activas. Habla con tu administrador." (`restaurante/LoginRestaurante.tsx`): lo muestra el login
ante el 403 `Sin sucursales activas` (004/RF-24) y el inicio cuando `mi-sesion` no trae sucursales (004/RF-27).

## MENSAJE_SIN_PERMISO (frontend)

"No tienes permiso para esta acción." (`usuarios/FormularioUsuario.tsx`): texto de la gestión de usuarios ante un 403
(lista, formulario, asignación de contraseña y cambio de estado). Un 409 al cambiar el estado muestra en cambio el detalle de la API (p. ej.
"No puedes desactivar tu propio usuario").

## ROLES_GESTION_USUARIOS / NOMBRES_ROL (frontend)

`ROLES_GESTION_USUARIOS` (`usuarios/UsuariosPagina.tsx`): roles que pueden abrir `/r/{slug}/usuarios`
(`administrador_general` y `administrador_sucursal`); el resto vuelve a `/r/{slug}/inicio` (004/RF-22).
`NOMBRES_ROL` (`usuarios/api.ts`): nombre visible de cada rol de restaurante ("Administrador general",
"Administrador de sucursal", "Cajero", "Cocinero").

## seccionesRestaurante / SECCION_INICIO (frontend)

`restaurante/seccionesRestaurante.ts`: secciones del menú lateral del portal (032). `SeccionRestaurante` es
`{ nombre, ruta }`, con la ruta relativa a `/r/{slug}`; `SECCION_INICIO` es "Inicio" (`inicio`), visible para todo rol.
`seccionesVisibles(rol)` devuelve, en orden, las que ese rol puede abrir: Sucursales, Menú y Modificadores
(`administrador_general`), Agotados (`ROLES_RESTAURANTE`), Cocina (`ROLES_COCINA`), Caja (`ROLES_CAJA`), Impresoras
(`ROLES_IMPRESORAS`) y Usuarios (`ROLES_GESTION_USUARIOS`). `seccionActual(rutaRelativa)` devuelve el nombre de la
sección de la ruta, sin distinguir mayúsculas, o `null`; `rutaRelativa(pathname)` quita `/r/{slug}` y la barra final.

## LIMITE_TITULO_WHATSAPP (frontend)

`LIMITE_TITULO_WHATSAPP` (`menu/tituloWhatsApp.ts`) = 24: largo máximo del título de una categoría en WhatsApp; espejo de
`TituloWhatsApp.Limite` del dominio. `tituloWhatsApp` y `seRecorta` alimentan la tabla y `VistaPreviaWhatsApp` (005/RF-11).
`menu/mensajeError.ts` muestra "No tienes permiso para esta acción." ante todo 403 de la gestión de categorías.

## MensajesCategoria / ICategoriaRepository / ListarCategoriasValidator.TamanoMaximo

`MensajesCategoria` (Application): textos de validación y conflicto de categorías. `ICategoriaRepository` (puerto en
Application; implementado por `CategoriaRepository`): obtener, listar paginado, unicidad y persistencia.
`ListarCategoriasValidator.TamanoMaximo` = 100: tope de `tamano` en `GET /api/r/{slug}/categorias` (005/RF-04).

## claveMiSesion / mi-sesion (frontend)

`sesion/miSesion.ts`: `obtenerMiSesion(token, slug)` pide `GET /api/r/{slug}/mi-sesion` (`MiSesion`: nombre, rol y
`SucursalDeSesion[]`) y `claveMiSesion(slug)` es su clave de TanStack Query (`['mi-sesion', slug]`). Lo usan el
login y la elección de sucursal, el inicio (aviso sin sucursales), el selector del encabezado del personal y la
gestión de usuarios (las sucursales fijas del
administrador de sucursal: "Nuevo usuario" y "Editar" esperan a que lleguen).

## ErrorApi (frontend)

Excepción de `pedirApi` ante una respuesta no exitosa: lleva el `estado` HTTP, el título y el detalle del
`problem+json` y, en validaciones, `errores` por campo (claves en camelCase, p. ej. `administrador.nombreUsuario`).
`extensiones` guarda el resto del ProblemDetails (p. ej. `platillos: N` en el 409 de eliminar una categoría con platillos).

## MensajesPlatillo / IPlatilloRepository

`MensajesPlatillo` (Application): textos de conflicto y no encontrado de platillos (`Ya existe un platillo con ese
nombre`, `... con ese nombre corto`, `Platillo no encontrado`). `IPlatilloRepository` (puerto en Application; implementado
por `PlatilloRepository`): obtener, listar paginado, unicidad, contar por categoría y persistencia (006).

## EditarPlatilloCommand / CambiarEstadoPlatilloCommand

`PUT /api/r/{slug}/platillos/{id}` (`EditarPlatilloCommand(Id, CategoriaId?, Datos)`; sólo `administrador_general`;
006/RF-07): edita los datos y puede mover el platillo de categoría. Errores 400 en `categoriaId`: `La categoría es
obligatoria` (falta), `La categoría no existe` y `La categoría está inactiva` (moverse a una inactiva; quedarse en la
actual, aunque esté inactiva, es válido). `PUT /api/r/{slug}/platillos/{id}/estado` (`CambiarEstadoPlatilloCommand(Id,
Activo?)`, cuerpo `{ activo }`; sin `activo` o no booleano, 400 en `activo`; 006/RF-08) devuelve el `PlatilloDto`.

## Constantes del frontend de platillos

`MAXIMO_INGREDIENTES` (30, `menu/EditorIngredientes.tsx`): tope de ingredientes del editor, espejo del dominio.
`AVISO_CATEGORIA_INACTIVA` (`menu/PlatillosPagina.tsx`): aviso mostrado cuando la categoría abierta está inactiva.
`TAMANO_PAGINA` (20) y `json(metodo, cuerpo, token)` (`menu/api.ts`) se exportan y los reutiliza `menu/apiPlatillos.ts`.
`DialogoConfirmacion` (`componentes/`): su prop `confirmar` es opcional; sin ella el diálogo sólo ofrece "Cancelar"
(sirve de aviso).

## RutaProtegida (frontend)

Componente de ruta que exige una sesión vigente con uno de los `roles` indicados (y el `slug` de la URL en los
usuarios de restaurante); si no, redirige al login que corresponde (`/plataforma/login` o `/r/{slug}/login`).

## ProveedorTema y paleta (frontend)

`ProveedorTema` escribe la `Paleta` del restaurante en las variables CSS `--color-principal`, `--color-acento`,
`--color-oscuro`, `--color-fondo` y `--color-texto` de `:root`, rellenando con `PALETA_POR_DEFECTO` los colores
ausentes, y las restaura al desmontarse. Ningún componente usa colores literales: sólo `var(--color-*)` (RNF-02).

## Identidad (frontend)

Datos públicos del restaurante (`nombre`, `slug`, `paleta`, `logoUrl`) que `DisenoRestaurante` carga de
`GET /api/r/{slug}/identidad` para pintar el encabezado de marca y aplicar el tema; un 404 muestra
`Restaurante no disponible`.

## VistaPreviaPaleta (frontend)

Muestra en el formulario de restaurantes cómo se verá la paleta elegida, fijando las variables `--color-*` sólo
en su propio elemento (no toca el tema de la pantalla).

## FormularioRestaurante (frontend)

Formulario de plataforma para dar de alta (nombre, slug, administrador inicial, paleta y logo) o editar
(nombre, paleta y logo) un restaurante; enlaza los errores 400 del servidor a cada campo.

## Sucursal (feature 003)

Local físico de un restaurante (`Restaurante.Domain.Sucursales.Sucursal`, implementa `IEntidadDeRestaurante`).
Tiene nombre (1-80, recortado), dirección (1-200), teléfono y WhatsApp en E.164 (`+52XXXXXXXXXX`; al guardar
se quitan espacios y guiones con `TelefonoMexico.Normalizar`), `slug` inmutable (`^[a-z0-9-]{3,40}\z`),
`phone_number_id`, prefijo, zona horaria y estado activa/inactiva; nace activa. `Editar` cambia todo menos el
`slug`; `Activar`/`Desactivar` sólo cambian el estado. Los formatos inválidos lanzan `ArgumentException`.

## Prefijo (sucursal)

Una a tres letras mayúsculas (`^[A-Z]{1,3}\z`) que identifican a la sucursal (p. ej. `A`, `BC`).

## Zona horaria (sucursal)

Zona IANA en que se interpretan los horarios y cierres de la sucursal. Sólo se admiten las 12 de
`ZonasHorarias.Admitidas` (México); por defecto `America/Mexico_City`.

## phone_number_id

Identificador numérico (`^[0-9]{1,30}\z`, sólo dígitos ASCII) del número de WhatsApp Business de la sucursal; es opcional (puede ser
ausente).

## DatosSucursalDto

Datos editables de una sucursal tal como llegan por la API:
`{ nombre, direccion, telefono, whatsApp, phoneNumberId?, prefijo, zonaHoraria? }`. Una `zonaHoraria` ausente
usa `America/Mexico_City`; un `phoneNumberId` vacío se trata como ausente. `ValidadorDatosSucursal` aplica los
formatos (nombre 1-80, dirección 1-200, teléfonos `+52` y 10 dígitos ASCII, prefijo, zona admitida) y lo
reutilizan el alta y la edición.

## SucursalDto

Representación pública de una sucursal: `{ id, nombre, direccion, telefono, slug, whatsApp, phoneNumberId,
prefijo, zonaHoraria, activa }`. Es la respuesta de `POST /api/r/{slug}/sucursales` (201,
`Location: /api/r/{slug}/sucursales/{id}`; sólo `administrador_general`). Nombre, slug y prefijo son únicos
dentro del restaurante; WhatsApp y `phone_number_id`, en toda la plataforma (409 si se repiten).

## HorarioDiaDto

Horario de un día de la semana: `{ dia, cerrado, apertura?, cierre? }`, con `dia` en español (`lunes` … `domingo`)
y horas `HH:mm` de 24 h. `GET /api/r/{slug}/s/{sucursal}/horario` devuelve los siete días de lunes a domingo y
`PUT` los reemplaza con `{ dias: [...] }` (exactamente siete días distintos; en un día `cerrado` las horas se
ignoran). Un cierre anterior a la apertura es un turno nocturno (`18:00`–`02:00`); apertura y cierre iguales se
rechazan. Los errores salen en las claves `dias` y `dias[i].apertura` / `dias[i].cierre`. Sólo `administrador_general`.

## CierreTemporalDto

Cierre temporal de una sucursal: `{ id, inicio, fin, motivo? }`, con `inicio` y `fin` en la hora local de la sucursal
sin zona (`yyyy-MM-ddTHH:mm`); en BD se guardan en UTC. `GET /api/r/{slug}/s/{sucursal}/cierres` lista los vigentes y
futuros (`fin` posterior a ahora); `POST` crea uno (201; `inicio` opcional, vacío = ahora; `fin` posterior al inicio y
no pasado; `motivo` hasta 120 caracteres); `POST …/cierres/{id}/cancelar` lo cancela (200). Un cierre inexistente, de
otra sucursal, ya cancelado o ya terminado responde 404 `Cierre no encontrado`. Los errores de fecha salen en las
claves `inicio` y `fin`. Sólo `administrador_general`.

## DisponibilidadDto

Disponibilidad de una sucursal (010/RF-01): `{ categorias: [{ id, nombre, platillos: [DisponibilidadPlatilloDto] }] }`,
con `DisponibilidadPlatilloDto { id, nombre, agotado, variantes: [{ id, nombre, agotada }] }`. `GET
/api/r/{slug}/s/{sucursal}/disponibilidad` (200; `administrador_general`, `administrador_sucursal`, `cocinero` y `cajero`;
404 `Sucursal no disponible` para la sucursal que no es del personal) lleva sólo categorías activas, sus platillos activos
y sus variantes activas, mostrando todas con su marca; no hay categorías vacías ni platillos sin variantes activas. Orden:
categorías y platillos por `orden` y nombre; variantes por `precio` y nombre. `DisponibilidadPlatilloDto.Desde(platillo,
activas, agotado, variantesAgotadas)` arma el platillo y lo reutiliza el `PUT` de platillo.

**Marcar agotado (010/RF-02, RF-03, RF-04, RF-05, RF-08).** `PUT /api/r/{slug}/s/{sucursal}/disponibilidad/platillos/{platilloId}`
con `{ agotado }` responde 200 `DisponibilidadPlatilloDto` (el platillo con sus variantes activas y su `agotada`);
`PUT …/disponibilidad/variantes/{varianteId}` con `{ agotada }` responde 200 `{ id, agotada }`. Roles: `administrador_general`,
`administrador_sucursal` y `cocinero` (el `cajero` recibe 403 `Acceso denegado`). Orden de comprobación: 400 (`agotado` o
`agotada` ausente o nulo → `El estado es obligatorio`; un no booleano → `El cuerpo de la petición no es válido.`), 404 del
destino (`Platillo no encontrado` / `Variante no encontrada`, también una variante de un platillo eliminado o de otro
restaurante) y luego el cambio. Es idempotente: marcar `true` sin marca crea `PlatilloAgotado`/`VarianteAgotada` con
`MarcadoPor` (usuario actual) y `MarcadoEn` (reloj) en la sucursal de la ruta; `false` con marca la quita; cualquier otro caso
no hace nada ni guarda, de modo que un doble clic responde 200 las dos veces y deja una sola fila. Un platillo inactivo sí se
puede marcar. La marca no caduca: sigue agotado al día siguiente hasta que alguien lo marque disponible. Comandos:
`CambiarDisponibilidadPlatilloCommand(PlatilloId, bool? Agotado)` y `CambiarDisponibilidadVarianteCommand(VarianteId, bool?
Agotada)` → `DisponibilidadVarianteEstadoDto(Id, Agotada)`.

## Estado de atención / EstadoAtencionDto

Estado de atención: si una sucursal acepta pedidos en este momento, según su horario semanal, sus cierres temporales
y su zona horaria. `EstadoAtencionDto` es `{ abierta, mensaje }`: `mensaje` es `null` si está abierta; si no, `Estamos
cerrados, abrimos {hoy|mañana|día} a las HH:mm` o, sin apertura en 14 días, `Estamos cerrados por el momento`.
`GET /api/r/{slug}/s/{sucursal}/estado` es público (sin token); una sucursal inexistente o inactiva responde 404
`Sucursal no disponible`. La imagen de la API incluye `tzdata` para resolver las zonas horarias.

## EstadoAtencionDetalle / TextoEstadoDirectorio

`EstadoAtencionDetalle` es `{ Abierta, DiaApertura?, HoraApertura? }`: el resultado de
`CalculadoraEstadoAtencion.CalcularDetalle` con la próxima apertura desglosada (`hoy`, `mañana` o el día en minúsculas, y
`HH:mm`); ambos son nulos si está abierta o si no abre en 14 días. `Calcular` (003) construye su mensaje a partir de él, sin
cambiar sus textos. `TextoEstadoDirectorio.De(detalle)` da el texto del directorio público (008): `Abierto`,
`Cerrado · abre {día} a las {hora}` (punto medio U+00B7) o `Cerrado por el momento`.

## Directorio / DirectorioSucursalDto

Directorio: lista pública de las sucursales activas de un restaurante. `GET /api/r/{slug}/directorio` (sin token) responde
`[{ nombre, slug, direccion, whatsApp, abierta, estado, aceptaPedidos }]` ordenada por nombre, sin paginar y sin datos
internos (`id`, `telefono`, `prefijo`, `phoneNumberId`, `zonaHoraria`). `aceptaPedidos` (015/RF-17) es verdadero si la
sucursal está abierta o cerró hace menos de 30 minutos (`CalculadoraEstadoAtencion.AceptaPedidos`, la misma regla que el
registro del pedido web). `estado` es `Abierto`, `Cerrado · abre {día} a las {hora}` o
`Cerrado por el momento`. Un restaurante inexistente o inactivo responde 404 `Restaurante no disponible`.
`IEstadoAtencionPorSucursal` calcula el estado de cada sucursal en un ámbito aparte con su propio horario y cierres.

## IEntidadDeRestaurante / IEntidadDeSucursal

Contratos del dominio que marcan las entidades con `RestauranteId` y, además, `SucursalId`, para aplicar el
aislamiento por restaurante y por sucursal.

## MiSesionDto

Respuesta de `GET /api/r/{slug}/mi-sesion` (004/RF-16): `{ nombreUsuario, rol, sucursales }`, con `sucursales` como lista de
`SucursalDeSesionDto` `{ slug, nombre }` ordenadas por nombre en el orden que da `ISucursalRepository.ListarAsync`
(intercalación de la base de datos, el mismo que `UsuarioDto`; el handler no reordena). El nombre sale de la base de datos, no del token. El
administrador general recibe todas las sucursales activas del restaurante; el resto, las asignadas y activas. Lo
atiende `ObtenerMiSesionHandler`; cualquier rol de restaurante puede consultarlo.

## SinSucursalesActivasException

Excepción de Application que `IniciarSesionHandler` lanza (004/RF-17) cuando las credenciales son válidas, el usuario
está activo y es administrador de sucursal, cajero o cocinero con todas sus sucursales desactivadas. `FiltroExcepciones`
la convierte en 403 `Sin sucursales activas` (ProblemDetails) y no se emite token. Se evalúa después de verificar la
contraseña y `Activo`, por lo que una contraseña incorrecta sigue dando 401. El administrador general y el de
plataforma quedan fuera de la regla.

## Categoría

Agrupación del menú de un restaurante (`Restaurante.Domain.Menu.Categoria`, 005/RF-02). Tiene `Nombre` (1–60 tras
`Trim()`), `NombreCorto` opcional (≤ 24; en blanco se guarda como `null`), `Orden` (entero ≥ 1) y `Activa`
(empieza en `true`). `NombreNormalizado` y `NombreCortoNormalizado` (`Trim().ToLowerInvariant()`, "Café" ≠ "Cafe")
sirven para la unicidad. Implementa `IEntidadDeRestaurante` e `IEliminable`.

## DatosCategoriaDto

Datos editables de una categoría tal como llegan por la API: `{ nombre?, nombreCorto?, orden? }` (todo anulable para
que los faltantes los valide `ValidadorDatosCategoria`, 005/RF-02: nombre 1–60 y nombre corto ≤ 24 tras `Trim()`, orden
entero ≥ 1; claves de error `nombre`, `nombreCorto`, `orden`, sin prefijo). Lo reutilizan el alta y la edición.

## CategoriaDto

Representación pública de una categoría: `{ id, nombre, nombreCorto, orden, activa }`. Es la respuesta de
`POST /api/r/{slug}/categorias` (201, `Location: /api/r/{slug}/categorias/{id}`; sólo `administrador_general`, 403 para
otro rol). El nombre y el nombre corto son únicos en el restaurante sin distinguir mayúsculas ni espacios
(`ComprobadorUnicidadCategoria`): si se repiten, 409 `Conflicto` con `errors.nombre` y/o `errors.nombreCorto`
(`ConflictoCamposException`). También es la respuesta de `PUT /api/r/{slug}/categorias/{id}` (editar, 005/RF-05; el
conflicto excluye a la propia categoría, así que cambiar sólo mayúsculas da 200) y de
`PUT /api/r/{slug}/categorias/{id}/estado` con `{ activa }` (005/RF-06; sin `activa` o no booleano, 400 en `activa`).
Una categoría desactivada sigue en la lista y conserva su nombre reservado. Otro restaurante, inexistente o eliminada:
404 `Categoría no encontrada` (005/RF-08).

## PaginaCategoriasDto

Respuesta de `GET /api/r/{slug}/categorias?pagina=&tamano=` (005/RF-04, sólo `administrador_general`):
`{ elementos: CategoriaDto[], total, pagina, tamano }`. Lista las categorías no eliminadas (activas e inactivas) del
restaurante por `orden` y nombre. Por defecto `pagina=1`, `tamano=20`; `pagina >= 1` y `tamano` entre 1 y 100
(`ListarCategoriasValidator`); un parámetro mal formado (`?pagina=abc`) o fuera de rango da 400 con `errors.pagina` /
`errors.tamano`.

## Nombre corto y título en WhatsApp

`TituloWhatsApp.Calcular(nombre, nombreCorto)` (005/RF-11): el nombre corto si existe; si no, el nombre cuando mide
24 unidades UTF-16 o menos; si no, los primeros 23 caracteres más `…`, sin partir un par sustituto (si la unidad 23
es un sustituto alto se corta en 22). `SeRecorta` indica cuándo se avisa "Este nombre se verá recortado en WhatsApp".

## Borrado lógico (IEliminable)

Contrato `IEliminable { DateTimeOffset? EliminadaEn }`: eliminar (`Categoria.Eliminar`, 005/RF-07) sólo marca la fecha
y conserva los datos; las consultas excluyen las entidades eliminadas. Se expone como
`DELETE /api/r/{slug}/categorias/{id}` (`EliminarCategoriaCommand`): 204 sin cuerpo, sólo `administrador_general`
(403 para otro rol); la categoría sale de la lista y libera su nombre y nombre corto. Otro restaurante, inexistente o
ya eliminada (un segundo DELETE): 404 `Categoría no encontrada` (005/RF-07, RF-08, RF-09).

## Platillo

Plato del menú de un restaurante dentro de una categoría (`Restaurante.Domain.Menu.Platillo`, 006/RF-02). Tiene
`Nombre` (1–60 tras `Trim()`), `NombreCorto` (≤ 24, vacío → `null`), `Descripcion` (≤ 300, vacía → `null`), `Orden`
(≥ 1), `Ingredientes` y `Activo` (empieza en `true`). Se crea con `DatosPlatillo` y se edita con `Editar(categoriaId,
datos)`, que valida todo antes de asignar. `Eliminar` sólo marca `EliminadaEn` y conserva los datos (006/RF-09).

## Ingredientes incluidos (IngredientesPlatillo)

Lista de ingredientes de un platillo (006/RF-02): hasta 30 (`MaximoElementos`), cada uno de 1–40 caracteres
(`LongitudMaxima`) tras `Trim()`, sin repetidos según `Trim().ToLowerInvariant()`; se guardan recortados y en su orden.
`IngredientesPlatillo.Errores` devuelve los mensajes (`El ingrediente {n} está vacío`, `... no puede superar 40
caracteres`, `... está repetido`, `No puede haber más de 30 ingredientes`; `{n}` desde 1) y es la única fuente de las
reglas; `Normalizar` recorta y lanza `ArgumentException` si hay errores.

## DatosPlatilloDto

Datos editables de un platillo tal como llegan por la API: `{ nombre?, nombreCorto?, descripcion?, orden?, ingredientes? }`
(todo anulable para que los faltantes los valide `ValidadorDatosPlatillo`, 006/RF-02; claves de error `nombre`,
`nombreCorto`, `descripcion`, `orden`, `ingredientes`, sin prefijo; la clave `ingredientes` recoge los mensajes de
`IngredientesPlatillo.Errores`). `ADominio()` produce el `DatosPlatillo` del dominio. Lo reutilizan el alta y la edición.

## PlatilloDto

Representación pública de un platillo: `{ id, categoriaId, categoriaNombre, nombre, nombreCorto, descripcion, orden,
ingredientes, activo }`. Es la respuesta de `POST /api/r/{slug}/categorias/{categoriaId}/platillos` (201,
`Location: /api/r/{slug}/platillos/{id}`; sólo `administrador_general`, 403 para otro rol; 006/RF-01, RF-11). Orden de
comprobación del alta: categoría inexistente, eliminada o de otro restaurante, 404 `Categoría no encontrada`; categoría
inactiva, 400 en `categoriaId` (`La categoría está inactiva`); nombre o nombre corto repetidos entre los platillos del
restaurante (`ComprobadorUnicidadPlatillo`), 409 `Conflicto` con `errors.nombre` y/o `errors.nombreCorto` (006/RF-03,
RF-04). Un platillo puede llamarse como una categoría: la unicidad es sólo entre platillos.

## PaginaPlatillosDto

Respuesta de `GET /api/r/{slug}/categorias/{categoriaId}/platillos?pagina=&tamano=` (006/RF-05, RF-11, sólo
`administrador_general`): `{ elementos: PlatilloDto[], total, pagina, tamano }`. Lista los platillos no eliminados de la
categoría (activos e inactivos; también si la categoría está inactiva) por `orden`, nombre e id. Mismos parámetros y claves de
error que `PaginaCategoriasDto` (defecto 1 y 20; `tamano` 1–100). Categoría inexistente, eliminada o ajena: 404
`Categoría no encontrada`. El detalle `GET /api/r/{slug}/platillos/{id}` devuelve un `PlatilloDto` (006/RF-06; 404 `Platillo
no encontrado`, RF-10) y `GET /api/r/{slug}/categorias/{id}` devuelve un `CategoriaDto` (006/RF-05).
`DELETE /api/r/{slug}/platillos/{id}` elimina el platillo (borrado lógico, 204, libera sus nombres; 404 `Platillo no
encontrado`; 006/RF-09, RF-10).

## CategoriaConPlatillosException

Excepción de `Restaurante.Application.Comun.Excepciones` con `Cantidad` y `Message` `Esta categoría tiene N platillos`
(`Esta categoría tiene 1 platillo` si N = 1). La lanza `EliminarCategoriaHandler` si `IPlatilloRepository.ContarPorCategoriaAsync`
(platillos activos e inactivos no eliminados) es mayor que 0; `FiltroExcepciones` la traduce a 409 `Conflicto` con la extensión
`platillos: N` (006/RF-12). Los platillos eliminados no cuentan.

## Variante

Presentación con precio de un platillo (`Restaurante.Domain.Menu.Variante`, 007/RF-03): `PlatilloId`, `Nombre` (1–24 tras
`Trim()`; `NombreNormalizado` con `Trim().ToLowerInvariant()`), `Precio` (decimal) y `Sku` opcional (vacío → `null`; patrón
`^[A-Za-z0-9_-]{1,40}\z`; `SkuNormalizado` con `Trim().ToUpperInvariant()`). `Activa` empieza en `true`. Se crea con
`DatosVariante(Nombre, Precio, Sku)` y se edita con `Editar(datos)`, que valida todo antes de asignar y lanza
`ArgumentException`. `Eliminar` sólo marca `EliminadaEn` y conserva los datos (RF-09).

## Precio base (PrecioVariante)

Precio de una variante: de 0.00 a 99,999.99 (`Maximo`) con hasta 2 decimales (`decimal.Round(p, 2) == p`); nunca se
redondea. `PrecioVariante.Errores(decimal?)` devuelve los mensajes (`El precio es obligatorio` si es nulo, `El precio no
puede ser negativo`, `El precio no puede superar 99,999.99`, `El precio debe tener como máximo 2 decimales`) y es la única
fuente de la regla (007/RF-03).

## SKU

Código opcional de una variante (`Sku`), único por restaurante entre variantes no eliminadas comparando
`Trim().ToUpperInvariant()` (`SkuNormalizado`); `abc-1` y `ABC-1` son el mismo SKU (007/RF-03).

## Variante Regular

Variante creada automáticamente con el platillo (`Variante.Regular`): `Nombre` `Regular` (`NombreRegular`), sin SKU y con
el precio base del platillo (007/RF-01).

## Variantes a la venta (VariantesALaVenta)

`VariantesALaVenta.De(categoria, platillo, variantes)` (007/RF-14): las variantes activas y no eliminadas del platillo, sólo
si la categoría y el platillo están activos y no eliminados; ordenadas por `Precio`, `Nombre` (ordinal) e `Id`.

## VarianteDto / CrearVarianteCommand

`VarianteDto(Id, PlatilloId, Nombre, Precio, Sku, Activa)` (Application; `Desde(Variante)`). `DatosVarianteDto(Nombre?,
Precio?, Sku?)` son los datos tal como llegan (todo anulable; `ADominio()` produce `DatosVariante`) y
`ValidadorDatosVariante` valida su formato con claves planas `nombre`, `precio` (vía `PrecioVariante.Errores`) y `sku`
(`Variante.PatronSku`). `ComprobadorUnicidadVariante.ComprobarAsync(platilloId, nombre, sku, excluirId)` lanza una sola
`ConflictoCamposException` con `nombre` (único por platillo) y/o `sku` (único por restaurante). `POST
/api/r/{slug}/platillos/{platilloId}/variantes` (`CrearVarianteCommand(PlatilloId, Datos)`, cuerpo `{ nombre, precio, sku }`;
sólo `administrador_general`; el precio debe ser número JSON, un texto da 400 en `precio`) responde 201 con `Location:
/api/r/{slug}/variantes/{id}` y el `VarianteDto`; 404 `Platillo no encontrado` (007/RF-02, RF-03, RF-04, RF-06, RF-12).

## ListarVariantesQuery / EditarVarianteCommand / CambiarEstadoVarianteCommand

`ListarVariantesQuery(PlatilloId)` → `GET /api/r/{slug}/platillos/{platilloId}/variantes`: lista sin paginar de las
variantes no eliminadas del platillo, activas e inactivas, ordenadas por `precio`, `nombre` e `id`; 404 `Platillo no
encontrado` si el platillo no existe, está eliminado o es de otro restaurante (007/RF-05, RF-06). `EditarVarianteCommand(Id,
Datos)` → `PUT /api/r/{slug}/variantes/{id}` con el cuerpo del alta (`EditarVariantePeticion`): orden 400, 404 `Variante no
encontrada` (también si su platillo ya no está disponible), 409 comparando contra las demás variantes (excluye la propia, así
que cambiar sólo mayúsculas no choca) (007/RF-07, RF-11). `CambiarEstadoVarianteCommand(Id, Activa?)` → `PUT
/api/r/{slug}/variantes/{id}/estado` con `{ activa }`; sin `activa` da 400 `El estado es obligatorio` en `activa`; una
inactiva sigue en la lista y conserva nombre y SKU reservados, y desactivar la única activa se permite (007/RF-08).

## EliminarVarianteCommand / UnicaVarianteException

`EliminarVarianteCommand(Id)` → `DELETE /api/r/{slug}/variantes/{id}` (sólo `administrador_general`): borrado lógico, 204 sin
cuerpo; la variante sale de la lista y libera su nombre y SKU (007/RF-09). Si `IVarianteRepository.ContarPorPlatilloAsync` es 1
(activas e inactivas no eliminadas) lanza `UnicaVarianteException` (`Restaurante.Application.Comun.Excepciones`, mensaje
`No se puede eliminar la única variante del platillo`); `FiltroExcepciones` la traduce a 409 `Conflicto` sin `errors` ni
extensiones (007/RF-10). 404 `Variante no encontrada` si no existe, ya está eliminada, es de otro restaurante o su platillo no
está disponible (007/RF-11). `EliminarPlatilloHandler` también marca cada variante del platillo con la misma fecha y guarda una
sola vez (mismo `DbContext`), así que sus SKU y nombres quedan libres (007/RF-13).

## CrearPlatilloCommand (precio y variante Regular)

`CrearPlatilloCommand(CategoriaId, Datos, Precio?)` → `POST /api/r/{slug}/categorias/{id}/platillos` (007/RF-01). El cuerpo suma
`precio` (número JSON estricto: `"45"` entre comillas da 400 en `precio` con `El cuerpo de la petición no es válido.`).
`CrearPlatilloValidator` añade la clave `precio` traduciendo `PrecioVariante.Errores` (obligatorio, no negativo, máximo 99,999.99,
2 decimales). El orden de errores no cambia (400 → 404 categoría → 400 categoría inactiva → 409) y, si todo pasa, el handler agrega
el platillo y `Variante.Regular(...)` con ese precio mediante `IVarianteRepository.Agregar` y guarda una sola vez (mismo
`DbContext`). La respuesta (`PlatilloDto`) no cambia.

## Grupo de modificadores

Conjunto reutilizable de opciones con una regla de selección (`Restaurante.Domain.Menu.GrupoModificadores`, 009/RF-02, RF-04):
`Nombre` (1–24 tras `Trim()`; `NombreNormalizado` con `Trim().ToLowerInvariant()`), `Minimo`, `Maximo` y `Activo` (empieza en
`true`). Se crea con `DatosGrupoModificadores(Nombre, Minimo, Maximo)` y se edita con `Editar(datos)`, que valida todo antes de
asignar y lanza `ArgumentException`. `Eliminar` sólo marca `EliminadaEn` (columna `eliminada_en`, como `Platillo`, porque
`IEliminable` lo exige) y conserva los datos (RF-07).

## Regla de selección (ReglaSeleccion)

Única fuente de la regla del grupo para el dominio y el validador. `ReglaSeleccion.Errores(int? minimo, int? maximo)` devuelve los
mensajes por campo (`minimo`, `maximo`): `El mínimo es obligatorio`, `El mínimo debe estar entre 0 y 10`, `El máximo es
obligatorio`, `El máximo debe estar entre 1 y 10`; `El mínimo no puede ser mayor que el máximo` (en `minimo`) sólo si los dos
están en rango. `Tope` es 10.

## Mínimo y máximo

Cuántas opciones del grupo se eligen: `minimo` entero de 0 a 10 y `maximo` entero de 1 a 10, con `minimo <= maximo`.

## Obligatorio u opcional

`GrupoModificadores.EsObligatorio` es `Minimo > 0`; con `Minimo == 0` el grupo es opcional (009/RF-04).

## Vínculo de grupo (GrupoPlatillo / GrupoVariante)

Unión entre un grupo y todo un platillo (`GrupoPlatillo`) o una variante concreta (`GrupoVariante`), ambas
`IEntidadDeRestaurante`: `RestauranteId`, `GrupoId`, `PlatilloId` o `VarianteId` y `VinculadoEn`. Se crean con
`Crear(restauranteId, grupoId, destinoId, vinculadoEn)` (009/RF-10).

## GrupoModificadoresDto / CrearGrupoCommand

`GrupoModificadoresDto(Id, Nombre, Minimo, Maximo, EsObligatorio, Activo, PlatillosQueLoUsan)` (Application; `Desde(GrupoConUso)`).
`DatosGrupoDto(Nombre?, Minimo?, Maximo?)` son los datos tal como llegan (todo anulable; `ADominio()` produce
`DatosGrupoModificadores`) y `ValidadorDatosGrupo` valida su formato con claves planas `nombre`, `minimo` y `maximo` (la regla viene de
`ReglaSeleccion.Errores`; el 400 trae a la vez todos los campos con error). `POST /api/r/{slug}/grupos-modificadores`
(`CrearGrupoCommand(Datos)`, cuerpo `{ nombre, minimo, maximo }`, sólo `administrador_general`; `minimo` y `maximo` deben ser números
JSON enteros: `1.5` o `"2"` dan 400 en su campo) responde 201 con `Location: /api/r/{slug}/grupos-modificadores/{id}` y el
`GrupoModificadoresDto` (nace activo, con `platillosQueLoUsan` 0); primero se valida (400) y después la unicidad del nombre (409
`nombre: ["Ya existe un grupo con ese nombre"]`). `GET` del mismo recurso (`ListarGruposQuery`) devuelve 200 con el catálogo sin
paginar (activos e inactivos, no eliminados) ordenado por `nombre` e `id` (009/RF-01, RF-02, RF-03, RF-04, RF-18).

## EditarGrupoCommand / CambiarEstadoGrupoCommand / EliminarGrupoCommand

`PUT /api/r/{slug}/grupos-modificadores/{id}` (`EditarGrupoCommand(Id, Datos)`, mismo cuerpo que el alta) responde 200 con el
`GrupoModificadoresDto` y su `platillosQueLoUsan`; el orden es validación (400), 404 `Grupo no encontrado` y 409 de nombre
(`ComprobadorUnicidadGrupo`, compartido con el alta; el propio grupo no cuenta como repetido). `PUT .../{id}/estado`
(`CambiarEstadoGrupoCommand(Id, Activo?)`, cuerpo `{ activo }`, 400 `El estado es obligatorio` si falta) activa o desactiva sin
tocar los vínculos. `DELETE .../{id}` (`EliminarGrupoCommand(Id)`) hace borrado lógico (204, libera el nombre); primero el 404 y,
si `TieneVinculosAsync`, 409 `El grupo está en uso: desvincúlalo primero o desactívalo`. `GrupoDelContexto.ObtenerAsync` resuelve
el grupo vigente del restaurante o lanza `NoEncontradoException` (009/RF-05, RF-06, RF-07, RF-08, RF-09).

## platillosQueLoUsan

Número de platillos distintos, no eliminados, que usan un grupo, ya sea vinculado al platillo o a una de sus variantes no
eliminadas. Un platillo vinculado por varias rutas cuenta una sola vez (`GrupoConUso.PlatillosQueLoUsan`, 009/RF-04).

## opcionesActivas y completo

`opcionesActivas` es el número de opciones activas y no eliminadas de un grupo (`GrupoConUso.OpcionesActivas`) y `completo` es
`GrupoCompleto.Es(grupo, opcionesActivas)`. Ambos salen en todas las respuestas de `GrupoModificadoresDto`: catálogo, crear,
editar, cambiar estado y los grupos de un platillo o de una variante. Las listas lo calculan en la misma consulta con una
subconsulta de conteo; las respuestas de un solo grupo usan `ContarOpcionesActivasAsync` (011/RF-13).

## Vincular y desvincular grupos (VincularGrupoAPlatilloCommand y afines)

`ModificadoresMenuController` (`[Route("api/r/{slug}")]`, sólo `administrador_general`) expone `POST platillos/{platilloId}/grupos-modificadores`
(`VincularGrupoAPlatilloCommand(PlatilloId, GrupoId?)`) y `POST variantes/{varianteId}/grupos-modificadores`
(`VincularGrupoAVarianteCommand(VarianteId, GrupoId?)`), con cuerpo `VinculoPeticion { grupoId }`, que responden 201 sin cuerpo, y
sus `DELETE .../grupos-modificadores/{grupoId}` (`DesvincularGrupoDePlatilloCommand` y `DesvincularGrupoDeVarianteCommand`), que
responden 204 (009/RF-10 a RF-14). Orden al vincular: 400 `El grupo es obligatorio` (`grupoId` ausente o `Guid.Empty`,
`VinculoPeticionValidator`), 404 del platillo o de la variante (de un platillo no eliminado), 404 `Grupo no encontrado` (un grupo
inactivo es válido), 409 `El grupo ya está vinculado`, y sólo en variante 409 `El grupo ya aplica a todo el platillo`. Al vincular
a un platillo se quitan los `GrupoVariante` del mismo grupo en sus variantes no eliminadas, en un solo guardado. Al desvincular:
404 del destino y después 404 `Vínculo no encontrado`.

## Grupos efectivos de un platillo y de una variante (GruposDePlatilloDto)

`GET api/r/{slug}/platillos/{platilloId}/grupos-modificadores` (`ObtenerGruposDePlatilloQuery`) responde 200 con
`GruposDePlatilloDto { platillo: GrupoModificadoresDto[], variantes: [{ varianteId, nombre, grupos }] }`: los grupos de todo el
platillo y los de cada variante no eliminada, en el orden de 007/RF-05; una variante sin grupos trae `grupos: []`
(009/RF-16). `GET api/r/{slug}/variantes/{varianteId}/grupos-modificadores` (`ObtenerGruposDeVarianteQuery`) responde 200 con la
lista de grupos efectivos de la variante: primero los de su platillo y después los propios, por fecha de vínculo y grupo; el
grupo de otra variante no aparece (009/RF-17). 404 `Platillo no encontrado` o `Variante no encontrada` (también de otro
restaurante). Cada consulta usa un número fijo de lecturas, nunca una por grupo (RNF-02). Al eliminar un platillo, sus vínculos
y los de sus variantes se quitan en el mismo guardado; al eliminar una variante, los suyos (después de la comprobación de la
única variante) (009/RF-15).

## Agotado, marca de agotado y variantes ofrecidas (PlatilloAgotado, VarianteAgotada, VariantesOfrecidas)

**Agotado**: un platillo o una variante que no se puede vender hoy en una sucursal concreta; en otra sucursal sigue disponible
(010). **Marca de agotado**: `PlatilloAgotado(RestauranteId, SucursalId, PlatilloId, MarcadoEn, MarcadoPor)` (010/RF-02) y
`VarianteAgotada(RestauranteId, SucursalId, VarianteId, MarcadoEn, MarcadoPor)` (010/RF-03), ambas `IEntidadDeSucursal` con
`Crear(restauranteId, sucursalId, destinoId, marcadoPor, marcadoEn)`; la ausencia de la marca significa disponible.
**Variantes ofrecidas**: `VariantesOfrecidas.De(categoria, platillo, variantes, platilloAgotado, variantesAgotadas)` (010/RF-06):
las de `VariantesALaVenta.De` sin las agotadas, y ninguna si el platillo está agotado; conserva el orden por precio.

## Opción de modificador (OpcionModificador, DatosOpcionModificador)

Opción elegible de un grupo de modificadores (`Restaurante.Domain.Menu.OpcionModificador`, 011/RF-02): `GrupoId`, `Nombre`
(1–24 tras `Trim()`; `NombreNormalizado` con `Trim().ToLowerInvariant()`), `PrecioExtra` (decimal), `Orden` (entero ≥ 1) y
`Activa` (empieza en `true`). Se crea con `DatosOpcionModificador(Nombre, PrecioExtra, Orden)` y se edita con `Editar(datos)`,
que valida todo antes de asignar y lanza `ArgumentException`. `Eliminar` sólo marca `EliminadaEn` y conserva los datos (RF-08).

## Costo extra (PrecioExtra)

Importe que una opción suma al precio: de 0.00 a 99,999.99 (`Maximo`, el de `PrecioVariante`) con hasta 2 decimales; nunca se
redondea. `PrecioExtra.Errores(decimal?)` devuelve los mensajes (`El costo extra es obligatorio` si es nulo, `El costo extra no
puede ser negativo`, `El costo extra no puede superar 99,999.99`, `El costo extra debe tener como máximo 2 decimales`) y es la
única fuente de la regla (011/RF-02).

## Grupo completo o incompleto (GrupoCompleto)

Un grupo está **completo** si tiene al menos máx(mínimo, 1) opciones activas; si no, está **incompleto** y no se muestra a los
clientes. `GrupoCompleto.Es(grupo, opcionesActivas)` es la única fuente de la regla (011/RF-12).

## OpcionDto / CrearOpcionCommand / ListarOpcionesQuery / EditarOpcionCommand / CambiarEstadoOpcionCommand / EliminarOpcionCommand

`OpcionDto(Id, GrupoId, Nombre, PrecioExtra, Orden, Activa)` (Application; `Desde(OpcionModificador)`). `DatosOpcionDto(Nombre?,
PrecioExtra?, Orden?)` son los datos tal como llegan (todo anulable; `ADominio()` produce `DatosOpcionModificador`) y
`ValidadorDatosOpcion` valida su formato con claves planas `nombre`, `precioExtra` y `orden` (el costo sale de `PrecioExtra.Errores`).
`POST /api/r/{slug}/grupos-modificadores/{grupoId}/opciones` (`CrearOpcionCommand(GrupoId, Datos)`, cuerpo `{ nombre, precioExtra,
orden }`, sólo `administrador_general`; `precioExtra` y `orden` deben ser números JSON: `"10"` da 400 en su campo con `El cuerpo de la
petición no es válido.`, `1.005` da 400 de decimales) responde 201 con `Location: /api/r/{slug}/opciones/{id}` y el `OpcionDto` (nace
activa); el orden es validación (400), 404 `Grupo no encontrado` (`GrupoDelContexto`) y 409 `nombre: ["Ya existe una opción con ese
nombre en este grupo"]` (`ComprobadorUnicidadOpcion`, único por grupo entre las no eliminadas). `GET` del mismo recurso
(`ListarOpcionesQuery(GrupoId)`) devuelve 200 sin paginar, activas e inactivas, por `orden`, `nombre` e `id` (011/RF-01..RF-05, RF-11).

`OpcionDelContexto.ObtenerAsync` resuelve la opción a modificar: la no eliminada del restaurante cuyo grupo tampoco está eliminado; si no,
404 `Opción no encontrada` (011/RF-09). `PUT /api/r/{slug}/opciones/{id}` (`EditarOpcionCommand(Id, Datos)`, mismo cuerpo y formatos que el
alta) responde 200 con el `OpcionDto`: 400 → 404 → 409 `nombre`, y la propia opción no cuenta como repetida (011/RF-06). `PUT
/api/r/{slug}/opciones/{id}/estado` (`CambiarEstadoOpcionCommand(Id, bool? Activa)`, cuerpo `{ activa }`) activa o desactiva: ausente o
`null` da 400 `El estado es obligatorio` y un texto da 400 en `activa` (011/RF-07). `DELETE /api/r/{slug}/opciones/{id}`
(`EliminarOpcionCommand(Id)`) responde 204 (borrado lógico) y libera el nombre en el grupo (011/RF-08). `EliminarGrupoHandler` marca además
como eliminadas, con la misma fecha y en el mismo guardado, las opciones del grupo (011/RF-10); todos exigen `administrador_general`
(011/RF-11).

## TipoPlatilloPublico

Regla de dominio (`Restaurante.Domain.Menu.TipoPlatilloPublico`) que decide cómo se presenta un platillo en el menú
público (012/RF-02, RF-03) a partir de sus variantes ofrecidas (`VariantesOfrecidas`) y de si tiene grupos visibles.
`TipoPlatilloPublico.De(variantesOfrecidas, hayGruposVisibles)` devuelve `null` sin variantes ofrecidas (el platillo no se ofrece),
`Simple(VarianteId, Precio)` con una sola variante y sin grupos visibles, y `Configurable(PrecioDesde)` en cualquier otro caso.

- **Platillo simple**: una sola variante ofrecida y ningún grupo visible; se puede pedir tal cual con su precio.
- **Platillo configurable**: varias variantes ofrecidas o algún grupo visible; todavía no se pide en línea.
- **Precio desde**: el menor precio entre las variantes ofrecidas de un platillo configurable.

## MenuPublicoDto

Respuesta de `GET /api/r/{slug}/s/{sucursal}/menu` (`MenuPublicoController`, `[EndpointAnonimo]`, sin token; 012/RF-01 a RF-05):
`MenuPublicoDto(Categorias)` con `MenuPublicoCategoriaDto(Id, Nombre, Platillos)` y `MenuPublicoPlatilloDto(Id, Nombre, Descripcion, Tipo,
VarianteId, Precio, PrecioDesde)`. `Tipo` es `simple` (con `VarianteId` y `Precio`) o `configurable` (con `PrecioDesde`). `ObtenerMenuPublicoHandler`
hace seis lecturas fijas (sucursal activa, menú a la venta, platillos agotados, variantes agotadas, vínculos de grupos activos y opciones activas de
los grupos visibles), ordena por `Orden`, `NombreNormalizado` (ordinal) e `Id`, omite lo agotado en la sucursal y las categorías vacías, y sólo
cuenta un grupo visible si está vinculado al platillo o a una de sus variantes ofrecidas. Desde la 013 (RF-01 a RF-03) los platillos
`configurable` añaden `Ingredientes` (`string[]`), `Grupos` (`MenuPublicoGrupoDto(Id, Nombre, Minimo, Maximo, EsObligatorio, Opciones)` con
`MenuPublicoOpcionDto(Id, Nombre, PrecioExtra)`, por nombre ordinal e id; opciones por `Orden`, nombre ordinal e id, sólo activas) y `Variantes`
(`MenuPublicoVarianteDto(Id, Nombre, Precio, Grupos)`, las ofrecidas); un grupo vinculado al platillo no se repite en sus variantes. En los
`simple` esos tres campos son `null`. No expone `orden`, `sku`, `agotado`, `activa` ni `activo`. Restaurante o sucursal inexistentes o
inactivos dan 404 (`Restaurante no disponible` / `Sucursal no disponible`).

## Aviso de privacidad (AvisoPrivacidad, ResponsableAviso, SeccionAviso, ValidadorAvisoPrivacidad)

Aviso de privacidad de un restaurante, leído de un archivo JSON con el formato de P-44 (014/RF-02): `version`, `fechaActualizacion`
(`AAAA-MM-DD`), `titulo`, `responsable` (`razonSocial`, `domicilio` y `correoContacto` obligatorios; `nombreComercial` y `telefonoContacto`
opcionales), `secciones` (al menos una, con título y al menos un párrafo con texto), `textoConsentimiento` y `textoBienvenidaWhatsApp`.
Los registros del dominio (`Restaurante.Domain.Privacidad`) tienen campos anulables porque el archivo puede venir incompleto;
`ValidadorAvisoPrivacidad.Errores(aviso)` es la única fuente de las reglas y devuelve mensajes `"campo: motivo"` (vacío si es válido; un
aviso `null` da `aviso: es obligatorio`). Los obligatorios deben tener texto no vacío tras `Trim`.

## Versión del aviso (AvisoPrivacidad.Version)

Texto libre (p. ej. `1.0`) que identifica la edición vigente del aviso de privacidad de un restaurante. La 015 la registrará junto con el
consentimiento del pedido. Es obligatoria y va junto a `fechaActualizacion`, que indica cuándo se actualizó el aviso.

## AvisoPrivacidadDto / ObtenerAvisoPrivacidadQuery

Aviso de privacidad vigente de un restaurante, tal como lo publica la API (014/RF-05). `GET /api/r/{slug}/aviso-privacidad` (sin token)
devuelve `{ version, fechaActualizacion, titulo, responsable { razonSocial, nombreComercial, domicilio, correoContacto, telefonoContacto },
secciones [{ titulo, parrafos }], textoConsentimiento, textoBienvenidaWhatsApp }`; `nombreComercial` y `telefonoContacto` vacíos o en blanco
salen `null`. Restaurante inexistente o inactivo da 404 `Restaurante no disponible`; sin aviso publicable, 404
`Aviso de privacidad no disponible` (`MensajesPrivacidad.NoDisponible`, 014/RF-06).

## Pedido web / Cliente / Teléfono E.164

Pedido web: pedido que un cliente envía desde el menú público de una sucursal (015); nace en estado `PendienteConfirmacion`.
Cliente: persona que hace el pedido, identificada por su nombre y su teléfono. `NombreCliente` (015/RF-02) recorta el nombre
y exige de 3 a 80 caracteres, empezando con una letra y sólo con letras, espacios, apóstrofo (`'` o `’`) y guion; los mensajes son
`El nombre debe tener al menos 3 caracteres`, `El nombre no puede superar 80 caracteres` y `El nombre sólo puede tener letras,
espacios, apóstrofo y guion`. Teléfono E.164: formato internacional sin separadores. `TelefonoMexico.Normalizar` (015/RF-03) quita
espacios, guiones y paréntesis y, si quedan exactamente 10 dígitos, devuelve `+52` y los dígitos (`+525512345678`); si no, `null`
(mensaje `El teléfono debe tener 10 dígitos`).

Pedido (`Pedido`, 015/RF-05): entidad de sucursal con número del día, canal, cliente, líneas y total; `Pedido.Crear` exige al menos una línea y
nombre y teléfono ya normalizados, copia nombres y precios de cada línea (`LineaPedido`, `OpcionLineaPedido`) y el total es la suma de los
subtotales. Estado: `EstadoPedido` (`PendienteConfirmacion` al nacer, luego `Confirmada`, `EnPreparacion`, `ListaParaEntrega`, `Entregada`,
`Expirada`, `Cancelada`). Canal: `CanalPedido` (`Web` o `WhatsAppBot`). Consentimiento (`Consentimiento`, 015/RF-09): constancia de que el cliente
aceptó el Aviso de Privacidad en un pedido, con teléfono E.164, versión del aviso, sucursal, canal y fecha. Margen de cierre
(`MargenCierre`, 015/RF-11): 30 minutos tras el cierre en que aún se acepta un pedido; `Acepta(abiertaAhora, abiertaHaceMargen)` es verdadero si
la sucursal está abierta ahora o lo estaba hace 30 minutos.

Registro del pedido web (015/RF-01..RF-12): `POST /api/r/{slug}/s/{sucursal}/pedidos` (sin token) con `RegistrarPedidoWebCommand` →
`RegistroPedidoResultado(PedidoRegistradoDto, Creado)`; `PedidoRegistradoDto { id, numero, estado, total, codigoEnviado, codigoPrueba? }` (016) (201 si se creó, 200 si la clave de
idempotencia ya existía). `ValidadorRegistrarPedidoWeb` valida la forma (nombre, teléfono, consentimiento, clave, líneas, cantidad 1–99, líneas
repetidas con las mismas opciones sin importar el orden); `RegistrarPedidoWebHandler` comprueba, en orden: sucursal activa (404), idempotencia,
margen de cierre (409), aviso vigente (409 `Aviso de privacidad no disponible`), `ValidadorPedido` (409) y registra número, pedido y
consentimiento en una transacción reejecutable. `PedidoCambiadoException` (`El pedido cambió`) lleva los `CambioPedido` (`quitada` o `precio`) y el
`total` de las líneas válidas; `FiltroExcepciones` la responde como 409 con las extensiones `cambios` y `total`. `ConstructorMenuOfrecido` arma el
`MenuOfrecido` con las mismas lecturas fijas del menú público: lo que ese menú no ofrece (agotados, otro restaurante) se pide como `quitada`.
`totalVisto` (el total que vio el navegador) se ignora.

Código de confirmación (016/RF-01): código de 4 dígitos (`CodigoVerificacion.Generar`, criptográfico, `0000`–`9999`) que el cliente escribe
para confirmar su pedido web; sólo se guarda su hash con sal en la `VerificacionPedido` del pedido, que vence a los 10 minutos (sin pasar de
15 desde el registro). Se envía por WhatsApp desde el número de la sucursal (`Sucursal.WhatsApp`) como aviso `AvisoWhatsApp.CodigoPedido(codigo)`, cuyo texto simulado es
`{codigo} es tu código de verificación. Este código caduca en 10 minutos.` (031). `IEnviadorWhatsApp`
(`EnviarAsync(origen, telefonoCliente, aviso, ct) → bool`, puede lanzar) es la abstracción del envío: `origen` es `OrigenWhatsApp(SucursalId, NumeroVisible, PhoneNumberId)`
(`OrigenWhatsApp.De(sucursal)`) y `aviso` es un `AvisoWhatsApp` (`CodigoPedido`, `OrdenLista(nombre, numero)` o `PedidoCancelado(numero, motivo)`, cada uno con `TextoSimulado()`;
`Application/Features/WhatsApp/Avisos/`); `EnviadorWhatsAppRegistro`
(Infrastructure) es el enviador simulado, sin `WHATSAPP_ACCESS_TOKEN` (031): deja en el log (`Information`) sólo la sucursal, el teléfono enmascarado (`•••` + 4 últimos dígitos) y la longitud del texto, nunca el texto ni el código (019, Art. 1.5), y devuelve `true`. Con `WHATSAPP_MODO_PRUEBAS` apagado y sin token el código no se puede leer en ningún sitio. `ServicioCodigoPedido`
(`Application/Features/Pedidos/Verificacion/`): `EnviarAsync(pedido, codigo, verificacion)` envía, convierte una excepción en `false`, registra
el fallo en el log sin el código, anota un `EnvioCodigo` y `VerificacionPedido.RegistrarEnvio(exito)` en un guardado aparte (un
`ConflictoConcurrenciaException` ahí se registra y se ignora); `ComprobarLimiteAsync(telefono, ahora)` aplica el límite por teléfono.
Límite por teléfono (016/RF-11): `ServicioCodigoPedido.LimiteEnvios` = 5 envíos con éxito por teléfono y restaurante en `Ventana` = 60 min; al
llegar, `DemasiadasSolicitudesException` con `MensajesVerificacion.DemasiadosCodigos` (`Demasiados códigos para este número. Inténtalo más tarde`)
→ 429 `Demasiadas solicitudes`. `codigoEnviado`: si el (último) envío del código se hizo (`!UltimoEnvioFallido` en la respuesta repetida).
Modo de pruebas (016/RF-04): `OpcionesVerificacion(ModoPruebas)`, encendido sólo con la variable `WHATSAPP_MODO_PRUEBAS=true`; con él, las
respuestas que generan un código llevan `codigoPrueba` con el código en claro (nunca la respuesta repetida); apagado, el campo se omite del JSON
(`PedidoRegistradoRespuesta` en WebApi, `JsonIgnore` `WhenWritingNull`).
Expiración del pedido (016/RF-12): `ExpirarPedidosPendientesCommand → int` (sin datos; responde cuántos expiró) y su handler, que llama a
`IPedidoRepository.ExpirarPendientesAsync(reloj.Ahora − Pedido.PlazoConfirmacion)`: pasa a `Expirada` los pedidos `Web` en `PendienteConfirmacion`
con `CreadoEn` estrictamente anterior al límite, de todos los restaurantes. Lo envía `ServicioExpiracionPedidos` (WebApi, `BackgroundService`) cada
`ServicioExpiracionPedidos.Periodo` = 60 s, con `PeriodicTimer` sobre `TimeProvider` y un ámbito de DI por vuelta; una vuelta que falla se registra
como error y el servicio sigue.

## TableroCocinaDto y TableroCajaDto

Consultas del tablero de una sucursal (017/RF-01, RF-02, RF-03, RF-10, RF-11), ambas con `zonaHoraria` (IANA de la sucursal) y `pedidos` por
`creadoEn` ascendente, de cualquier día (un pedido activo de ayer sigue en el tablero). `GET /api/r/{slug}/s/{sucursal}/tablero/cocina` →
`TableroCocinaDto(ZonaHoraria, Pedidos: PedidoCocinaDto(Id, Numero, Canal, Estado, CreadoEn, Lineas: LineaCocinaDto(Cantidad, NombrePlatillo,
NombreVariante, Opciones: OpcionCocinaDto(NombreGrupo, NombreOpcion))))` con los pedidos `Confirmada` y `EnPreparacion`, sin cliente ni importes
(`administrador_general`, `administrador_sucursal`, `cocinero`; el cajero recibe 403). `GET …/tablero/caja` → `TableroCajaDto(ZonaHoraria, Pedidos:
PedidoCajaDto(Id, Numero, Canal, Estado, CreadoEn, NombreCliente, TelefonoCliente, Total, Pagado, PagadoEn, AvisoListaFallido))` con `Confirmada`, `EnPreparacion` y
`ListaParaEntrega`, sin líneas (`administrador_general`, `administrador_sucursal`, `cajero`; el cocinero recibe 403). `Canal` y `Estado` salen
como nombre del enum. Sin token 401; sucursal no asignada, inactiva o de otro restaurante 404 `Sucursal no disponible`. Query/handler:
`ObtenerTableroCocinaQuery`/`ObtenerTableroCocinaHandler` y `ObtenerTableroCajaQuery`/`ObtenerTableroCajaHandler` (`Application/Features/Tablero/`),
sobre `IPedidoRepository.ListarActivosAsync` y `ObtenerZonaHorariaSucursalAsync`; `TableroController` (acciones de pago y estado en T-05).

## TableroHub y PedidoCambio

Avisos en tiempo real de los tableros (017/RF-18, RF-19, RF-20, RNF-02, RNF-03). `TableroHub` (SignalR, WebApi) se publica en
`/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`; sólo admite `administrador_general`, `administrador_sucursal`, `cocinero` y `cajero` (sin token
401, administrador de plataforma 404 del middleware de restaurante y no se une, sucursal no asignada o de otro restaurante 404 `Sucursal no disponible`) y une cada conexión al grupo
`"{restauranteId}:{sucursalId}"` de su sucursal; no tiene métodos para el cliente. `PedidoCambio` es el único evento al cliente: `{ pedidoId, tipo }`
con `tipo` `"nuevo"` (pedido confirmado, entra al tablero) o `"actualizado"` (cambió estado o pago); no lleva datos del pedido, el tablero recarga su
lista por HTTP. Lo envía `INotificadorTablero.PedidoCambioAsync(restauranteId, sucursalId, pedidoId, TipoCambioTablero, ct)` (Application;
`TipoCambioTablero { Nuevo, Actualizado }`), implementado por `NotificadorTableroSignalR`, que nunca lanza: registra el fallo con el id del pedido y
la operación ya guardada responde igual. El token JWT puede ir en `?access_token=` sólo en la ruta del hub (el WebSocket del navegador no admite
cabeceras). `SucursalFijada` (WebApi): restaurante y sucursal validados por `MiddlewareContextoSucursal`, en `HttpContext.Items` para el hub.

## Cancelación / Motivo de cancelación (CancelarEnCaja, CancelarPorCliente, MotivoCancelacion)

Cancelación (018): paso de un pedido a `Cancelada`, que guarda la fecha y hora (`CanceladoEn`), quién canceló (`CanceladoPorUsuarioId`, nulo
si fue el cliente) y el motivo (`MotivoCancelacion`); conserva `Pagado`, así que un pedido cobrado y cancelado indica a Caja que devuelva el
dinero. Caja (administradores y cajero) cancela un pedido `Confirmada` o `EnPreparacion` con
`POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/cancelacion` (`CancelarPedidoCajaCommand` → `CancelacionPedidoDto(Id, Estado, Pagado,
AvisoEnviado)`) y el cliente recibe por WhatsApp `Tu pedido #{numero} fue cancelado. Motivo: {motivo}.` (`AvisoEnviado` falso si el envío falló;
la cancelación no se deshace). En cualquier otro estado responde 400 `El pedido no se puede pasar de {estado} a Cancelada`. El cliente cancela
su pedido `PendienteConfirmacion` vigente, sin sesión, con `POST /api/r/{slug}/s/{sucursal}/pedidos/{id}/cancelacion`
(`CancelarPedidoClienteCommand` → el mismo `PedidoPublicoDto` de la consulta); sin WhatsApp ni aviso a los tableros; si ya no está pendiente,
409 `Este pedido ya no se puede cancelar` (`MensajesVerificacion.NoSePuedeCancelar`) o `Tu pedido expiró. Vuelve a hacerlo`. Si la expiración automática lo marca mientras se cancela, el
token de concurrencia `xmin` hace perder a la cancelación (409) y el pedido queda `Expirada`, nunca mezclado (RNF-05).

Motivo de cancelación: texto que se guarda en el pedido y se escribe en el WhatsApp. Caja elige un `MotivoCancelacion` (enum de Application) y
lo envía como su nombre exacto en `motivo`: `IngredienteAgotado` → `Se agotó un ingrediente`, `PedidoCliente` → `El cliente lo pidió`,
`Duplicado` → `Pedido duplicado`, `SucursalNoAtiende` → `La sucursal no puede atenderlo`, `Otro` → el `detalle` recortado (1 a 200
caracteres, `Pedido.MaxMotivoCancelacion`). `TextosMotivoCancelacion` da el texto y el mensaje. Un motivo ausente o desconocido lo rechaza el
validador con 400 (error en `motivo`). El cliente siempre guarda `Cancelado por el cliente` (`Pedido.MotivoCanceladoPorCliente`). Ningún log ni
aviso en tiempo real lleva el motivo (sólo el id del pedido).

## Aviso de orden lista / Aviso de lista fallido (MensajeLista, AccionTablero.MarcarAsync)

Aviso de orden lista (020): cuando Cocina marca un pedido como lista (`POST …/tablero/pedidos/{id}/lista`), el sistema escribe al cliente por
WhatsApp desde el número de la sucursal `¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a recogerla.` (`MensajeLista.Texto(nombre,
numero)`, `Application/Features/Tablero/Acciones`). Se envía sólo si el pedido cambió de estado: marcar Lista dos veces seguidas manda un solo
mensaje. La respuesta a Cocina es siempre la de 017, también si el envío falla.

Aviso de lista fallido: marca `Pedido.AvisoListaFallido` (columna `aviso_lista_fallido`, falso por defecto y en pedidos anteriores a la migración)
que se enciende cuando el envío devuelve `false`, lanza o no se encuentra la sucursal del pedido. `AccionTablero.MarcarAsync(id, marca)` guarda esa marca sin el token de la petición, con un
reintento y aviso `actualizado` a los tableros, y nunca lanza: un fallo al guardar se registra sólo con el id del pedido. `GET …/tablero/caja` lo
expone como `avisoListaFallido` en cada `PedidoCajaDto`; Caja muestra `⚠ No se pudo avisar por WhatsApp — vocear al cliente` únicamente en pedidos
`ListaParaEntrega` con la marca. Ningún log lleva nombre, teléfono, texto ni la excepción del enviador (Art. 1.5).

## Impresora / Estación / Código de vinculación (DispositivoImpresion, ImpresoraDto, ImpresoraConCodigoDto)

Impresora (021): teléfono con la app de impresión registrado en una sucursal (`DispositivoImpresion`). Tiene `nombre` (1–60, único en la sucursal sin
distinguir mayúsculas entre las activas), `ancho` de papel 58 u 80 (58 por defecto) y una o dos estaciones. Se gestiona en
`api/r/{slug}/s/{sucursal}/impresoras` (`ImpresorasController`; administrador general y de sucursal): `GET` lista (`ImpresoraDto`), `POST` crea (201 con
`Location`), `PUT /{id}` edita, `POST /{id}/codigo` regenera el código y `DELETE /{id}` da de baja (204, borrado lógico `EliminadaEn`; el nombre queda
libre). Una impresora de otra sucursal u otro restaurante responde 404.

Estación: lugar donde se imprime una orden, `Mostrador` o `Cocina` (`EstacionImpresion`, banderas). `ImpresoraDto.estaciones` sale siempre en el orden
`Mostrador`, `Cocina`.

Código de vinculación: secreto de 32 bytes aleatorios en base64url sin relleno (43 caracteres) con el que el teléfono se identifica. Sólo se guarda su
huella SHA-256 en hexadecimal minúsculo (64 caracteres, `HuellaCodigo`). `ImpresoraConCodigoDto` lo devuelve en claro únicamente al crear y al regenerar
(`codigoVinculacion`); `GET` y `PUT` nunca lo incluyen. Nunca va a la base de datos ni a los logs (Art. 1.5).

## Trabajo de impresión / Reclamo (TrabajoImpresion, TrabajoImpresionDto, IDispositivoActual)

Trabajo de impresión (021): un ticket de un pedido confirmado para una estación (`TrabajoImpresion`; un original por pedido y estación). Estados `Pendiente`,
`Enviado`, `Impreso` y `Fallido`; guarda `intentos`, el dispositivo que lo reclamó y la hora del reclamo. El teléfono lo ve en
`GET api/r/{slug}/s/{sucursal}/impresion/trabajos` (`ImpresionController`, esquema de autenticación `Dispositivo` con la cabecera
`X-Codigo-Dispositivo`) como `TrabajoImpresionDto { id, pedidoId, numeroOrden, estacion, estado, intentos }`, sólo los disponibles de sus estaciones
(`Pendiente`, `Fallido` o con el reclamo vencido) y del más antiguo al más reciente. Sin código válido de una impresora activa de esa sucursal, o con sólo
un token de usuario: 401 "Dispositivo no autorizado". Un trabajo de otra sucursal o de una estación que no atiende: 404.

Reclamo: `POST …/impresion/trabajos/{id}/reclamo` pasa el trabajo a `Enviado` a nombre del teléfono y suma un intento; vale
`TrabajoImpresion.VigenciaReclamo` (2 minutos), tras los cuales otro teléfono puede retomarlo. Repetirlo el mismo teléfono responde igual; si otro lo
tiene vigente, ya se imprimió o ganó un reclamo simultáneo (concurrencia optimista `xmin`), 409 "El trabajo ya lo tomó otro dispositivo.". El
resultado se informa con `POST …/{id}/resultado` `{ "impreso": true|false }` (`Impreso` o `Fallido`); si el trabajo no está reclamado por ese
teléfono, 409 "El trabajo no está reclamado por este dispositivo.". El dispositivo autenticado llega a Application por `IDispositivoActual` (id,
estaciones y ancho, de los claims `dispositivo_id`, `estaciones` y `ancho` (ancho del papel, 022)).

Reimpresión (030): un trabajo nuevo que repite el ticket de un pedido para una sola estación (`Mostrador` o `Cocina`), creado a pedido de un usuario con
`TrabajoImpresion.CrearReimpresion`; nace `Pendiente` y sin intentos. `EsReimpresion` lo distingue del original y `SolicitadoPorUsuarioId` guarda quién lo
pidió (nulo en el original). `EstaEsperando` es cierto en un trabajo `Pendiente` o `Enviado` (con el reclamo vigente o vencido) y falso en `Fallido`,
`Impreso` y `Descartado`.

Persistencia (030, migración `ReimpresionTickets`): `trabajos_impresion` gana `es_reimpresion` (`false` por omisión) y `solicitado_por_usuario_id` (nulo
en el original; sin clave foránea). Dos índices únicos parciales sobre `(pedido_id, estacion)`: `ix_trabajos_impresion_pedido_estacion`
(`es_reimpresion = false`: un solo original) e `ix_trabajos_impresion_pedido_estacion_esperando` (`estado IN ('Pendiente','Enviado','Fallido')`: un solo
trabajo sin terminar, sea original o reimpresión). `ITrabajoImpresionRepository.ListarPorPedidoAsync(pedidoId, estacion)` devuelve, con seguimiento, todos
los trabajos de ese pedido y estación en la sucursal del contexto. `TrabajoEsperandoException` (Application): `GuardarCambiosAsync` la lanza cuando el
guardado choca con el índice de espera (dos peticiones a la vez).

Comando de reimpresión (030, `Features/Tablero/Reimpresion`): `ReimprimirTicketCommand(PedidoId, Estacion)` → `ReimpresionDto(TrabajoId, PedidoId,
Estacion)`. `ReimprimirTicketValidator` exige una estación, sólo `Mostrador` o sólo `Cocina` (400 en `estacion`). `ReimprimirTicketHandler` comprueba en
orden: pedido del contexto (404), rol (un cocinero sólo `Cocina`, 403), estado `Confirmada`, `EnPreparacion` o `ListaParaEntrega`, impresora activa que
atienda la estación, trabajo `Fallido` y trabajo esperando (409 los tres); luego crea, guarda, registra «Reimpresión solicitada» (sólo ids) y avisa a los
teléfonos (un fallo del aviso no cambia la respuesta). Textos en `MensajesReimpresion`: `NoReimprimible` («Este pedido ya no se puede reimprimir»),
`Esperando` («Ya hay un ticket de {estación} esperando impresión», también si dos peticiones chocan al guardar), `Fallido` («El ticket de {estación} falló:
reintenta desde el teléfono de impresión») y `SinImpresora` («No hay una impresora activa para {estación} en esta sucursal»).
`ReimpresionNoPermitidaException` (Application): pedido en un estado no reimprimible (400, «Solicitud inválida» en `FiltroExcepciones`).

`ReimpresionPeticion(Estacion)` (WebApi, `TableroController`): cuerpo de `POST …/tablero/pedidos/{id}/reimpresion`. `Estacion` llega como texto y
`EstacionComoEnum()` lo traduce: ausente o vacío → nulo; `Mostrador` o `Cocina` exactos → esa estación; cualquier otro → valor fuera del enum que el
validador rechaza con 400 en `estacion`.

## Ticket / ESC/POS / Página de códigos / Trabajo descartado (GeneradorTicket, CodificadorEscPos, TrabajoReclamadoDto)

Ticket (022): el comprobante impreso de un trabajo de impresión para una estación. `GeneradorTicket.Armar(pedido, sucursal, estacion, ancho, reimpresionEn)` lo arma como
`Ticket` (renglones con alineación y estilo) y `ComoTexto()` lo muestra como texto. El de `Mostrador` lleva precios, `TOTAL`, `IVA incluido: $X` (IVA =
total × 16/116 redondeado a 2 decimales, `TasaIva`) y `Pago al recoger en caja`; el de `Cocina` no lleva `$` ni totales. Cabecera con sucursal, estación y
`ORDEN #<número>`, canal (`Web`/`WhatsApp`) y fecha local de la sucursal `dd/MM/yyyy HH:mm`, y `Cliente: <nombre>`. Ancho de 32 columnas en 58 mm y 48 en
80 mm; los textos largos continúan con sangría de 2 espacios. Sólo se genera al reclamar el trabajo: no se guarda ni se escribe en logs (Art. 1.5).
En una reimpresión (030), el reclamo pasa en `reimpresionEn` el `CreadoEn` del trabajo y el ticket lleva, centrada justo bajo la estación, la línea
`REIMPRESIÓN dd/MM/yyyy HH:mm` en la zona de la sucursal; con `reimpresionEn` nulo (el original) no la lleva.

ESC/POS: protocolo de comandos de las impresoras térmicas de tickets. `CodificadorEscPos.Codificar(ticket)` produce los bytes que el teléfono envía tal
cual: inicio `1B 40` (inicializar) y `1B 74 13` (página CP858), alineación `1B 61`, doble tamaño `1D 21`, cada renglón terminado en `0A` y corte final
`1D 56 42 03`. `POST …/impresion/trabajos/{id}/reclamo` los devuelve en `TrabajoReclamadoDto { id, pedidoId, numeroOrden, estacion, estado, intentos,
ticket }`, con `ticket` en base64 estándar.

Página de códigos: la tabla que dice a la impresora qué carácter dibuja cada byte. El ticket usa CP858 (Latin-1 con euro: acentos, `ñ`, `¿`, `¡`), que
coincide con ASCII en 0x20–0x7E. Un carácter sin equivalente se imprime como `?` (uno por carácter, aunque sea un emoji) y el nombre se normaliza a NFC antes
de codificar.

Trabajo descartado: estado `Descartado` (`EstadoTrabajoImpresion`) de un trabajo cuyo pedido se canceló antes de imprimirse. Reclamarlo responde 409 "El
pedido de este trabajo fue cancelado." (sin ticket) y lo deja `Descartado` (`TrabajoImpresion.Descartar`); la cola `GET …/impresion/trabajos` omite los
trabajos de pedidos cancelados. Un trabajo `Impreso` o `Enviado` vigente no se descarta.

## Menú por WhatsApp (feature 023)

Webhook de WhatsApp: `GET`/`POST /api/whatsapp/webhook` (`WebhookWhatsAppController`, anónimo, sin restaurante ni sucursal en la ruta). `GET` verifica
con `hub.mode=subscribe`, `hub.verify_token` (= `WHATSAPP_VERIFY_TOKEN`, comparado en tiempo constante) y devuelve `hub.challenge` como `text/plain`; si no, 403.
`POST` lee los bytes exactos del cuerpo (tope de 1 MB, 413), valida `X-Hub-Signature-256` (`IVerificadorFirmaWhatsApp`/`VerificadorFirmaWhatsApp`:
`sha256=` + HMAC-SHA256 hexadecimal en minúsculas con `WHATSAPP_APP_SECRET`, `CryptographicOperations.FixedTimeEquals`; encabezado nulo o mal formado →
401), envía `RecibirMensajesWhatsAppCommand` y responde 200 vacío sin procesar; si no puede guardar responde 500 para que Meta reintente (lo ya guardado no se
duplica). Sin `WHATSAPP_VERIFY_TOKEN` o sin `WHATSAPP_APP_SECRET` (`OpcionesWebhookWhatsApp.Habilitado`) ambos métodos dan 404 y el arranque lo avisa.

Bandeja de entrada: tabla de mensajes que llegan por el webhook (`MensajeEntranteWhatsApp`, estados `Pendiente`, `Procesado`, `Fallido`); la atiende
`ProcesadorBandejaWhatsApp` cada 2 s, en lotes de 50, en orden por conversación y hasta 3 intentos.

Buzón simulado: tabla de mensajes salientes (`MensajeBuzonWhatsApp`, tipo `text`, `list` o `button`) con el JSON de la Cloud API; `MensajeroWhatsAppBuzon` los
guarda y se purgan a las 24 h. `GET /api/pruebas/whatsapp/mensajes?telefono=` (`PruebasWhatsAppController`) los devuelve como `[{ fecha, tipo,
contenido }]` (`contenido` es un objeto JSON), por fecha ascendente; el teléfono debe ser `+52` + 10 dígitos (400) y el endpoint sólo existe con
`WHATSAPP_MODO_PRUEBAS=true` (404).

Cloud API de WhatsApp (031): `ClienteCloudApiWhatsApp` (Infrastructure/WhatsApp) hace `POST https://graph.facebook.com/{Version}/{phoneNumberId}/messages`
(`Version` = `v23.0`) con `Authorization: Bearer {token}` y 10 s de espera máxima; no registra nada. Devuelve `ResultadoEnvioCloud(Exito, CodigoErrorMeta)`:
éxito sólo con 2xx y `messages[0].id` no vacío; `CodigoErrorMeta` es el `error.code` numérico de una respuesta no 2xx.
`EnviadorWhatsAppCloud` (031, `IEnviadorWhatsApp`): envía cada `AvisoWhatsApp` como plantilla de Meta en `es_MX` (`codigo_pedido`, `orden_lista`,
`pedido_cancelado`); sin `PhoneNumberId` o si Meta falla devuelve `false` y registra sólo sucursal, teléfono enmascarado, plantilla y código de Meta.
`SerializadorMensajeWhatsApp` (031): `Tipo(mensaje)` (`text` | `list` | `button`) y `Serializar(telefono, mensaje)` arman el JSON de `/messages` de
las respuestas del bot. `MensajeroWhatsAppCloud` (031, `IMensajeroWhatsApp`): envía ese JSON por la Cloud API desde el `PhoneNumberId` de la
sucursal, sin guardarlo en el buzón; un fallo no se propaga y registra sólo sucursal, teléfono enmascarado, tipo de mensaje y código de Meta.
`ConfiguracionEntorno.VariableTokenAccesoWhatsApp` = `WHATSAPP_ACCESS_TOKEN` (031, secreto, opcional, recortado) → `ResultadoConfiguracion.TokenAccesoWhatsApp`
(`null` si falta o está vacío). `AddInfrastructureServices(..., tokenWhatsApp)` registra con él las piezas reales y sin él las simuladas.

Conversación: contexto vigente (< 30 min desde `UltimaActividad`) de un cliente con una sucursal (`ConversacionWhatsApp`). Baja de avisos
(`BajaAvisosWhatsApp`): el cliente que escribe `BAJA` deja de recibir avisos de esa sucursal hasta que vuelva a hacer un pedido.

`WEB_PUBLIC_URL` (opcional): URL absoluta http(s) de la web, sin parámetros ni fragmento y sin `/` final (`ResultadoConfiguracion.UrlWebPublica`); si
falta se usa el primer origen de `CORS_ALLOWED_ORIGINS`. `OpcionesWhatsApp` la usa para `{WEB_PUBLIC_URL}/r/{slug}/aviso-de-privacidad`.

## Carrito por WhatsApp (feature 024)

Carrito de WhatsApp: pedido en construcción de un cliente (teléfono) con una sucursal (`CarritoWhatsApp` con `LineaCarritoWhatsApp`, tablas
`carritos_whatsapp` y `lineas_carrito_whatsapp`). Se llena desde el detalle de un platillo con el botón `Agregar` (`agr:{platilloId}`): con dos o más variantes
pedibles el bot ofrece la lista «¿Qué tamaño quieres?» (filas `var:{varianteId}`, máximo 10); con una pregunta «¿Cuántos quieres?» con los botones `1`, `2` y `3`
(`cant:{varianteId}:{n}`) o un número escrito del 1 al 99 (también `uno` … `diez`). Agregar la misma variante suma a su línea. Límites: 99 por línea
(`MaximoPorLinea`), 20 líneas distintas (`MaximoLineas`) y vigencia de 2 h desde el último cambio (`UltimoCambio`; sólo agregar lo cambia). `CARRITO` o el botón
`Ver carrito` muestran el resumen (`ResumenCarritoWhatsApp`: `{cantidad}x {platillo} · {subtotal}`, `ya no disponible` si dejó de venderse, y `Total`);
`TERMINAR` o `Terminar pedido` inician el cierre por WhatsApp (feature 025, más abajo); `CANCELAR` lo vacía.
`PurgarCarritosWhatsAppCommand` borra los caducados desde el procesador de la bandeja. Los registros nunca llevan el teléfono completo ni el contenido del carrito.

## Cierre por WhatsApp (feature 025)

Cierre por WhatsApp: tramo final de la conversación con el que el cliente convierte su carrito en un pedido confirmado. `Terminar pedido` (o `TERMINAR`) pide el nombre
(«Para identificar tu pedido al recogerlo, por favor escribe tu nombre.»); si el teléfono ya tiene un nombre recordado (el del carrito o el de su pedido más reciente
confirmado) se ofrece el botón `Usar {nombre}` (id `usar-nombre`). Un nombre inválido se vuelve a pedir («Escribe tu nombre con letras, de 3 a 80 caracteres.»). Antes de pedirlo se
quitan las líneas que ya no están disponibles y se avisa cuáles. Con el nombre, el bot manda el **resumen final** y los botones `Confirmar pedido` (id
`confirmar:{carritoId:N}:{version}`, versión entera ≥ 1) y `Agregar más` (`volver:cats`). Cada resumen nuevo sube `VersionResumen`: el botón `Confirmar pedido` de un
resumen anterior responde «Ese resumen ya no está vigente.» y no registra nada. Si cambió un precio o una línea dejó de venderse, el bot avisa «Tu pedido cambió:» y manda el
resumen nuevo. Al confirmar se registra el pedido ya `Confirmada`, con canal `WhatsAppBot`, y el cliente recibe el ticket «✅ Pedido #N confirmado»; el pedido llega al tablero
de Caja con la etiqueta «WhatsApp» y a la impresión. Límites: la sucursal debe estar abierta con margen de 30 min (`AtencionWhatsApp`), tener el aviso de privacidad y el
cliente puede hacer hasta 3 pedidos por hora (si no, «Ya hiciste varios pedidos en la última hora…»).

Resumen final: mensaje de texto `🧾 Tu pedido en {sucursal}:` con una línea `{cantidad}x {platillo} · {subtotal}` por platillo, `Total`, `IVA incluido` (`FormatoMonto.IvaIncluido`),
`Pago al recoger en caja.`, `A nombre de: {nombre}` y el enlace del Aviso de Privacidad; los botones van en un mensaje aparte («¿Qué quieres hacer?») porque un resumen
largo no cabe en el cuerpo de un mensaje de botones (1024 caracteres). Los precios y la disponibilidad se calculan con `ConstructorMenuOfrecido` y `ValidadorPedido`, no con
lo que el cliente vio antes. Los registros nunca llevan el teléfono, el nombre ni el contenido del pedido.

## Elección de opciones por WhatsApp (feature 026)

Elección de opciones por WhatsApp: tramo de la conversación que sigue al tamaño (o a `Agregar`, si el platillo tiene una sola variante) y precede a la cantidad. Los platillos con
modificadores ya se pueden pedir por WhatsApp (desde la 026 desaparece «Este platillo aún no se puede pedir por WhatsApp.»). El bot recorre los grupos del platillo y de la variante
en el orden de 013/RF-02 (los del platillo por nombre normalizado, luego los de la variante; un grupo se pregunta una sola vez) y manda, por cada uno, una lista
(`BotOpcionesWhatsApp`). Cuerpo: `{grupo}: {regla}` (`ReglaGrupoWhatsApp`: `Elige {N}` si mínimo = máximo, `Hasta {N}` si el mínimo es 0, si no `Elige {min} a {max}`) y, si ya hay
elegidas, `\nLlevas {k}: …` en el orden de elección; botón `Ver opciones`. Un toque elige una opción (fila `opc:{opcionId:N}`, con `+{extra}` en la descripción); al llegar al máximo el
bot pasa solo al grupo siguiente. Filas de control: `✅ Listo` (id `opc-listo:{grupoId:N}`, cuando ya se llegó al mínimo y aún cabe más), `Ninguno` (mismo id, en un grupo opcional sin elegidas),
`↩️ Volver a elegir` (id `opc-rehacer:{grupoId:N}`, vacía las elegidas del grupo), `Ver más ▸` y `⬅ Volver al inicio` (ids `opcs:{grupoId:N}:{pagina}`, páginas de máximo 10 filas; las de control van en todas las
páginas). Un grupo con menos opciones activas que su máximo sigue avanzando con `✅ Listo`. Un toque repetido de la misma opción no la elige dos veces. Si la elección ya terminó o caducó, el bot responde
«Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.» y muestra las categorías.

- **Elección en curso** (`GrupoEnCurso` y `OpcionesElegidas` en `ConversacionWhatsApp`, columnas de `conversaciones_whatsapp`): grupo que se está preguntando y opciones ya tocadas. Se captura al
  inicio de cada mensaje y se borra (`DejarDeEsperar()`); sólo los pasos que la continúan la vuelven a fijar (mismo patrón que la espera de cantidad de la 024).
- **Líneas con opciones**: el carrito combina por variante **y** conjunto de opciones (`LineaCarritoWhatsApp.OpcionIds`, en orden canónico: por `Orden`, nombre e id); la misma elección suma a su línea y otra
  crea una línea nueva. Resumen del carrito, resumen final y ticket muestran una fila `   + {opción}` (tres espacios) bajo la línea `{cantidad}x {platillo} · {subtotal}`, y el subtotal incluye los extras.
  El pedido registra las opciones en ese orden, así que Cocina las muestra y Caja cobra el total con extras. El cierre de la 025 pasa de «por variante» a «por línea».
- Los registros nunca llevan el teléfono, el texto del cliente ni las opciones: sólo ids.

## Edición del carrito por WhatsApp (feature 027)

Edición del carrito por WhatsApp: el cliente cambia su carrito sin salir del chat. El resumen del carrito (024) ahora lleva tres botones, `Agregar más` · `Editar carrito` · `Terminar pedido`, y el
resumen final (025), `Confirmar pedido` · `Agregar más` · `Editar carrito`. `Editar carrito` (id `editar`) manda una lista de las líneas del carrito (cuerpo «¿Qué platillo quieres cambiar?», botón
`Elegir platillo`): una fila por línea (id `edl:{lineaId:N}`, título `{cantidad}x {platillo}` recortado a 24 caracteres, descripción con el subtotal, o «ya no disponible», y las opciones), y `Ver más ▸` /
`⬅ Volver al inicio` (ids `edls:{pagina}`) si hay más de 10. Al tocar una línea el bot muestra su detalle con tres botones: `Quitar` (`qtl:{lineaId:N}`), `Cambiar cantidad` (`cql:{lineaId:N}`) y
`Volver al carrito` (`carrito`). `Quitar` quita la línea de inmediato («Quitamos {platillo} de tu carrito.»). `Cambiar cantidad` pregunta «Llevas {cantidad}. ¿Cuántos quieres? Escribe un número
del 0 al 99; con 0 lo quitas.» y el bot queda esperando el número de esa línea (`ConversacionWhatsApp.LineaEnEspera`, columna `linea_en_espera`): del 1 al 99 responde «Listo: {cantidad}x {platillo}.»; con 0
pide confirmar («¿Quitar {platillo} de tu carrito?» con `Sí, quitar` (`sqt:{lineaId:N}`) y `No`, que es `carrito`); cualquier otra cosa responde «Escribe un número del 0 al 99.» y sigue esperando. Tras
cada cambio el bot manda el aviso y el resumen del carrito; si queda vacío, «Tu carrito está vacío.» y las categorías. Un doble toque en `Quitar` / `Sí, quitar` responde «Esa línea ya no está en tu carrito.».
Cualquier cambio reinicia el cierre de la 025: si venía del resumen final, el cliente vuelve a tocar `Terminar pedido` y se le pide el nombre, y el `Confirmar pedido` del resumen anterior responde «Ese resumen
ya no está vigente.». Los registros nunca llevan el teléfono, el texto del cliente ni el contenido del carrito: sólo ids.

## App de impresión en segundo plano (DisponibilidadImpresora, EstadoAlarma, TipoEvento, EventoFallo, Textos, AvisosSistema, EstadoPapel, ConexionImpresora, AlmacenEventos, RegistroFallos, ObservadorFallos, ProgramadorComprobaciones, PoliticaAlarma, MotorImpresion, TextoNotificacion, PoliticaPantalla, ServicioImpresion)

Tipos y constantes de la feature 029, en `apps/android/nucleo` (paquete `com.restaurante.impresion`).

- `DisponibilidadImpresora`: lo último que se supo de la impresora Activa; `texto` es lo que ve el usuario. Valores: `SinComprobar` («Sin comprobar»), `Lista` («Lista»), `NoDisponible(motivo)` («No disponible»;
  `motivo` es el de `ErrorImpresora`) y `SinPapel` («Sin papel»).
- `EstadoAlarma { activa, sonando, motivos }`: `activa` mientras haya `motivos`; `sonando` además exige que no esté silenciada. `EstadoAlarma.EN_CALMA` es el estado sin alarma (`PoliticaAlarma`: umbral sin conexión
  120 000 ms, silencio 300 000 ms).
- `TipoEvento`: `ImpresoraNoDisponible`, `SinPapel`, `ImpresoraLista`, `ErrorEnvio`, `ConexionPerdida` y `ConexionRestablecida`.
- `EventoFallo { instante, tipo, motivo }`: apunte del registro de fallos; `instante` en ISO-8601. Sin código, ticket ni datos de clientes. `RegistroFallos` conserva los últimos 200, el más reciente primero.
- `EventoFallo.textoParaPantalla()`: texto del evento en la pantalla «Registro»: «No disponible: {motivo}» (`ImpresoraNoDisponible`), «Ticket con fallo: {motivo}» (`ErrorEnvio`) y el motivo tal cual en los demás.
- `Textos.kt`: `MOTIVO_SIN_CONEXION` («Sin conexión con el servidor»), `MOTIVO_SIN_PAPEL` («Impresora sin papel»), `MOTIVO_IMPRESORA_LISTA` («Impresora lista»), `MOTIVO_CONEXION_PERDIDA` («Conexión con el servidor
  perdida»), `MOTIVO_CONEXION_RESTABLECIDA` («Conexión con el servidor restablecida»), `ticketsRetenidos(n)` («1 ticket retenido» / «N tickets retenidos»), `ticketsConFallo(n)` («1 ticket con fallo» / «N tickets con
  fallo»), `motivoImpresoraNoDisponible(n)` («Impresora no disponible: {retenidos}») y `motivoImpresoraSinPapel(n)` («Impresora sin papel: {retenidos}»).
- `AvisosSistema`: `BATERIA` («Android puede pausar la impresión: excluye la app de la optimización de batería») y `NOTIFICACIONES` («Sin permiso de notificaciones no verás el estado ni la alarma fuera de la app»).
  `avisos(excluidaDeBateria, requierePermisoNotificaciones, tienePermisoNotificaciones)` devuelve los que aplican.
- `EstadoPapel`: `ConPapel`, `SinPapel` y `Desconocido`. `EstadoPapel.CONSULTA` son los bytes `10 04 04` (DLE EOT 4), que van en su propia escritura; `desdeRespuesta(byte)` da `Desconocido` si no hay respuesta o los bits fijos
  no cuadran (`MASCARA_FIJOS` = `0x93`, `VALOR_FIJOS` = `0x12`) y `SinPapel` con `BITS_SIN_PAPEL` = `0x60`.
- `ConexionImpresora`: conexión abierta con la impresora (`consultarPapel()`, `enviar(bytes)`, `close()`), que devuelve `ImpresoraPuerto.abrir()`. La consulta espera como máximo 1 000 ms. `ErrorImpresora.BluetoothApagado`
  («Bluetooth apagado») es su motivo nuevo.
- `AlmacenEventos`: puerto `leer()` / `guardar(eventos)` que conserva el registro de fallos entre arranques (en `app`, `AlmacenEventosArchivo`).
- `RegistroFallos`: registro en memoria, el más reciente primero, sobre `AlmacenEventos`; `anotar(tipo, motivo)` y `eventos`. `MAXIMO_EVENTOS` = 200. Si el almacén falla, sigue en memoria.
- `ObservadorFallos`: anota en `RegistroFallos` sólo los cambios de impresora y de conexión, y cada fallo de envío.
- `ProgramadorComprobaciones`: con tickets retenidos pide un ciclo cada `REINTENTO_CON_RETENIDOS_MS` = 10 000 ms; sin ellos comprueba la impresora cada `COMPROBACION_SIN_TRABAJOS_MS` = 60 000 ms.
- `PoliticaAlarma`: decide `EstadoAlarma` a partir de retenidos, disponibilidad, fallos y conexión; `silenciar()` y `detener()`. `UMBRAL_SIN_CONEXION_MS` = 120 000 ms y `SILENCIO_MS` = 300 000 ms.
- `MotorImpresion`: une el orquestador, el programador, la alarma y el observador mientras hay vinculación; `iniciar()` (idempotente), `silenciar()`, `debeArrancarAlEncender()`, `activo` y `alarma`.
- `TextoNotificacion { titulo, texto }`: notificación fija del servicio. Título «Impresión · {Conectado | Reconectando… | Sin conexión}»; texto «{impresora}: {disponibilidad}», con « · {retenidos}» si hay, o «Sin impresora Activa».
- `PoliticaPantalla.MANTENER_ENCENDIDA_EN_PRINCIPAL` pasa a `false`: la pantalla principal ya no se fuerza encendida.
- `ServicioImpresion.ACCION_SILENCIAR` (módulo `app`) = `com.restaurante.impresion.SILENCIAR`: acción «Silenciar» de la notificación de alarma.
