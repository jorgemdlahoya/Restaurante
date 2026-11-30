---
feature: 009-grupos-de-modificadores-reutilizables-hu
estado: borrador
---
# Diseño: Grupos de modificadores reutilizables (HU-4)

## Enfoque elegido y alternativas descartadas

- **Alcance (decisión del usuario, A): sólo la HU-4.** Grupos, reglas y vínculos; las opciones y el
  costo extra quedan para la HU-5.
- **Elegido (decisión del usuario, B): catálogo de grupos y dos tablas de vínculos.**
  `GrupoModificadores` es una entidad del restaurante con borrado lógico, como categorías,
  platillos y variantes. Los vínculos viven en `grupos_platillo` y `grupos_variante`, cada una con
  su clave foránea real y su índice único simple, al estilo de `usuarios_sucursales` (004).
- **Descartado (A): una sola tabla de vínculos con dos destinos.** Exige un `CHECK` de exclusión e
  índices parciales para la unicidad, y el modelo es menos obvio.
- **Descartado (C): vínculos como colección dentro del platillo o la variante.** Contar los
  platillos que usan un grupo (CA5) y bloquear su eliminación (CA6) obligaría a recorrer el menú.
- **Llamadas del agente (aceptadas por el usuario al seguir las propuestas):**
  - El nombre del grupo tiene un máximo de 24 caracteres (título de sección de lista de WhatsApp,
    como las variantes) y es único en el restaurante, con la normalización de 005–007
    (`Trim().ToLowerInvariant()`).
  - Mínimo de 0 a 10 y máximo de 1 a 10, enteros (una lista de WhatsApp tiene a lo sumo 10 filas);
    mínimo ≤ máximo, informado en `minimo`.
  - `esObligatorio` se calcula (`minimo > 0`); no se guarda.
  - Desactivar un grupo conserva sus vínculos; un grupo inactivo se puede vincular.
  - El vínculo se borra físicamente: es una relación, no una entidad del menú con historia (Art. 13
    aplica a las entidades; los pedidos guardarán su propia copia, HU-5/US-03).
  - Sin redundancias: vincular al platillo absorbe los vínculos de sus variantes con el mismo grupo;
    vincular a una variante un grupo del platillo es un 409.
  - Los grupos efectivos de una variante son primero los del platillo y después los propios, cada
    parte por fecha de vínculo; no hay orden manual.
  - El estado del grupo es `activo` (masculino), como `Platillo`.

## Arquitectura

Sobre la Clean Architecture de 001–008:

- **Domain** (`Menu/`): `GrupoModificadores` (agregado, `IEntidadDeRestaurante`, `IEliminable`),
  `DatosGrupoModificadores`, `ReglaSeleccion` (validación pura de mínimo y máximo),
  `GrupoPlatillo` y `GrupoVariante` (vínculos, `IEntidadDeRestaurante`, sin `IEliminable`).
- **Application** (`Features/GruposModificadores/`): casos de uso `CrearGrupo`, `ListarGrupos`,
  `EditarGrupo`, `CambiarEstadoGrupo`, `EliminarGrupo`, `VincularGrupoAPlatillo`,
  `VincularGrupoAVariante`, `DesvincularGrupoDePlatillo`, `DesvincularGrupoDeVariante`,
  `ObtenerGruposDePlatillo` y `ObtenerGruposDeVariante`; validador común; `MensajesGrupo`;
  `IGrupoModificadoresRepository`. Cambian `EliminarPlatillo` (006) y `EliminarVariante` (007).
- **Infrastructure**: tablas, configuraciones EF, repositorio y migración `GruposModificadores`.
- **WebApi**: `GruposModificadoresController` (catálogo) y `ModificadoresMenuController`
  (vínculos y consultas por platillo y variante), ambos con
  `[RequiereRol(Rol.AdministradorGeneral)]`.
- **Frontend** (`apps/web/src/menu/`): `GruposModificadoresPagina`, `FormularioGrupo`,
  `ModificadoresPlatilloPagina`, `apiModificadores.ts` y `reglaSeleccion.ts`; enlace en el inicio y
  acción "Modificadores" en la tabla de platillos.

## Componentes

- **`GrupoModificadores`** (Domain): `Id`, `RestauranteId`, `Nombre`, `NombreNormalizado`, `Minimo`,
  `Maximo`, `Activo`, `CreadoEn`, `EliminadoEn?`; `EsObligatorio => Minimo > 0`. Métodos
  `Crear(restauranteId, datos, ahora)`, `Editar(datos)`, `Activar()`, `Desactivar()` y
  `Eliminar(ahora)`. Recorta el nombre y lanza `ArgumentException` si una regla no se cumple.
  Cubre: RF-01, RF-02, RF-04, RF-05, RF-06, RF-07
- **`ReglaSeleccion`** (Domain, puro): `Errores(int? minimo, int? maximo)` con los mensajes por
  campo de RF-02. Única fuente de la regla para el dominio y el validador. Cubre: RF-02
- **Validador de grupo** (Application): común a crear y editar (nombre y `ReglaSeleccion`). Un
  `minimo` o `maximo` como texto o decimal llega como 400 en su campo por el enlace del modelo
  (JSON estricto, como `orden` en 005/006). Cubre: RF-02
- **`CrearGrupo`** / **`EditarGrupo`** (Application + WebApi): validan, comprueban la unicidad del
  nombre en el restaurante (409 en `nombre` con `ConflictoCamposException`; en edición excluye su
  id) y guardan; edición: 404 "Grupo no encontrado". Cubre: RF-01, RF-03, RF-05, RF-09
- **`ListarGrupos`** (Application + WebApi): una consulta con los grupos ordenados por nombre y el
  conteo `platillosQueLoUsan` calculado en la base de datos (unión de `grupos_platillo` y
  `grupos_variante` → `variantes`, platillos distintos no eliminados). Cubre: RF-04
- **`CambiarEstadoGrupo`** (Application + WebApi): 404 como arriba; no toca los vínculos.
  Cubre: RF-06, RF-09
- **`EliminarGrupo`** (Application + WebApi): 404; si existe algún vínculo lanza un conflicto que
  el filtro traduce a 409 "Conflicto" con el detalle de RF-08; si no, lo marca. Cubre: RF-07, RF-08,
  RF-09
- **`VincularGrupoAPlatillo`** (Application + WebApi): carga platillo (404) y grupo (404); 409 si ya
  está vinculado; quita los `GrupoVariante` del mismo grupo en variantes del platillo y agrega el
  `GrupoPlatillo` en un solo guardado. Cubre: RF-10, RF-12, RF-13
- **`VincularGrupoAVariante`** (Application + WebApi): carga variante no eliminada de platillo no
  eliminado (404 "Variante no encontrada") y grupo (404); 409 si ya está vinculado a la variante o
  a su platillo; agrega el `GrupoVariante`. Cubre: RF-11, RF-12, RF-13
- **`DesvincularGrupoDePlatillo`** / **`DesvincularGrupoDeVariante`** (Application + WebApi): 404 del
  platillo o la variante como arriba; 404 "Vínculo no encontrado" si no existe; borra la fila.
  Cubre: RF-13, RF-14
- **`EliminarPlatillo` y `EliminarVariante` ampliados** (Application, 006/007): en el mismo
  guardado borran los `GrupoPlatillo` del platillo y los `GrupoVariante` de las variantes que se
  eliminan (la del `DELETE` de variante o todas las del platillo). Cubre: RF-15
- **`ObtenerGruposDePlatillo`** (Application + WebApi): 404 del platillo; devuelve
  `{ platillo: [grupos], variantes: [{ varianteId, nombre, grupos: [...] }] }` con dos consultas
  (vínculos de platillo y vínculos de sus variantes, cada una con su grupo), sin N+1. Cubre: RF-16,
  RNF-02
- **`ObtenerGruposDeVariante`** (Application + WebApi): 404 de la variante; concatena los grupos del
  platillo y los propios, cada parte por `VinculadoEn`. Cubre: RF-17, RNF-02
- **Controladores** (WebApi): `[RequiereRol(Rol.AdministradorGeneral)]` en la clase; cuerpos con
  propiedades anulables; `minimo`/`maximo` con `JsonNumberHandling.Strict`; `grupoId` como `Guid?`.
  Rutas de RF-01 a RF-17. Cubre: RF-18
- **`reglaSeleccion.ts`** (Frontend, puro): `textoRegla(minimo, maximo)` ("Elige N", "Hasta N",
  "Elige N a M"), `tipo(minimo)` ("Obligatorio"/"Opcional") y `erroresRegla(minimo, maximo)` con los
  mismos límites que el servidor. Cubre: RF-19, RF-20
- **Pantalla del catálogo** (Frontend `GruposModificadoresPagina`, `FormularioGrupo`,
  `apiModificadores.ts`): tabla, aviso sin grupos, "Nuevo grupo", formulario con contador "N/24",
  validación en el cliente, errores por campo, aviso de RF-20 en edición, Activar/Desactivar,
  eliminación con confirmación y el 409 de RF-08 como aviso general. Cubre: RF-19, RF-20, RF-21
- **Pantalla de un platillo** (Frontend `ModificadoresPlatilloPagina`): secciones "Todo el platillo"
  y una por variante, "Desvincular", "Agregar grupo" con selector de grupo y de destino (filtra los
  ya vinculados a ese destino), avisos 409 de RF-12; invalida la consulta de la pantalla y la del
  catálogo (`platillosQueLoUsan`) tras cada cambio. El enlace "Platillos de {categoría}" usa
  `GET /platillos/{id}` (006). Cubre: RF-22, RF-23
- **Navegación** (Frontend `InicioRestaurante`, `PlatillosPagina`, `App.tsx`): enlace
  "Modificadores" en el inicio para el administrador general, acción "Modificadores" por fila de
  platillos, rutas hijas de `/r/:slug` protegidas con `redirigirSinRol` al inicio, y "Platillo no
  encontrado" con el enlace "Categorías" ante 404. Cubre: RF-19, RF-22, RF-24

## Datos

- `grupos_modificadores (id uuid PK, restaurante_id uuid not null FK restaurantes, nombre
  varchar(24) not null, nombre_normalizado varchar(24) not null, minimo smallint not null,
  maximo smallint not null, activo bool not null, creado_en timestamptz not null, eliminado_en
  timestamptz null, check (minimo >= 0 and maximo between 1 and 10 and minimo <= maximo))`. Índice
  único parcial `(restaurante_id, nombre_normalizado) where eliminado_en is null`.
- `grupos_platillo (restaurante_id uuid not null FK restaurantes, grupo_id uuid FK
  grupos_modificadores Restrict, platillo_id uuid FK platillos Restrict, vinculado_en timestamptz
  not null, PK (grupo_id, platillo_id))`; índice `(platillo_id, vinculado_en)`.
- `grupos_variante (restaurante_id uuid not null FK restaurantes, grupo_id uuid FK
  grupos_modificadores Restrict, variante_id uuid FK variantes Restrict, vinculado_en timestamptz
  not null, PK (grupo_id, variante_id))`; índice `(variante_id, vinculado_en)`.
- Filtro global por convención (restaurante; y no eliminados para `grupos_modificadores`): las
  tablas de vínculos llevan `restaurante_id` para que el filtro de restaurante las cubra (Art. 12).
- Migración `GruposModificadores`, aditiva: crea las tres tablas; no toca datos existentes.

## Manejo de errores

- 400 `ValidationProblemDetails`: `nombre`, `minimo`, `maximo`, `activo`, `grupoId`.
- 403 "Acceso denegado": rol distinto de administrador general.
- 404: "Grupo no encontrado", "Platillo no encontrado", "Variante no encontrada" y "Vínculo no
  encontrado"; nunca 403 por otro restaurante.
- 409 "Conflicto" con `errors` en `nombre`: "Ya existe un grupo con ese nombre".
- 409 "Conflicto" sin `errors`: "El grupo está en uso: desvincúlalo primero o desactívalo", "El
  grupo ya está vinculado" y "El grupo ya aplica a todo el platillo".
- Frontend: errores por campo en el formulario; regla inválida se detiene en el cliente; 409 sin
  campo como aviso general; 403 → "No tienes permiso para esta acción." (`mensajeError`).

## Estrategia de pruebas

- **Domain (xUnit)**: `ReglaSeleccion` en tabla de casos (min -1, 0, 10, 11; max 0, 1, 10, 11;
  min > max; nulos) (`009/RF-02`); nombre de 24/25 caracteres y recortado (`009/RF-02`);
  `EsObligatorio` (`009/RF-04`); eliminar marca la fecha (`009/RF-07`).
- **Application (xUnit, dobles en memoria)**: unicidad de nombre (`009/RF-03`), en uso → conflicto
  (`009/RF-08`), duplicados y redundancia en ambas direcciones (`009/RF-10`, `RF-12`), limpieza al
  eliminar platillo y variante (`009/RF-15`), orden de los grupos efectivos (`009/RF-17`).
- **WebApi (xUnit + `FabricaApi`)**: 201/200/204/400/403/404/409 por endpoint, `minimo` como texto
  o decimal → 400, conteo `platillosQueLoUsan` con vínculos directos y por variante sin contar dos
  veces el mismo platillo (`009/RF-04`), el grupo de una variante sólo aparece en esa variante
  (`009/RF-17`), aislamiento A/B (RNF-01).
- **Integración (PostgreSQL)**: `CHECK` de la regla, índice único parcial, claves foráneas
  `Restrict`, filtro global en las tres tablas y la limpieza real de vínculos al eliminar un
  platillo con variantes vinculadas (con seguimiento de EF, lección de 007).
- **Frontend (Vitest)**: `reglaSeleccion.ts`, formulario de grupo (contador, validación, errores
  400/409, aviso de RF-20 en singular y plural) y el selector de "Agregar grupo".
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**: enlace del inicio, catálogo y aviso sin
  grupos, alta y edición con aviso, activar/desactivar, eliminar con confirmación y el 409 en uso,
  acción "Modificadores" del platillo, vincular a todo el platillo y a una variante, desvincular,
  409 de redundancia, redirección de otros roles y platillo inexistente (`009/RF-19`–`RF-24`).
- **Playwright e2e-stack**: el administrador general crea un grupo "Picoso" (0 a 1), lo vincula a
  un platillo, lo ve en la pantalla del platillo, ve "1 platillo" en el catálogo e intenta eliminarlo
  y recibe el aviso de en uso.
- Todos los nombres llevan el prefijo `009/RF-NN:`.
