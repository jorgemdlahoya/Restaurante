---
feature: 011-opciones-de-modificadores-y-costos-extra
estado: borrador
---
# Diseño: Opciones de modificadores y costos extra (HU-5)

## Enfoque elegido y alternativas descartadas

- **Decisión del usuario sobre la regla del grupo (A): avisar sin bloquear.** Un grupo cuyas opciones activas no alcanzan su mínimo, o que no tiene ninguna, se marca como incompleto. No se bloquean altas, ediciones ni desactivaciones.
- **Elegido (decisión del usuario, A): opciones como entidad propia del grupo, con su pantalla.**
  - `OpcionModificador` pertenece al restaurante (`IEntidadDeRestaurante`), tiene borrado lógico (`IEliminable`) y devuelve 409 por campo, como las variantes de la 007.
  - API `/grupos-modificadores/{grupoId}/opciones` y `/opciones/{id}`.
  - Pantalla "Opciones de {grupo}", abierta desde el catálogo de la 009.
- **Descartado (B): opciones dentro del formulario del grupo.** Guardar exigiría comparar listas y mezclaría los errores de las opciones con los del grupo; es lo que se descartó en la 007 para las variantes.
- **Descartado (C): opciones como JSON en el grupo.** Sin identidad propia no hay borrado lógico ni forma de que un pedido apunte a la opción elegida (Art. 13).
- **Llamadas del agente (aceptadas por el usuario):**
  - Nombre único dentro del grupo entre las no eliminadas, normalizado con `Trim().ToLowerInvariant()`.
  - El costo extra reutiliza la regla de precio de la 007 (`PrecioVariante`), con los mensajes adaptados al campo `precioExtra`.
  - Campo `orden` (entero ≥ 1, como las categorías): en WhatsApp el orden importa y muchas opciones cuestan $0.00.
  - `completo` = al menos una opción activa y al menos tantas como el mínimo. Un máximo mayor no cuenta.
  - Eliminar un grupo marca como eliminadas sus opciones.
  - El estado de la opción es `activa` (femenino), como `Variante`.
  - La lista no se pagina: un grupo tiene pocas opciones.

## Arquitectura

Sobre la Clean Architecture de 001–010:

- **Domain** (`Menu/`): `OpcionModificador` (agregado, `IEntidadDeRestaurante`, `IEliminable`), `DatosOpcionModificador`, `PrecioExtra` (validación que delega en `PrecioVariante`) y `GrupoCompleto` (función pura de RF-12).
- **Application** (`Features/OpcionesModificador/`):
  - casos de uso `CrearOpcion`, `ListarOpciones`, `EditarOpcion`, `CambiarEstadoOpcion` y `EliminarOpcion`;
  - validador común, `MensajesOpcion` e `IOpcionModificadorRepository`;
  - cambian `EliminarGrupo` (009), que elimina las opciones, y los casos de uso de la 009 que devuelven `GrupoModificadoresDto`, que ahora incluyen `opcionesActivas` y `completo`.
- **Infrastructure**: tabla `opciones_modificador`, configuración EF, repositorio y migración `OpcionesModificador`. El conteo de opciones activas entra en las consultas de grupos de la 009 sin N+1.
- **WebApi**: `OpcionesModificadorController` con `[RequiereRol(Rol.AdministradorGeneral)]`.
- **Frontend** (`apps/web/src/menu/`): `OpcionesPagina`, `FormularioOpcion` y `apiOpciones.ts`; `GruposModificadoresPagina` añade la columna, la etiqueta y la acción.

## Componentes

- **`OpcionModificador`** (Domain):
  - Propiedades: `Id`, `RestauranteId`, `GrupoId`, `Nombre`, `NombreNormalizado`, `PrecioExtra` (`decimal`), `Orden` (`int`), `Activa`, `CreadaEn` y `EliminadaEn?`.
  - Métodos: `Crear`, `Editar`, `Activar`, `Desactivar` y `Eliminar`.
  - Valida todo antes de asignar y lanza `ArgumentException`.
  Cubre: RF-01, RF-02, RF-06, RF-07, RF-08
- **`PrecioExtra`** (Domain, puro): `Errores(decimal? precio)` con los mensajes del costo extra; delega los límites en `PrecioVariante.Maximo`. Cubre: RF-02
- **`GrupoCompleto.Es(GrupoModificadores grupo, int opcionesActivas)`** (Domain, puro): RF-12. Cubre: RF-12
- **Validador de opción** (Application): común a crear y editar. Un `precioExtra` u `orden` como texto o decimal no válido llega como 400 en su campo por el enlace del modelo (JSON estricto). Cubre: RF-02
- **`CrearOpcion`** (Application + WebApi): 404 si el grupo no está en el contexto, 409 por nombre en el grupo, y crea la opción. Cubre: RF-01, RF-03, RF-05
- **`ListarOpciones`** (Application + WebApi): 404 si el grupo no está en el contexto; lista ordenada por `Orden`, `Nombre` e `Id`. Cubre: RF-04, RF-05
- **`EditarOpcion`, `CambiarEstadoOpcion` y `EliminarOpcion`** (Application + WebApi): 400 → 404 "Opción no encontrada" (también si su grupo está eliminado) → 409 en la edición. Eliminar marca la fecha. Cubre: RF-06, RF-07, RF-08, RF-09
- **`EliminarGrupo` ampliado** (Application, 009): marca como eliminadas las opciones del grupo en el mismo guardado (DbContext compartido, con seguimiento). Cubre: RF-10
- **`OpcionesModificadorController`** (WebApi): `[RequiereRol(Rol.AdministradorGeneral)]` en la clase; `precioExtra` y `orden` con `JsonNumberHandling.Strict`. Cubre: RF-11
- **`GrupoModificadoresDto` ampliado** (Application, 009):
  - `OpcionesActivas` y `Completo`;
  - el repositorio de grupos cuenta las opciones activas en la misma consulta del catálogo y en las de grupos de platillo y variante;
  - los dobles en memoria hacen lo mismo.
  Cubre: RF-13
- **Catálogo de grupos ampliado** (Frontend `GruposModificadoresPagina`, 009): columna "Opciones", etiqueta "Incompleto" y acción "Opciones". Cubre: RF-14
- **`OpcionesPagina`** (Frontend):
  - título con la regla (`textoRegla` de la 009), enlace de vuelta y botón "Nueva opción";
  - tabla con el costo formateado (`formatearPrecio` de la 007, "Sin costo" si es 0) y el aviso de grupo incompleto;
  - acciones de estado sin confirmación y eliminación con `DialogoConfirmacion`;
  - "Grupo no encontrado" ante 404 y `RutaProtegida` con `redirigirSinRol` al inicio;
  - lee el grupo del catálogo (`listarGrupos`), así que no hace falta un endpoint nuevo de grupo por id.
  Cubre: RF-15, RF-17, RF-18
- **`FormularioOpcion`** (Frontend): contador "N/24", costo validado con `leerPrecio` (007) y orden entero ≥ 1 validado en el cliente; errores 400/409 por campo. Cubre: RF-16
- **`apiOpciones.ts`** (Frontend): `claveOpciones`, listar, crear, editar, cambiar estado y eliminar. Tras cada cambio se invalidan `claveOpciones` y `claveGrupos`, para que el catálogo refleje `opcionesActivas` y `completo`. Cubre: RF-15, RF-17

## Datos

- Tabla `opciones_modificador`:
  - Columnas:
    - `id uuid` PK;
    - `restaurante_id uuid not null`, FK a `restaurantes`;
    - `grupo_id uuid not null`, FK a `grupos_modificadores` (`Restrict`);
    - `nombre varchar(24) not null` y `nombre_normalizado varchar(24) not null`;
    - `precio_extra numeric(10,2) not null`, con `check (precio_extra >= 0 and precio_extra <= 99999.99)`;
    - `orden integer not null`, con `check (orden >= 1)`;
    - `activa bool not null`;
    - `creada_en timestamptz not null` y `eliminada_en timestamptz null`.
  - Índice único parcial `(grupo_id, nombre_normalizado) where eliminada_en is null`.
  - Índice `(grupo_id, orden, nombre)`.
- Filtro global por convención (restaurante y no eliminadas).
- Migración `OpcionesModificador`, aditiva.

## Manejo de errores

- 400 `ValidationProblemDetails` en `nombre`, `precioExtra`, `orden` y `activa`. Mensajes:
  - `El costo extra es obligatorio`, `El costo extra no puede ser negativo`, `El costo extra no puede superar 99,999.99` y `El costo extra debe tener como máximo 2 decimales`;
  - `El orden es obligatorio` y `El orden debe ser un entero mayor o igual que 1`;
  - los de nombre de 007/009 (`El nombre es obligatorio` y `El nombre no puede superar 24 caracteres`);
  - `El estado es obligatorio`.
- 403 "Acceso denegado".
- 404 "Grupo no encontrado" y "Opción no encontrada"; nunca 403 por otro restaurante.
- 409 "Conflicto" en `nombre`: "Ya existe una opción con ese nombre en este grupo".
- Frontend: errores por campo, validación en el cliente y 403 → "No tienes permiso para esta acción.".

## Estrategia de pruebas

- **Domain (xUnit)**:
  - formatos de `OpcionModificador` y `PrecioExtra`: 0, 99,999.99, -0.01, 100,000, 1.005, orden 0 y 1, nombre de 24 y de 25 caracteres (`011/RF-02`);
  - `GrupoCompleto` en una tabla de casos: 0 opciones con mínimo 0 → incompleto; mínimo 2 con 1 opción → incompleto; mínimo 2 con 2 → completo; máximo 5 con 1 opción y mínimo 0 → completo (`011/RF-12`);
  - eliminar marca la fecha (`011/RF-08`).
- **Application (xUnit, dobles en memoria)**: unicidad por grupo (`011/RF-03`) y la eliminación en cascada desde `EliminarGrupo` (`011/RF-10`).
- **WebApi (xUnit + `FabricaApi`)**:
  - 201/200/204/400/403/404/409 por endpoint;
  - el orden de la lista;
  - `precioExtra` como texto o con 3 decimales → 400;
  - `opcionesActivas` y `completo` en el catálogo (`011/RF-13`);
  - aislamiento A/B (RNF-01).
  Las pruebas de la 009 que comparan el DTO se amplían.
- **Integración (PostgreSQL)**:
  - `numeric(10,2)` conserva 10.50 exacto;
  - índice único parcial y los `CHECK`;
  - filtro global;
  - conteo de opciones activas en la consulta del catálogo sin N+1;
  - la cascada real desde `EliminarGrupo` con seguimiento de EF.
- **Frontend (Vitest)**: `FormularioOpcion` (contador, validación, errores 400/409) y el texto del aviso de grupo incompleto en singular y plural.
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**:
  - la columna, la etiqueta y la acción en el catálogo;
  - la pantalla con orden y costo;
  - alta y edición, activar y desactivar, eliminar con confirmación;
  - el aviso de grupo incompleto, que aparece y desaparece;
  - la redirección de otros roles y el grupo inexistente (`011/RF-14`–`RF-18`).
- **Playwright e2e-stack**: crear el grupo "Salsas" (de 1 a 2), ver "Incompleto", agregarle "Verde $0.00" y "Roja $5.00", y ver que deja de estar incompleto con `Opciones 2`.
- Todos los nombres llevan el prefijo `011/RF-NN:`.
