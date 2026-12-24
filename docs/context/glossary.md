# Glosario de contexto

- **Usuario**: persona que accede al sistema con un nombre de usuario y una contraseña. Tiene un
  rol, puede estar activo o inactivo y pertenece a un restaurante (`RestauranteId`), salvo el
  administrador de plataforma, que no tiene ninguno. Su nombre es único dentro de su restaurante sin
  distinguir mayúsculas (`NombreUsuarioNormalizado`, en minúsculas invariantes).
- **Rol**: perfil de permisos de un usuario: `AdministradorPlataforma`, `AdministradorGeneral`,
  `AdministradorSucursal`, `Cajero` o `Cocinero`. En la API, el JWT y la base de datos se serializa
  en snake_case (`administrador_plataforma`, `administrador_general`, ...), con coincidencia exacta.
- **Administrador inicial**: primer usuario con rol `AdministradorPlataforma`, creado al arrancar la API
  cuando no existe ningún administrador de plataforma, a partir de `ADMIN_USERNAME` y `ADMIN_PASSWORD`.
- **Restaurante**: restaurante del sistema multi-restaurante (`Restaurante.Domain.Restaurantes`). Tiene
  nombre (1-80 caracteres, recortado), `Slug` inmutable, paleta y estado activo/inactivo; nace activo.
- **Slug**: identificador de un restaurante en las direcciones (`/r/{slug}`); cumple
  `^[a-z0-9-]{3,40}$` y no se puede cambiar.
- **Paleta**: los cinco colores de tema de un restaurante (`Principal`, `Acento`, `Oscuro`, `Fondo`,
  `Texto`), cada uno `#RRGGBB` o ausente.
- **Logo**: imagen de un restaurante (`LogoRestaurante`): bytes, tipo MIME, `ETag` y fecha de
  actualización; uno por restaurante.
- **Contexto de restaurante**: restaurante en cuyo ámbito se atiende una petición
  (`IContextoRestaurante.RestauranteId`); `null` es el ámbito de plataforma. Determina qué usuarios ve
  el filtro global de la base de datos. En la API lo fija `MiddlewareContextoRestaurante` por petición
  (`ContextoRestaurante.Establecer`): por el claim `restaurant_id` del token o, sin él, por el `slug` de
  `/api/r/{slug}/…`; nunca en `/api/plataforma/…`.
- **Restaurante no disponible**: 404 que responde `/api/r/{slug}/…` cuando el `slug` no existe, el
  restaurante está inactivo o el token es de otro restaurante (detalle
  `La dirección no corresponde a un restaurante activo.`).
- **Restaurante no activo (token)**: 401 `No autenticado` / `El restaurante no está activo.` (con
  `WWW-Authenticate: Bearer`) para un token cuyo `restaurant_id` no existe o está desactivado; el token
  vuelve a valer al reactivar el restaurante.
- **LoginPeticion**: cuerpo `{ nombreUsuario, contrasena }` de `POST /api/r/{slug}/auth/login` y
  `POST /api/plataforma/auth/login`.
- **restaurant_id**: claim del JWT con el restaurante del usuario; ausente en los tokens de plataforma.
- **Sello de sesión**: `SelloSesion` (Guid) del usuario, en el token como claim `sello`; se renueva al
  desactivar, cambiar contraseña, rol o sucursales. `MiddlewareSesionUsuario` responde 401 `Sesión no válida` /
  `Vuelve a iniciar sesión.` (`WWW-Authenticate: Bearer`) si falta, no coincide o el usuario no existe o está inactivo.
- **Cardinalidad rol ↔ sucursales** (004/RF-02): `administrador_general`/`administrador_plataforma` 0,
  `administrador_sucursal` exactamente 1, `cajero`/`cocinero` ≥ 1, sin repetir (`Usuario.CardinalidadValida`;
  `Usuario.Crear` y `Usuario.AsignarRolYSucursales` la exigen). La API indica las sucursales por `slug`; error 400
  en `sucursales`. Alta y edición validan rol y sucursales con las mismas reglas (`ReglasRolYSucursales`).
- **EditarUsuarioPeticion**: cuerpo `{ rol, sucursales }` de `PUT /api/r/{slug}/usuarios/{id}` (004/RF-04; sustituye
  a `PUT /{id}/rol`). El nombre de usuario no se edita. Errores: 400 validador → 404 usuario de otro restaurante →
  403 si no puede gestionarlo → 403 slug ajeno (administrador de sucursal) / 400 slug inexistente (administrador
  general) → 403 si no puede asignar → 409 (quitarse a sí mismo el rol de administrador general o dejar el
  restaurante sin ninguno activo). Un administrador de sucursal con su sucursal inactiva recibe 403 primero, tras el
  400 del validador (004/RF-26). Sólo un cambio
  real de rol o del conjunto de sucursales renueva el sello de sesión (`AsignarRolYSucursales` devuelve si cambió).
- **CambiarContrasenaPeticion**: cuerpo `{ contrasena }` de `PUT /api/r/{slug}/usuarios/{id}/contrasena` (004/RF-06, 204);
  mínimo 8 caracteres. Errores: 400 validador → 403 sucursal propia inactiva (004/RF-26) → 404 otro restaurante → 403
  si no puede gestionarlo. El general puede cambiar la suya (su token anterior da 401);
  renueva el sello de sesión.
- **UsuarioDto**: `{ id, nombreUsuario, rol, activo, sucursales: [{ slug, nombre, activa }], gestionable }`;
  sucursales por nombre; `gestionable` según el alcance de quien consulta.
- **ResolutorActor**: arma el `ActorUsuarios` desde `IUsuarioActual` (403 si no puede operar), resuelve slugs de
  sucursal en el restaurante (400 si no existe; 403 para el administrador de sucursal con un slug ajeno) y proyecta
  `UsuarioDto`.
- **PaletaDto**: paleta de un restaurante en la API (`principal`, `acento`, `oscuro`, `fondo`, `texto`),
  cada color `#RRGGBB` o `null`.
- **IdentidadDto**: `{ nombre, slug, paleta, logoUrl }`; respuesta anónima de
  `GET /api/r/{slug}/identidad` (`logoUrl` es `null` sin logo).
- **LogoDto**: `{ contenido, tipo, etag }`; logo servido por `GET /api/r/{slug}/logo` (ETag, 304) y subido
  por `PUT /api/plataforma/restaurantes/{id}/logo` (multipart `logo`, PNG/JPG/WebP, ≤ 1 MB).
- **RestauranteDto**: `{ id, nombre, slug, activo, paleta }`; respuesta de
  `POST /api/plataforma/restaurantes`.
- **CrearRestaurantePeticion**: cuerpo de `POST /api/plataforma/restaurantes`:
  `{ nombre, slug, paleta?, administrador: { nombreUsuario, contrasena } }`. Crea el restaurante y su
  primer `administrador_general` en una sola transacción; sólo `administrador_plataforma`. El nombre es
  único de forma exacta (distingue mayúsculas, como el índice de la base).
- **EditarRestaurantePeticion**: cuerpo `{ nombre, paleta? }` de `PUT /api/plataforma/restaurantes/{id}`;
  `paleta` nula borra la paleta.
- **Sesion** (frontend): `{ token, expiraEn, nombreUsuario, rol, slug, sucursalActiva? }` en `ProveedorSesion`
  (memoria + `sessionStorage`, clave `restaurante.sesion`); caduca sola en `expiraEn`. Al cerrarse (`cerrar` o
  "Sesión no válida") vacía la caché de TanStack Query.
- **TITULO_SESION_INVALIDA / alSesionInvalida** (frontend, `api/cliente.ts`): título `'Sesión no válida'` del 401 de
  004/RF-13/RF-14; `pedirApi` avisa a los suscritos de `alSesionInvalida` si la petición llevaba token.
- **sesionTerminada / MENSAJE_SESION_TERMINADA** (frontend): la API rechazó la sesión; el login muestra "Tu sesión
  terminó. Vuelve a iniciar sesión." hasta el siguiente inicio (004/RF-23).
- **MENSAJE_SIN_SUCURSALES** (frontend): "No tienes sucursales activas. Habla con tu administrador." en el login (403
  `Sin sucursales activas`, 004/RF-24) y en el inicio si `mi-sesion` no trae sucursales (004/RF-27).
- **Menú lateral** (frontend, feature 032): panel izquierdo del portal del restaurante (`MenuLateral`) que se abre con el botón
  «Abrir menú» del encabezado y lista «Inicio» y las secciones que permite el rol (`seccionesRestaurante.ts`: `seccionesVisibles`,
  `seccionActual`). Sustituye a los botones de secciones del inicio.
- **MENSAJE_SIN_PERMISO** (frontend): "No tienes permiso para esta acción." ante un 403 en la gestión de usuarios; un
  409 al cambiar el estado muestra el detalle de la API.
- **ROLES_GESTION_USUARIOS / NOMBRES_ROL** (frontend): roles que abren `/r/{slug}/usuarios` (los dos administradores;
  el resto vuelve al inicio, 004/RF-22) y nombre visible de cada rol de restaurante.
- **LIMITE_TITULO_WHATSAPP** (frontend, `menu/tituloWhatsApp.ts`): 24, espejo de `TituloWhatsApp.Limite`; `menu/mensajeError.ts`
  muestra "No tienes permiso para esta acción." ante cualquier 403 de categorías.
- **MensajesCategoria / ICategoriaRepository / ListarCategoriasValidator.TamanoMaximo**: textos de categorías, puerto del
  repositorio en Application y tope 100 de `tamano` del listado (005/RF-04).
- **claveMiSesion / mi-sesion** (frontend, `sesion/miSesion.ts`): `obtenerMiSesion` pide `GET /api/r/{slug}/mi-sesion`;
  `claveMiSesion(slug)` = `['mi-sesion', slug]`. Alimenta la elección de sucursal, el selector del personal, el aviso
  sin sucursales del inicio y las sucursales fijas del formulario de usuarios.
- **ErrorApi** (frontend): excepción de `pedirApi` con `estado`, título, detalle, `errores` por campo y `extensiones`
  (resto del ProblemDetails, p. ej. `platillos`).
- **MensajesPlatillo / IPlatilloRepository**: textos de platillos y puerto del repositorio en Application (006).
- **EditarPlatilloCommand / CambiarEstadoPlatilloCommand**: `PUT /api/r/{slug}/platillos/{id}` (400 en `categoriaId`:
  `La categoría es obligatoria` / `no existe` / `está inactiva`; 006/RF-07) y `PUT .../platillos/{id}/estado` con
  `{ activo }` (006/RF-08).
- **MAXIMO_INGREDIENTES / AVISO_CATEGORIA_INACTIVA / TAMANO_PAGINA / json / DialogoConfirmacion.confirmar** (frontend):
  constantes y utilidades de `menu/`; sin `confirmar` el diálogo sólo ofrece "Cancelar".
- **RutaProtegida** (frontend): ruta que exige sesión con un rol (y slug) válidos o redirige al login.
- **ProveedorTema / paleta** (frontend): escribe `--color-principal|acento|oscuro|fondo|texto` en `:root`
  (por defecto en `tema.css`); sólo se usan `var(--color-*)`.
- **Identidad** (frontend): `{ nombre, slug, paleta, logoUrl }` cargada por `DisenoRestaurante`.
- **VistaPreviaPaleta** (frontend): vista previa de la paleta con variables locales a su elemento.
- **FormularioRestaurante** (frontend): alta y edición de restaurantes en plataforma.
- **Sucursal** (003): local de un restaurante; `slug` inmutable, teléfono/WhatsApp E.164 (`TelefonoMexico`),
  prefijo `^[A-Z]{1,3}\z`, zona horaria admitida (`ZonasHorarias`), `phone_number_id` opcional; nace activa.
- **Prefijo**: 1-3 letras mayúsculas de la sucursal.
- **Zona horaria**: una de las 12 zonas mexicanas admitidas; por defecto `America/Mexico_City`.
- **phone_number_id**: identificador numérico (1-30 dígitos) del número de WhatsApp Business; opcional.
- **DatosSucursalDto**: `{ nombre, direccion, telefono, whatsApp, phoneNumberId?, prefijo, zonaHoraria? }`; zona
  ausente = `America/Mexico_City`, `phoneNumberId` vacío = ausente; validado por `ValidadorDatosSucursal`.
- **SucursalDto**: `{ id, nombre, direccion, telefono, slug, whatsApp, phoneNumberId, prefijo, zonaHoraria, activa }`;
  respuesta de `POST /api/r/{slug}/sucursales` (201, 409 por duplicados; sólo `administrador_general`).
- **HorarioDiaDto**: `{ dia, cerrado, apertura?, cierre? }` (día en español, horas `HH:mm`); `GET`/`PUT
  /api/r/{slug}/s/{sucursal}/horario` (siete días lunes→domingo; cierre < apertura = turno nocturno; sólo `administrador_general`).
- **CierreTemporalDto**: `{ id, inicio, fin, motivo? }` con fechas locales de la sucursal `yyyy-MM-ddTHH:mm` (UTC en BD);
  `GET`/`POST /api/r/{slug}/s/{sucursal}/cierres` (vigentes y futuros / crear, `inicio` opcional = ahora) y
  `POST …/cierres/{id}/cancelar` (404 si es de otra sucursal, ya cancelado o ya terminado; sólo `administrador_general`).
- **DisponibilidadDto**: `{ categorias: [{ id, nombre, platillos: [{ id, nombre, agotado, variantes: [{ id, nombre, agotada }] }] }] }`
  (010/RF-01); `GET /api/r/{slug}/s/{sucursal}/disponibilidad` (administrador general o de sucursal, cocinero y cajero; 404
  `Sucursal no disponible` si no es del personal). Sólo activos, sin categorías vacías ni platillos sin variantes activas;
  orden por `orden`/nombre y variantes por precio/nombre. `DisponibilidadPlatilloDto.Desde(...)` lo reutiliza el `PUT`.
  Marcar (010/RF-02..05, RF-08): `PUT …/disponibilidad/platillos/{platilloId}` con `{ agotado }` → 200 `DisponibilidadPlatilloDto`;
  `PUT …/disponibilidad/variantes/{varianteId}` con `{ agotada }` → 200 `{ id, agotada }` (administrador general o de
  sucursal y cocinero; el cajero recibe 403). 400 `El estado es obligatorio` (no booleano: `El cuerpo de la petición no es
  válido.`), 404 `Platillo no encontrado`/`Variante no encontrada`. Idempotente (una sola marca, `MarcadoPor`/`MarcadoEn`);
  no caduca al día siguiente.
- **Estado de atención / EstadoAtencionDto**: `{ abierta, mensaje? }` (horario + cierres + zona de la sucursal);
  `GET /api/r/{slug}/s/{sucursal}/estado` público sin token; 404 `Sucursal no disponible` si no existe o está inactiva.
- **EstadoAtencionDetalle** (008/RF-02): `{ Abierta, DiaApertura?, HoraApertura? }` de `CalculadoraEstadoAtencion.CalcularDetalle`;
  `Calcular` (003) arma su mensaje desde él sin cambiarlo.
- **TextoEstadoDirectorio** (008/RF-02): `De(detalle)` → `Abierto` | `Cerrado · abre {día} a las {hora}` | `Cerrado por el momento`.
- **Directorio / DirectorioSucursalDto** (008/RF-01..RF-04): `GET /api/r/{slug}/directorio` público sin token;
  `[{ nombre, slug, direccion, whatsApp, abierta, estado, aceptaPedidos }]` de las sucursales activas por nombre, sin datos
  internos (`aceptaPedidos`, 015/RF-17: abierta o dentro de los 30 min posteriores al cierre);
  404 `Restaurante no disponible` si el restaurante no existe o está inactivo.
- **IEstadoAtencionPorSucursal**: calcula el `EstadoAtencionDetalle` de una sucursal en un ámbito hijo (`EstadoAtencionPorSucursal`
  en WebApi) con `ObtenerDetalleEstadoQuery`.
- **IEntidadDeRestaurante / IEntidadDeSucursal**: contratos de entidades con `RestauranteId` (y `SucursalId`).
- **MiSesionDto / SucursalDeSesionDto**: `{ nombreUsuario, rol, sucursales: [{ slug, nombre }] }`; respuesta de
  `GET /api/r/{slug}/mi-sesion` (004/RF-16; cualquier rol de restaurante). General: todas las sucursales activas; resto:
  asignadas y activas, en el orden por nombre del repositorio (como `UsuarioDto`); el nombre sale de la base de datos.
- **SinSucursalesActivasException**: login con credenciales válidas y usuario activo, pero con todas sus sucursales
  desactivadas (no aplica al administrador general): 403 `Sin sucursales activas` y ningún token (004/RF-17).
- **Categoría**: agrupación del menú de un restaurante (`Domain.Menu.Categoria`, 005/RF-02): nombre 1–60, nombre
  corto opcional ≤ 24 (en blanco → `null`), orden ≥ 1, activa por defecto; normalizados con `Trim().ToLowerInvariant()`.
- **DatosCategoriaDto**: `{ nombre?, nombreCorto?, orden? }` validado por `ValidadorDatosCategoria` (claves `nombre`,
  `nombreCorto`, `orden` sin prefijo; 005/RF-02).
- **CategoriaDto**: `{ id, nombre, nombreCorto, orden, activa }`; respuesta de `POST /api/r/{slug}/categorias` (201,
  400 por campo, 409 con `errors` por nombre/nombre corto repetidos vía `ConflictoCamposException`; sólo `administrador_general`). También responde `PUT .../categorias/{id}` (editar; excluye su propio id en la unicidad,
  005/RF-05) y `PUT .../categorias/{id}/estado` con `{ activa }` (400 en `activa` si falta o no es booleano, 005/RF-06);
  404 `Categoría no encontrada` si es de otro restaurante, inexistente o eliminada (005/RF-08).
- **PaginaCategoriasDto**: `{ elementos, total, pagina, tamano }`; respuesta de `GET /api/r/{slug}/categorias?pagina=&tamano=`
  (defecto 1 y 20; pagina ≥ 1, tamano 1–100; 400 con `errors.pagina`/`errors.tamano`; 005/RF-04).
- **Nombre corto / título en WhatsApp**: `TituloWhatsApp.Calcular` (005/RF-11): nombre corto, o el nombre si ≤ 24, o
  23 caracteres + `…` sin partir pares sustitutos; `SeRecorta` dispara el aviso de recorte.
- **Borrado lógico / IEliminable**: `EliminadaEn` marca la eliminación y conserva los datos (005/RF-07). Endpoint
  `DELETE /api/r/{slug}/categorias/{id}`: 204 sin cuerpo, sólo `administrador_general` (403 otro rol); libera nombre y
  nombre corto; 404 `Categoría no encontrada` si es de otro restaurante, inexistente o ya eliminada (005/RF-08, RF-09).
- **Platillo / DatosPlatillo**: `Restaurante.Domain.Menu.Platillo` (006/RF-02): nombre 1–60, nombre corto ≤ 24 y
  descripción ≤ 300 (vacíos → `null`), orden ≥ 1, `Activo` inicia en `true`; `Editar(categoriaId, datos)` valida antes
  de asignar. `Eliminar` marca `EliminadaEn` y conserva los datos (006/RF-09).
- **Ingredientes incluidos / IngredientesPlatillo**: ≤ 30 ingredientes de 1–40 caracteres, sin repetidos según
  `Trim().ToLowerInvariant()`, guardados recortados y en orden (006/RF-02). `Errores` es la única fuente de los mensajes
  (`El ingrediente {n} está vacío|no puede superar 40 caracteres|está repetido`, `{n}` desde 1); `Normalizar` lanza si hay.
- **DatosPlatilloDto**: `{ nombre?, nombreCorto?, descripcion?, orden?, ingredientes? }` validado por
  `ValidadorDatosPlatillo` (claves sin prefijo; `ingredientes` usa `IngredientesPlatillo.Errores`; 006/RF-02).
- **PlatilloDto**: `{ id, categoriaId, categoriaNombre, nombre, nombreCorto, descripcion, orden, ingredientes, activo }`;
  respuesta de `POST /api/r/{slug}/categorias/{categoriaId}/platillos` (201 con `Location`, 400 por campo, 404 categoría no
  encontrada, 400 en `categoriaId` si está inactiva, 409 por nombre/nombre corto vía `ComprobadorUnicidadPlatillo`; sólo
  `administrador_general`; 006/RF-01, RF-03, RF-04, RF-11).
- **PaginaPlatillosDto**: `{ elementos, total, pagina, tamano }`; respuesta de
  `GET /api/r/{slug}/categorias/{categoriaId}/platillos?pagina=&tamano=` (defecto 1 y 20; 404 si la categoría no existe;
  006/RF-05). Detalles: `GET .../platillos/{id}` (PlatilloDto, 404 `Platillo no encontrado`; RF-06, RF-10) y
  `GET .../categorias/{id}` (CategoriaDto; RF-05). `DELETE .../platillos/{id}` elimina (borrado lógico, 204; 404; RF-09, RF-10).
- **CategoriaConPlatillosException**: `Cantidad` + mensaje `Esta categoría tiene N platillos` / `... 1 platillo`; la lanza
  `EliminarCategoriaHandler` si la categoría tiene platillos no eliminados y el filtro responde 409 `Conflicto` con
  `platillos: N` (006/RF-12).
- **Variante / DatosVariante** (007/RF-03): `Restaurante.Domain.Menu.Variante` es una presentación con precio de un platillo
  (`PlatilloId`): nombre 1–24 tras `Trim()` (`NombreNormalizado` = `Trim().ToLowerInvariant()`), `Precio` y `Sku` opcional
  (vacío → `null`, patrón `^[A-Za-z0-9_-]{1,40}\z`, `SkuNormalizado` = `Trim().ToUpperInvariant()`); `Activa` inicia en `true`;
  `Editar` valida antes de asignar; `Eliminar` marca `EliminadaEn` y conserva los datos (RF-09).
- **Precio base / PrecioVariante**: `decimal` de 0.00 a 99,999.99 (`Maximo`) con hasta 2 decimales (`decimal.Round(p, 2) == p`).
  `PrecioVariante.Errores(decimal?)` es la única fuente de los mensajes (`El precio es obligatorio|no puede ser negativo|no puede
  superar 99,999.99|debe tener como máximo 2 decimales`).
- **Variante Regular**: variante automática `Variante.Regular(...)` de nombre `Regular`, sin SKU, con el precio base del platillo (RF-01).
- **Variantes a la venta** (`VariantesALaVenta.De`, RF-14): variantes activas y no eliminadas del platillo, si categoría y platillo
  están activos y no eliminados; ordenadas por precio, nombre (ordinal) e id.
- **VarianteDto / DatosVarianteDto / CrearVarianteCommand** (007/RF-02..RF-04, RF-06, RF-12): `VarianteDto(Id, PlatilloId, Nombre,
  Precio, Sku, Activa)`; `DatosVarianteDto(Nombre?, Precio?, Sku?)` + `ValidadorDatosVariante` (claves planas `nombre`, `precio` vía
  `PrecioVariante.Errores`, `sku`); `ComprobadorUnicidadVariante` lanza un solo 409 con `nombre` (por platillo) y/o `sku` (por
  restaurante). `POST /api/r/{slug}/platillos/{platilloId}/variantes` (`{ nombre, precio, sku }`, sólo `administrador_general`;
  precio sólo numérico JSON) → 201 + `Location: /api/r/{slug}/variantes/{id}`; 404 `Platillo no encontrado`.
- **ListarVariantesQuery / EditarVarianteCommand / CambiarEstadoVarianteCommand** (007/RF-05..RF-08, RF-11): `GET
  /api/r/{slug}/platillos/{platilloId}/variantes` (lista sin paginar, activas e inactivas, por `precio`, `nombre`, `id`; 404
  `Platillo no encontrado`); `PUT /api/r/{slug}/variantes/{id}` (campos del alta; 400 → 404 `Variante no encontrada`, también si
  su platillo no está disponible → 409 excluyendo su id); `PUT /api/r/{slug}/variantes/{id}/estado` con `{ activa }` (sin `activa`
  → 400 `El estado es obligatorio`; desactivar la única activa se permite; la inactiva conserva nombre y SKU reservados).
- **EliminarVarianteCommand / UnicaVarianteException** (007/RF-09..RF-11, RF-13): `DELETE /api/r/{slug}/variantes/{id}` → 204 (borrado
  lógico; libera nombre y SKU); si es la única variante no eliminada del platillo lanza `UnicaVarianteException` → 409 `Conflicto`
  `No se puede eliminar la única variante del platillo` (sin `errors`); 404 `Variante no encontrada`. `EliminarPlatilloHandler` elimina
  también las variantes del platillo con la misma fecha y un solo guardado.
- **CrearPlatilloCommand(CategoriaId, Datos, Precio?)** (007/RF-01): el alta de platillo exige `precio` (número JSON estricto;
  `CrearPlatilloValidator` lo valida con `PrecioVariante.Errores` bajo la clave `precio`) y crea junto al platillo su
  `Variante.Regular` con ese precio en un solo guardado. Orden de errores intacto: 400 → 404 categoría → 400 inactiva → 409.
  `PlatilloDto` no cambia.
- **GrupoModificadores / DatosGrupoModificadores** (009/RF-02, RF-04, RF-07): `Restaurante.Domain.Menu.GrupoModificadores` es un
  grupo reutilizable con `Nombre` (1–24 tras `Trim()`; `NombreNormalizado` con `Trim().ToLowerInvariant()`), `Minimo`, `Maximo`
  y `Activo` (empieza en `true`). `Crear(restauranteId, datos, creadoEn)` / `Editar(datos)` validan todo antes de asignar y
  lanzan `ArgumentException`; `Eliminar` marca `EliminadaEn` (`eliminada_en`, como `Platillo`; el diseño decía `EliminadoEn`,
  pero `IEliminable` exige `EliminadaEn`). `EsObligatorio => Minimo > 0`.
- **Regla de selección / ReglaSeleccion**: `ReglaSeleccion.Errores(int? minimo, int? maximo)` es la única fuente de la regla
  (`minimo` 0–10, `maximo` 1–10, `minimo <= maximo`) y devuelve mensajes por campo `minimo`/`maximo`; `El mínimo no puede ser
  mayor que el máximo` sólo si ambos están en rango. `Tope = 10`.
- **Vínculo de grupo** (009/RF-10): `GrupoPlatillo` (`GrupoId`, `PlatilloId`) y `GrupoVariante` (`GrupoId`, `VarianteId`), con
  `RestauranteId` y `VinculadoEn`; se crean con `Crear(restauranteId, grupoId, destinoId, vinculadoEn)`.
- **GrupoModificadoresDto / DatosGrupoDto / CrearGrupoCommand / ListarGruposQuery** (009/RF-01..RF-04, RF-18):
  `GrupoModificadoresDto(Id, Nombre, Minimo, Maximo, EsObligatorio, Activo, PlatillosQueLoUsan)`; `DatosGrupoDto(Nombre?, Minimo?,
  Maximo?)` + `ValidadorDatosGrupo` (claves planas `nombre`, `minimo`, `maximo`; la regla sale de `ReglaSeleccion.Errores` y el 400
  trae todos los campos con error). `POST /api/r/{slug}/grupos-modificadores` (`{ nombre, minimo, maximo }`, sólo
  `administrador_general`; `minimo`/`maximo` sólo enteros JSON) → 201 + `Location: /api/r/{slug}/grupos-modificadores/{id}`;
  400 antes que 409 `nombre: ["Ya existe un grupo con ese nombre"]`. `GET` → 200 con el catálogo por `nombre` e `id`, sin paginar.
- **EditarGrupoCommand / CambiarEstadoGrupoCommand / EliminarGrupoCommand / GrupoDelContexto** (009/RF-05..RF-09):
  `PUT .../grupos-modificadores/{id}` (mismo cuerpo que el alta) → 200 con `platillosQueLoUsan`; orden 400 → 404 `Grupo no
  encontrado` → 409 `nombre` (`ComprobadorUnicidadGrupo`, compartido con el alta; el propio grupo no cuenta). `PUT .../{id}/estado`
  (`{ activo }`; falta → 400 `El estado es obligatorio`) no toca los vínculos. `DELETE .../{id}` → 204 (borrado lógico, libera el
  nombre); 404 primero y, si `TieneVinculosAsync`, 409 `El grupo está en uso: desvincúlalo primero o desactívalo`.
  `GrupoDelContexto.ObtenerAsync` lanza `NoEncontradoException` si el grupo no está vigente en el restaurante.
- **platillosQueLoUsan**: platillos distintos y no eliminados que usan el grupo, directo o por una variante no eliminada; un
  platillo por dos rutas cuenta 1 (`GrupoConUso.PlatillosQueLoUsan`).
- **opcionesActivas / completo** (011/RF-13): `opcionesActivas` cuenta las opciones activas y no eliminadas del grupo
  (`GrupoConUso.OpcionesActivas`); `completo` = `GrupoCompleto.Es(grupo, opcionesActivas)`. Salen en todo `GrupoModificadoresDto`
  (catálogo, crear, editar, estado y grupos de platillo o variante).
- **VincularGrupoAPlatilloCommand / VincularGrupoAVarianteCommand / DesvincularGrupoDePlatilloCommand / DesvincularGrupoDeVarianteCommand**
  (009/RF-10..RF-14, RF-18): `ModificadoresMenuController` (`api/r/{slug}`, sólo `administrador_general`). `POST
  platillos/{id}/grupos-modificadores` y `POST variantes/{id}/grupos-modificadores` (cuerpo `VinculoPeticion { grupoId }`) → 201 sin
  cuerpo; `DELETE` de los mismos recursos con `/{grupoId}` → 204. Orden al vincular: 400 `El grupo es obligatorio`
  (`VinculoPeticionValidator`; ausente o `Guid.Empty`) → 404 destino (platillo no eliminado) → 404 `Grupo no encontrado` (un grupo
  inactivo sí se vincula) → 409 `El grupo ya está vinculado` → (variante) 409 `El grupo ya aplica a todo el platillo`. Vincular al
  platillo absorbe los `GrupoVariante` del mismo grupo en sus variantes no eliminadas, en un solo guardado. Desvincular: 404
  destino → 404 `Vínculo no encontrado`.
- **GruposDePlatilloDto / GruposDeVarianteDto / ObtenerGruposDePlatilloQuery / ObtenerGruposDeVarianteQuery** (009/RF-15..RF-17):
  `GET platillos/{id}/grupos-modificadores` → 200 `{ platillo: GrupoModificadoresDto[], variantes: [{ varianteId, nombre, grupos }] }`
  (variantes en el orden de 007/RF-05, `grupos: []` si no tienen); `GET variantes/{id}/grupos-modificadores` → 200 con los grupos
  efectivos (primero los del platillo, después los propios). 404 `Platillo no encontrado` / `Variante no encontrada`. Sin N+1:
  `ListarDePlatilloAsync` + `ListarDeVariantesAsync(ids)`. `EliminarPlatilloHandler` y `EliminarVarianteHandler` quitan los vínculos
  (lecturas `…ParaModificarAsync` con seguimiento) en el mismo guardado que la eliminación.
- **Agotado / marca de agotado / variantes ofrecidas** (010/RF-02, RF-03, RF-06): `PlatilloAgotado` y `VarianteAgotada`
  (`IEntidadDeSucursal`: restaurante, sucursal, platillo o variante, `MarcadoEn`, `MarcadoPor`; `Crear(restauranteId, sucursalId,
  destinoId, marcadoPor, marcadoEn)`); sin marca = disponible, y el agotado es por sucursal. `VariantesOfrecidas.De(categoria,
  platillo, variantes, platilloAgotado, variantesAgotadas)`: las de `VariantesALaVenta.De` sin las agotadas; ninguna si el
  platillo está agotado.
- **Opción de modificador / DatosOpcionModificador** (011/RF-02, RF-08): `Restaurante.Domain.Menu.OpcionModificador` es una opción
  de un grupo de modificadores: `GrupoId`, `Nombre` (1–24 tras `Trim()`; `NombreNormalizado` con `Trim().ToLowerInvariant()`),
  `PrecioExtra`, `Orden` (≥ 1) y `Activa` (empieza en `true`). `Crear`/`Editar(DatosOpcionModificador(Nombre, PrecioExtra, Orden))`
  validan todo antes de asignar y lanzan `ArgumentException`; `Eliminar` marca `EliminadaEn` y conserva los datos.
- **Costo extra / PrecioExtra**: `decimal` de 0.00 a 99,999.99 con hasta 2 decimales, sin redondear. `PrecioExtra.Errores(decimal?)`
  es la única fuente de los mensajes (`El costo extra es obligatorio|no puede ser negativo|no puede superar 99,999.99|debe tener como
  máximo 2 decimales`).
- **Grupo completo o incompleto** (011/RF-12): completo si tiene al menos máx(mínimo, 1) opciones activas; `GrupoCompleto.Es(grupo,
  opcionesActivas)`. Un grupo incompleto no se muestra a los clientes.
- **OpcionDto / DatosOpcionDto / CrearOpcionCommand / ListarOpcionesQuery** (011/RF-01..RF-05, RF-11): `OpcionDto(Id, GrupoId,
  Nombre, PrecioExtra, Orden, Activa)`; `DatosOpcionDto(Nombre?, PrecioExtra?, Orden?)` + `ValidadorDatosOpcion` (claves planas
  `nombre`, `precioExtra`, `orden`; el costo sale de `PrecioExtra.Errores`). `POST /api/r/{slug}/grupos-modificadores/{grupoId}/opciones`
  (`{ nombre, precioExtra, orden }`, sólo `administrador_general`; `precioExtra`/`orden` sólo números JSON) → 201 + `Location:
  /api/r/{slug}/opciones/{id}`; orden 400 → 404 `Grupo no encontrado` → 409 `nombre: ["Ya existe una opción con ese nombre en este
  grupo"]` (`ComprobadorUnicidadOpcion`). `GET` → 200 sin paginar, por `orden`, `nombre` e `id`, con activas e inactivas.
- **EditarOpcionCommand / CambiarEstadoOpcionCommand / EliminarOpcionCommand / OpcionDelContexto** (011/RF-06..RF-11, solo
  `administrador_general`): `PUT /api/r/{slug}/opciones/{id}` (mismo cuerpo que el alta) → 200 `OpcionDto`, 400 → 404 → 409 `nombre` sin
  contar la propia opción; `PUT .../opciones/{id}/estado` (`{ activa }`, ausente/`null` → 400 `El estado es obligatorio`, texto → 400 en
  `activa`) → 200; `DELETE .../opciones/{id}` → 204 (borrado lógico, libera el nombre). `OpcionDelContexto` da 404 `Opción no encontrada`
  si no existe, está eliminada, su grupo está eliminado o es de otro restaurante. `EliminarGrupoHandler` elimina también las opciones del
  grupo (011/RF-10, mismo guardado).

## TipoPlatilloPublico

`TipoPlatilloPublico` (Domain/Menu, 012/RF-02 y RF-03) decide cómo se muestra un platillo en el menú público.
`De(variantesOfrecidas, hayGruposVisibles)` devuelve `null` sin variantes ofrecidas, `Simple(VarianteId, Precio)` con una sola variante
y sin grupos visibles, y `Configurable(PrecioDesde)` en los demás casos. Platillo simple: se pide tal cual. Platillo configurable:
varias variantes o grupos visibles. Precio desde: el menor precio de las variantes ofrecidas.

## MenuPublicoDto

`GET /api/r/{slug}/s/{sucursal}/menu` (`MenuPublicoController`, anónimo, 012/RF-01..RF-05) devuelve `MenuPublicoDto(Categorias)`:
categorías `{ id, nombre, platillos }` con platillos `{ id, nombre, descripcion, tipo, varianteId, precio, precioDesde }`. `tipo`
`simple` lleva `varianteId` y `precio`; `configurable` lleva `precioDesde`. El handler hace seis lecturas fijas, ordena por orden, nombre
ordinal e id y omite lo agotado en la sucursal y las categorías vacías. Desde la 013 (RF-01..RF-03) un `configurable` añade `ingredientes`,
`grupos` `{ id, nombre, minimo, maximo, esObligatorio, opciones: [{ id, nombre, precioExtra }] }` y `variantes` `{ id, nombre, precio, grupos }`
(las ofrecidas); en los `simple` van `null`. No expone `orden`, `sku`, `agotado`, `activa` ni `activo`.
Restaurante o sucursal no disponibles: 404.

## Aviso de privacidad (AvisoPrivacidad, ResponsableAviso, SeccionAviso, ValidadorAvisoPrivacidad)
Dominio (`Restaurante.Domain.Privacidad`), 014/RF-02. `AvisoPrivacidad(Version, FechaActualizacion, Titulo, Responsable, Secciones,
TextoConsentimiento, TextoBienvenidaWhatsApp)` con `ResponsableAviso(RazonSocial, NombreComercial, Domicilio, CorreoContacto,
TelefonoContacto)` y `SeccionAviso(Titulo, Parrafos)`; todos los campos son anulables (el archivo JSON puede venir incompleto).
`ValidadorAvisoPrivacidad.Errores(aviso)` es pura y devuelve `"campo: motivo"` (p. ej. `responsable.razonSocial: es obligatorio`,
`secciones[0].parrafos: ...`): obligatorios con texto no vacío tras `Trim`, `fechaActualizacion` `AAAA-MM-DD` válida, al menos una sección
con título y un párrafo no vacío; `nombreComercial` y `telefonoContacto` opcionales; `null` → `aviso: es obligatorio`.

## Versión del aviso (AvisoPrivacidad.Version)
Texto libre obligatorio que identifica la edición vigente del aviso de un restaurante; la 015 la guardará con el consentimiento del pedido.

## AvisoPrivacidadDto / ObtenerAvisoPrivacidadQuery
014/RF-05, RF-06. `GET /api/r/{slug}/aviso-privacidad` anónimo: `{ version, fechaActualizacion, titulo, responsable { razonSocial,
nombreComercial, domicilio, correoContacto, telefonoContacto }, secciones [{ titulo, parrafos }], textoConsentimiento,
textoBienvenidaWhatsApp }`; los opcionales del responsable vacíos o en blanco → `null`. 404 `Restaurante no disponible` (middleware) o
`Aviso de privacidad no disponible` (`MensajesPrivacidad.NoDisponible`, `NoEncontradoException`).

## Pedido web / Cliente / Teléfono E.164
015. Pedido web: pedido enviado desde el menú público de una sucursal; estado inicial `PendienteConfirmacion`. Cliente: nombre + teléfono.
`NombreCliente` (RF-02, `Restaurante.Domain.Pedidos`): `Trim`, 3–80 caracteres, `^[\p{L}][\p{L}\s'’-]*$`; `Errores(string?)` devuelve los
mensajes (`El nombre debe tener al menos 3 caracteres` / `no puede superar 80 caracteres` / `sólo puede tener letras, espacios, apóstrofo
y guion`) y `Normalizar` recorta o lanza. `TelefonoMexico.Normalizar` (RF-03): quita espacios, guiones y paréntesis; 10 dígitos →
`+52`+dígitos (E.164), si no `null` (`El teléfono debe tener 10 dígitos`).
`Pedido` (RF-05, `Restaurante.Domain.Pedidos`, `IEntidadDeSucursal`): `Crear` exige ≥1 línea y nombre/teléfono normalizados (`ArgumentException`), copia
nombres y precios en `LineaPedido`/`OpcionLineaPedido`, `Total` = Σ subtotales, `Estado` = `PendienteConfirmacion` (`EstadoPedido`: + `Confirmada`,
`EnPreparacion`, `ListaParaEntrega`, `Entregada`, `Expirada`, `Cancelada`); `CanalPedido` = `Web`/`WhatsAppBot`. `Consentimiento` (RF-09): pedido,
teléfono E.164, versión del aviso, canal, fecha. `MargenCierre.Acepta(abiertaAhora, abiertaHaceMargen)` (RF-11): `Margen` = 30 min; abierta ahora o hace 30 min.
`NombreCliente` normaliza a Unicode FormC antes de validar (un nombre NFD con marcas combinantes se acepta).
Registro (`Application/Features/Pedidos/RegistrarPedidoWeb/`, 015/RF-01..RF-12): `RegistrarPedidoWebCommand(Slug, Nombre, Telefono, Consentimiento,
ClaveIdempotencia, TotalVisto, Lineas)` → `RegistroPedidoResultado(PedidoRegistradoDto{Id,Numero,Estado,Total,CodigoEnviado,CodigoPrueba}, Creado)`; `ValidadorRegistrarPedidoWeb`
(forma, RF-02/RF-08, líneas repetidas); `RegistrarPedidoWebHandler` (orden: sucursal 404 → idempotencia (sin enviar código) → margen de cierre 409 →
aviso 409 → límite por teléfono 429 (016) → `ValidadorPedido` 409 → transacción número+pedido+consentimiento+verificación → envío del código;
`PedidoDuplicadoException` → pedido existente, como la repetición); `ConstructorMenuOfrecido` (lecturas fijas del
menú público → `MenuOfrecido`); `PedidoCambiadoException(Cambios, Total)` → 409 `El pedido cambió` con `cambios` y `total`; `MensajesPedido`. `totalVisto` se ignora.

## Envío real por WhatsApp (feature 031)
`EnviadorWhatsAppCloud` (Infrastructure, `IEnviadorWhatsApp`): plantillas de Meta `es_MX` `codigo_pedido` (código en `body` y botón `url` 0),
`orden_lista` (nombre, número) y `pedido_cancelado` (número, motivo), con los textos limpiados (`LimpiadorParametrosPlantilla`; un motivo vacío tras limpiarlo va como «Sin detalle»). Sin `PhoneNumberId`
o con fallo → `false` y log `Warning` (sucursal, teléfono enmascarado, plantilla, código de Meta).
`MensajeroWhatsAppCloud` (Infrastructure, `IMensajeroWhatsApp`): respuestas del bot por la Cloud API con el JSON de
`SerializadorMensajeWhatsApp`, sin buzón; no propaga errores (salvo cancelación pedida) y el log `Warning` lleva sucursal, teléfono
enmascarado, tipo (`text`/`list`/`button`) y código de Meta.
**`WHATSAPP_ACCESS_TOKEN`** (secreto, opcional): token de acceso de la Cloud API. Con valor se registran el enviador y el mensajero reales;
sin él o vacío, los simulados (`EnviadorWhatsAppRegistro`, `MensajeroWhatsAppBuzon`). Se elige al arrancar. Guía: `docs/guias/whatsapp-meta.md`.
**`PhoneNumberId`**: identificador que Meta asigna al número de WhatsApp de una sucursal; se captura al editarla y sin él no se envía nada.

## Código de confirmación / Modo de pruebas
016. Código de confirmación (RF-01): 4 dígitos criptográficos (`CodigoVerificacion`); sólo su hash con sal vive en `VerificacionPedido` (vence a los
10 min, nunca después de `Pedido.LimiteConfirmacion`). Se crea en la transacción del registro y se envía después, desde `Sucursal.WhatsApp`, con
el aviso `AvisoWhatsApp.CodigoPedido(codigo)`; texto simulado: `{codigo} es tu código de verificación. Este código caduca en 10 minutos.` (031).
`IEnviadorWhatsApp.EnviarAsync(origen, telefonoCliente, aviso, ct) → bool` (Application; puede lanzar), con `OrigenWhatsApp(SucursalId, NumeroVisible, PhoneNumberId)` (`De(sucursal)`)
y `AvisoWhatsApp` = `CodigoPedido` | `OrdenLista(nombre, numero)` | `PedidoCancelado(numero, motivo)` (`Features/WhatsApp/Avisos/`); `EnviadorWhatsAppRegistro` (Infrastructure,
simulado, sin `WHATSAPP_ACCESS_TOKEN`): log `Information` con sucursal, teléfono enmascarado (`•••` + 4 últimos dígitos) y longitud del texto, nunca el texto ni el código (019), devuelve `true`; con `WHATSAPP_MODO_PRUEBAS` apagado y sin token el código no se puede leer en ningún sitio (con token llega al WhatsApp del cliente). `ServicioCodigoPedido` (`Features/Pedidos/Verificacion/`):
`EnviarAsync(pedido, codigo, verificacion)` (excepción → `false`; log de error sin el código; anota `EnvioCodigo` y `RegistrarEnvio(exito)` en un
guardado aparte; `ConflictoConcurrenciaException` → log y se ignora) y `ComprobarLimiteAsync(telefono, ahora)` (RF-11: `LimiteEnvios` = 5 envíos con
éxito por teléfono y restaurante en `Ventana` = 60 min → `DemasiadasSolicitudesException` → 429 `Demasiadas solicitudes`,
`MensajesVerificacion.DemasiadosCodigos`). Respuesta repetida (RF-02): sin código nuevo ni envío ni 429; `codigoEnviado = !UltimoEnvioFallido`.
Modo de pruebas (RF-04): `OpcionesVerificacion(ModoPruebas)` ← `WHATSAPP_MODO_PRUEBAS` (`true`, sin distinguir mayúsculas; otro valor o ausente →
apagado; `ResultadoConfiguracion.ModoPruebasWhatsApp`, `AddApplicationServices(opciones)`); con él, `codigoPrueba` en claro en las respuestas que
generan código; apagado, `PedidoRegistradoRespuesta` (WebApi) lo omite del JSON (`JsonIgnore` `WhenWritingNull`).
Expiración (RF-12): `ExpirarPedidosPendientesCommand → int` → `ExpirarPendientesAsync(ahora − Pedido.PlazoConfirmacion)` (sólo `Web` pendientes,
`CreadoEn < límite`, todos los restaurantes); `ServicioExpiracionPedidos` (WebApi, `BackgroundService`, `Periodo` = 60 s, ámbito por vuelta, el
fallo de una vuelta se registra y no lo detiene).
- **TableroCocinaDto / TableroCajaDto** (017/RF-01, RF-02, RF-03, RF-10, RF-11): `GET /api/r/{slug}/s/{sucursal}/tablero/cocina` →
  `{ zonaHoraria, pedidos: [{ id, numero, canal, estado, creadoEn, lineas: [{ cantidad, nombrePlatillo, nombreVariante, opciones: [{ nombreGrupo,
  nombreOpcion }] }] }] }` (pedidos `Confirmada` y `EnPreparacion`; administradores y cocinero, cajero 403) y `GET …/tablero/caja` →
  `{ zonaHoraria, pedidos: [{ id, numero, canal, estado, creadoEn, nombreCliente, telefonoCliente, total, pagado, pagadoEn, avisoListaFallido }] }` (`Confirmada`,
  `EnPreparacion`, `ListaParaEntrega`; administradores y cajero, cocinero 403). Orden por `creadoEn` ascendente y sin acotar por día; `canal` y
  `estado` como nombre del enum; 401 sin token y 404 `Sucursal no disponible` si la sucursal no es del personal.
- **TableroHub / PedidoCambio** (017/RF-18, RF-19, RF-20, RNF-02, RNF-03): hub SignalR en `/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`
  (roles `administrador_general`, `administrador_sucursal`, `cocinero`, `cajero`; 401 sin token, 403 otro rol, 404 sucursal ajena), grupo
  `"{restauranteId}:{sucursalId}"`, sin métodos de cliente. Evento `PedidoCambio` `{ pedidoId, tipo: "nuevo" | "actualizado" }`, sin datos del
  pedido. `INotificadorTablero` (`TipoCambioTablero { Nuevo, Actualizado }`) → `NotificadorTableroSignalR`, nunca lanza (registra el id del pedido).
  Confirmar un pedido web pendiente avisa `nuevo`. `?access_token=` sólo vale en la ruta del hub. `SucursalFijada` lleva la sucursal al hub por
  `HttpContext.Items`.
- **Cancelación** (018/RF-04..RF-08, RF-15, RF-16, RNF-05): `Pedido` → `Cancelada` con `CanceladoEn`, `CanceladoPorUsuarioId` (nulo si fue el
  cliente) y `MotivoCancelacion`; conserva `Pagado`. Caja: `POST …/tablero/pedidos/{id}/cancelacion` `{ motivo, detalle }` (administradores y
  cajero; cocinero 403, sin token 401) sobre `Confirmada`/`EnPreparacion` → `{ id, estado, pagado, avisoEnviado }` y WhatsApp `Tu pedido
  #{numero} fue cancelado. Motivo: {motivo}.`; otro estado 400 `El pedido no se puede pasar de {estado} a Cancelada`; 404 `Pedido no
  encontrado`; 409 `El pedido cambió. Actualiza el tablero`. Cliente: `POST …/pedidos/{id}/cancelacion` anónimo, sin cuerpo, sólo
  `PendienteConfirmacion` vigente → el DTO de `GET pedidos/{id}`; 409 `Este pedido ya no se puede cancelar` / `Tu pedido expiró. Vuelve a
  hacerlo` / `Inténtalo de nuevo`. Contra la expiración masiva (`ExecuteUpdate`) gana quien guarda primero por `xmin`.
- **Motivo de cancelación** (018/RF-04, RF-06): `MotivoCancelacion` (`IngredienteAgotado`, `PedidoCliente`, `Duplicado`, `SucursalNoAtiende`,
  `Otro`) llega como texto exacto del enum (`CancelacionPeticion.MotivoComoEnum`: ausente → nulo, desconocido → valor fuera del enum; ambos los
  rechaza el validador con 400 en `motivo`). Textos guardados (`TextosMotivoCancelacion`): `Se agotó un ingrediente`, `El cliente lo pidió`,
  `Pedido duplicado`, `La sucursal no puede atenderlo` y, con `Otro`, el `detalle` recortado (1–200). Cliente: `Cancelado por el cliente`.
- **Aviso de orden lista** (020/RF-01, RF-04): al marcar Lista (`POST …/tablero/pedidos/{id}/lista`) y sólo si el pedido cambió, el cliente recibe
  por WhatsApp, desde el número de la sucursal, `¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a recogerla.`
  (`MensajeLista.Texto(nombre, numero)`). Un doble clic envía un solo mensaje; la respuesta a Cocina es la de 017 aunque el envío falle.
- **Aviso de lista fallido** (020/RF-05, RF-06): `Pedido.AvisoListaFallido` (columna `aviso_lista_fallido`, falso por defecto) se enciende si el
  envío devuelve `false`, lanza o no se encuentra la sucursal del pedido, mediante `AccionTablero.MarcarAsync(id, marca)` (con un reintento, aviso `actualizado`, sin lanzar nunca; un
  fallo se registra sólo con el id). `GET …/tablero/caja` lo devuelve como `avisoListaFallido`; Caja muestra `⚠ No se pudo avisar por WhatsApp —
  vocear al cliente` sólo en `ListaParaEntrega`.
- **Impresora** (021/RF-01 a RF-08): teléfono con la app de impresión registrado en una sucursal (`DispositivoImpresion`): nombre (1–60, único entre
  las activas de la sucursal sin distinguir mayúsculas), ancho 58 u 80 y estaciones. API `api/r/{slug}/s/{sucursal}/impresoras` (`GET`, `POST` 201 con
  `Location`, `PUT /{id}`, `POST /{id}/codigo`, `DELETE /{id}` 204 con baja lógica) para administrador general y de sucursal; otra sucursal → 404.
- **Estación**: `Mostrador` o `Cocina` (`EstacionImpresion`); una impresora atiende una o ambas y el JSON las lista siempre en ese orden.
- **Código de vinculación**: 32 bytes aleatorios en base64url sin relleno (43 caracteres); sólo se guarda su huella SHA-256 hexadecimal minúscula (64).
  Se devuelve en claro (`ImpresoraConCodigoDto.codigoVinculacion`) sólo al crear y al regenerar; `GET` y `PUT` nunca lo incluyen; nunca en logs.
- **Trabajo de impresión** (021/RF-10 a RF-18): ticket de un pedido confirmado para una estación (`TrabajoImpresion`, un original por pedido y estación; además puede haber
  reimpresiones (030)):
  `Pendiente` → `Enviado` → `Impreso` o `Fallido` (vuelve a estar disponible), o `Descartado` (pedido cancelado), con `intentos`. El teléfono lista los disponibles de sus estaciones en
  `GET api/r/{slug}/s/{sucursal}/impresion/trabajos` (`TrabajoImpresionDto { id, pedidoId, numeroOrden, estacion, estado, intentos }`), autenticado sólo con
  la cabecera `X-Codigo-Dispositivo` (esquema `Dispositivo`; si no, 401 "Dispositivo no autorizado"); trabajo de otra sucursal o estación ajena → 404.
- **Reclamo**: `POST …/trabajos/{id}/reclamo` deja el trabajo `Enviado` a nombre del teléfono durante `VigenciaReclamo` (2 min) y suma un intento;
  repetido → igual; de otro vigente, impreso o perdido por concurrencia → 409 "El trabajo ya lo tomó otro dispositivo.". `POST …/{id}/resultado`
  `{ impreso }` → `Impreso`/`Fallido`; sin reclamo propio → 409 "El trabajo no está reclamado por este dispositivo.".
- **Reimpresión** (030): un trabajo de impresión nuevo que repite el ticket de un pedido para una sola estación, marcado `EsReimpresion` y con
  `SolicitadoPorUsuarioId` (quién la pidió). `EstaEsperando` es cierto en `Pendiente` o `Enviado` (reclamo vigente o vencido) y falso en `Fallido`,
  `Impreso` y `Descartado`. La base admite un solo original y un solo trabajo `Pendiente`, `Enviado` o `Fallido` por pedido y estación (columnas
  `es_reimpresion` y `solicitado_por_usuario_id`; índices parciales `ix_trabajos_impresion_pedido_estacion` e
  `ix_trabajos_impresion_pedido_estacion_esperando`; el choque con este último es `TrabajoEsperandoException`).
  Sólo se pide de un pedido `Confirmada`, `EnPreparacion` o `ListaParaEntrega`, con una impresora activa para la estación; el cocinero sólo la de Cocina.
  API: `POST …/tablero/pedidos/{id}/reimpresion` `{ "estacion": "Mostrador" | "Cocina" }` (administradores, cajero y cocinero; sin token 401) →
  `{ trabajoId, pedidoId, estacion }`. Errores: 400 en `estacion` (ausente o desconocida); 400 `Este pedido ya no se puede reimprimir`; 403 cocinero
  pidiendo `Mostrador`; 404 `Pedido no encontrado`; 409 `No hay una impresora activa para {estación} en esta sucursal`, `El ticket de {estación} falló:
  reintenta desde el teléfono de impresión` o `Ya hay un ticket de {estación} esperando impresión`.
- **Ticket** (022/RF-01 a RF-10): comprobante de un trabajo de impresión para una estación, armado por `GeneradorTicket` al reclamar (no se guarda ni se
  registra, Art. 1.5). Mostrador: cuenta con precios, `TOTAL`, `IVA incluido: $X` (total × 16/116, 2 decimales) y `Pago al recoger en caja`; Cocina: sin `$`.
  Cabecera con sucursal, estación, `ORDEN #N`, canal, fecha local `dd/MM/yyyy HH:mm` y `Cliente: <nombre>`. En una reimpresión (030/RF-18) lleva además, centrada justo bajo la
  estación, `REIMPRESIÓN dd/MM/yyyy HH:mm` (hora en que se pidió, en la zona de la sucursal). 32 columnas en 58 mm, 48 en 80 mm.
- **ESC/POS**: comandos de las impresoras térmicas. `CodificadorEscPos` emite `1B 40` + `1B 74 13` al inicio, `0A` por renglón y `1D 56 42 03` al final;
  el reclamo los devuelve en `TrabajoReclamadoDto.ticket` (base64 estándar).
- **Página de códigos**: tabla byte → carácter de la impresora; el ticket usa CP858 (igual que ASCII en 0x20–0x7E). Lo no representable sale como un `?`
  por carácter (un emoji es un solo `?`); el texto se normaliza a NFC antes de codificar.
- **Trabajo descartado**: `EstadoTrabajoImpresion.Descartado`, por cancelación del pedido antes de imprimir. Reclamarlo → 409 "El pedido de este trabajo
  fue cancelado."; la cola no lo muestra.
- **Webhook de WhatsApp** (023): `GET`/`POST /api/whatsapp/webhook`, anónimo. `GET` verifica con `WHATSAPP_VERIFY_TOKEN` y devuelve el `hub.challenge`; `POST`
  exige `X-Hub-Signature-256` (HMAC-SHA256 con `WHATSAPP_APP_SECRET` sobre los bytes exactos, máx. 1 MB), guarda en la bandeja y responde 200 sin procesar.
  Sin las dos variables responde 404.
- **Bandeja de entrada** (WhatsApp, 023): mensajes recibidos por el webhook (`Pendiente`/`Procesado`/`Fallido`), atendidos cada 2 s en orden por conversación.
- **Buzón simulado** (WhatsApp, 023): mensajes salientes del bot guardados con el JSON de la Cloud API (24 h); sólo sin `WHATSAPP_ACCESS_TOKEN` (031). Se consulta con
  `GET /api/pruebas/whatsapp/mensajes?telefono=` sólo con `WHATSAPP_MODO_PRUEBAS=true`.
- **Conversación** (WhatsApp, 023): contexto de un cliente con una sucursal, vigente < 30 min desde su última actividad.
- **Baja de avisos** (WhatsApp, 023): el cliente que escribe `BAJA` deja de recibir avisos de la sucursal hasta que haga otro pedido.
- **`WEB_PUBLIC_URL`**: URL pública de la web para el aviso de privacidad del bot; si falta, el primer origen de `CORS_ALLOWED_ORIGINS`.
- **Carrito de WhatsApp** (024): pedido en construcción de un teléfono con una sucursal (`CarritoWhatsApp` + líneas). Se agrega desde el detalle del platillo con
  `Agregar` (`agr:`), eligiendo variante (`var:`, lista de máx. 10) y cantidad (`cant:{variante}:{n}` o un número escrito del 1 al 99). Tope de 99 por línea y
  20 líneas; caduca a las 2 h del último cambio. `CARRITO`/`Ver carrito` lo muestran, `TERMINAR` inicia el cierre (025) y `CANCELAR` lo vacía.
- **Cierre por WhatsApp** (025): `Terminar pedido` pide el nombre (botón `Usar {nombre}`, id `usar-nombre`, si hay uno recordado), muestra el **resumen final** y, al tocar
  `Confirmar pedido` (id `confirmar:{carritoId:N}:{version}`), registra el pedido `Confirmada` con canal `WhatsAppBot` y envía el ticket «✅ Pedido #N confirmado». Llega a Caja
  con la etiqueta «WhatsApp». Máximo 3 pedidos por hora por teléfono; margen de 30 min antes del cierre de la sucursal.
- **Resumen final** (WhatsApp, 025): texto `🧾 Tu pedido en {sucursal}:` con líneas, `Total`, `IVA incluido`, `Pago al recoger en caja.`, nombre y aviso de privacidad, más un mensaje
  de botones `Confirmar pedido` · `Agregar más` · `Editar carrito` (desde la 027). Lleva una versión (`VersionResumen`): el «Confirmar» de un resumen anterior ya no está vigente.
- **Elección de opciones por WhatsApp** (026): tras el tamaño, el bot pregunta los grupos de modificadores uno por uno (lista con el cuerpo `{grupo}: {regla}`, botón `Ver opciones`). Un toque elige una
  opción (`opc:{opcionId:N}`); `✅ Listo`/`Ninguno` (`opc-listo:{grupoId:N}`), `↩️ Volver a elegir` (`opc-rehacer:{grupoId:N}`) y `Ver más ▸`/`⬅ Volver al inicio` (`opcs:{grupoId:N}:{pagina}`) son filas de control que llevan el grupo de su lista: un toque de una lista anterior (doble toque o reentrega) sólo reenvía el grupo en curso. Al terminar pregunta la cantidad y
  agrega la línea con sus opciones. La elección en curso vive en `ConversacionWhatsApp` (`GrupoEnCurso`, `OpcionesElegidas`) y caduca como la espera de cantidad; si ya terminó, «Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.».
- **Línea con opciones** (WhatsApp, 026): línea del carrito identificada por variante + conjunto de opciones (`OpcionIds` en orden canónico). Se muestra con una fila `   + {opción}` por opción en el carrito, el resumen final y el ticket.
- **Edición del carrito por WhatsApp** (027): `Editar carrito` (id `editar`, en el resumen del carrito y en el resumen final) manda la lista de líneas (`edl:{lineaId:N}`, páginas `edls:{pagina}`); al tocar una, el detalle
  ofrece `Quitar` (`qtl:{lineaId:N}`), `Cambiar cantidad` (`cql:{lineaId:N}`) y `Volver al carrito` (`carrito`). Cambiar cantidad espera un número escrito (`ConversacionWhatsApp.LineaEnEspera`, columna `linea_en_espera`):
  1–99 cambia la cantidad, 0 pide confirmar con `Sí, quitar` (`sqt:{lineaId:N}`) / `No` (`carrito`) y otro texto repite «Escribe un número del 0 al 99.». Tras cada cambio el bot manda el aviso y el resumen del carrito
  (o «Tu carrito está vacío.» + categorías) y reinicia el cierre de la 025: el `Confirmar pedido` de un resumen anterior ya no está vigente. El resumen del carrito lleva `Agregar más` · `Editar carrito` · `Terminar pedido` y el
  final `Confirmar pedido` · `Agregar más` · `Editar carrito`.
- **App de impresión** (028): app Android (`apps/android/`) del teléfono de la sucursal; escucha los pedidos nuevos, reclama los trabajos de impresión del servidor y manda los tickets a la impresora
  Bluetooth. En 03a funcionaba sólo en primer plano; desde la 029 (03b) imprime desde el servicio de impresión.
- **Servicio de impresión** (029): servicio en primer plano de la app (`ServicioImpresion`) que mantiene la conexión y la cola mientras hay vinculación, también con la pantalla apagada, la app cerrada o tras reiniciar el
  teléfono. Muestra la notificación fija y la alarma.
- **Ticket retenido** (029): trabajo que la app no reclama porque la impresora no está disponible o no tiene papel; sigue `Pendiente` en el servidor y se imprime solo al volver la impresora.
- **Alarma de impresión** (029): aviso sonoro (volumen de alarma, en bucle) y visual cuando hay tickets retenidos, trabajos con fallo o más de 2 minutos sin conexión con el servidor. «Silenciar» calla el sonido 5 minutos.
- **Registro de fallos** (029): últimos 200 eventos de impresora y conexión guardados en el teléfono y visibles en la pantalla «Registro». No se envía al servidor.
- **Vinculación** (028): datos que enlazan el teléfono con una sucursal (servidor, restaurante, sucursal y código de 43 caracteres del backoffice, que se muestra una sola vez). Se guarda cifrada;
  un 401 del servidor la borra y la app vuelve a «Vincular» con un aviso. «Desvincular» la borra pero conserva la impresora Activa.
- **Impresora Activa** (028): la impresora Bluetooth emparejada que eligió el usuario y a la que va toda la impresión. Sin ella la app muestra «Elige una impresora para imprimir» y no imprime.
- **SPP** (028): Serial Port Profile; canal serie sobre Bluetooth clásico (RFCOMM, UUID `00001101-0000-1000-8000-00805F9B34FB`) con el que la app manda los bytes ESC/POS a la impresora.
- **Ciclo de la cola** (028): una pasada del `ProcesadorCola`: lista los trabajos del servidor, reclama e imprime los `Pendiente`/`Enviado` de uno en uno e informa cada resultado. Se pide al abrir, en cada
  conexión del hub y en cada aviso de pedido nuevo; los ciclos nunca se solapan y las solicitudes durante uno se funden en una pasada más.
