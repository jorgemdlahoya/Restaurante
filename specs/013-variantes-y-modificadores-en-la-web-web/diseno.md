---
feature: 013-variantes-y-modificadores-en-la-web-web
estado: borrador
---
# Diseño: Variantes y modificadores en la web (WEB-01b)

## Enfoque elegido y alternativas descartadas

- **Elegido (aprobado por el usuario): una sola forma, la del backlog.**
  - Ampliar el endpoint público de la 012 sólo en los platillos `configurable` (los `simple` no cambian y conservan el +/−).
  - Panel "Elegir" con las reglas del backlog y una regla común en el navegador (validar selección y calcular precio).
  - Carrito por líneas en `sessionStorage`, compatible con el formato de la 012.
  - "Tu pedido" editable por línea.
- **Descartado: un endpoint aparte por platillo** (`GET …/platillos/{id}`), porque abrir cada panel haría una petición más y rompería la vista previa sin conexión de lo ya cargado; el menú completo de una sucursal es pequeño.
- **Descartado: que el servidor valide ya la selección**: no hay pedido que registrar hasta WEB-02, que reutilizará la misma regla en el dominio (RN-W1b.4, `CartValidator`).
- **Llamadas del agente (aceptadas con la propuesta):**
  - la variante más barata se preselecciona; si sólo hay una, se muestra igualmente como elegida;
  - grupos de máximo 1 y mínimo 1 con botones de opción; el resto con casillas;
  - con la sucursal cerrada el panel se puede abrir (para ver precios) pero no agregar;
  - editar la configuración de una línea queda fuera: se quita y se vuelve a elegir;
  - "Tu pedido" también muestra el aviso de líneas quitadas (resuelve la decisión pendiente de la 012).

## Arquitectura

Sobre la Clean Architecture y el menú público de la 012:

- **Application** (`Features/MenuPublico/`): `MenuPublicoDto` gana, en los platillos `configurable`, `Ingredientes`, `Variantes` (cada una con sus `Grupos`) y `Grupos` del platillo; `ObtenerMenuPublicoHandler` los arma con lo que ya lee más las opciones activas de los grupos visibles.
- **Persistencia**: `ListarVinculosDeGruposActivosAsync` (012) ya trae los vínculos con sus grupos; se añade una lectura de las opciones activas de esos grupos (una consulta) para mantener el número fijo de consultas.
- **WebApi**: sin endpoints nuevos.
- **Frontend** (`apps/web/src/publico/`):
  - `apiMenu.ts`: tipos ampliados;
  - `seleccion.ts` (puro): grupos que aplican, validación, precio unitario en centavos, limpieza al cambiar de variante, texto de configuración;
  - `carrito.ts`: pasa a líneas (`LineaCarrito { varianteId, opcionIds (ordenados), cantidad }`), con conversión del formato de la 012 y conciliación ampliada;
  - `PanelElegir`: diálogo modal (pantalla completa en móvil) con variantes, grupos, cantidad, precio y "Agregar al pedido";
  - `MenuSucursal`/`SucursalPublicaPagina`: "Elegir" y "N en tu pedido" en los configurables;
  - `PedidoPagina`: líneas con configuración y controles por línea.

## Componentes

- **`MenuPublicoDto` ampliado** (Application): `MenuPublicoPlatilloDto` añade `Ingredientes`, `Variantes` (`MenuPublicoVarianteDto(Id, Nombre, Precio, Grupos)`) y `Grupos` (`MenuPublicoGrupoDto(Id, Nombre, Minimo, Maximo, EsObligatorio, Opciones)`, `MenuPublicoOpcionDto(Id, Nombre, PrecioExtra)`), nulos o vacíos en los `simple`. Cubre: RF-01, RF-02
- **`ObtenerMenuPublicoHandler` ampliado** (Application): reparte los grupos visibles en los del platillo y los de cada variante ofrecida; ordena grupos por nombre y opciones por orden y nombre; descarta grupos de variantes no ofrecidas. Cubre: RF-01, RF-02, RF-03
- **Lectura de opciones de los grupos visibles** (Infrastructure): una consulta sin seguimiento de las opciones activas no eliminadas de un conjunto de grupos, bajo el filtro global. Cubre: RF-02, RF-03
- **`seleccion.ts`** (Frontend, puro):
  - `gruposQueAplican(platillo, varianteId)`;
  - `faltantes(grupo, elegidas)` y `seleccionValida(platillo, varianteId, elegidas)`;
  - `precioUnitarioCentavos(platillo, varianteId, opcionIds)`;
  - `alCambiarVariante(platillo, elegidas, nuevaVariante)`;
  - `textoConfiguracion(platillo, varianteId, opcionIds)`.
  Cubre: RF-06, RF-07, RF-08, RF-09, RF-12, RF-14
- **`carrito.ts` por líneas** (Frontend):
  - formato `{ "v": 2, "lineas": [...] }` en `carrito:{slug}:{sucursal}`; un objeto de la 012 (`{ varianteId: n }`) se convierte a líneas sin opciones;
  - `agregarLinea` (suma si la clave `varianteId|opcionIds` coincide, tope 99 e indicador de recorte), `cambiarCantidadLinea`, `quitarLinea`;
  - `conciliar(lineas, menu)` → líneas con nombre, configuración y precio unitario, más las quitadas (RF-13).
  Cubre: RF-10, RF-11, RF-12, RF-13
- **`PanelElegir`** (Frontend): `role="dialog"` con nombre del platillo, foco atrapado y devuelto, "Cerrar" y Escape; descripción e "Incluye: …"; variantes con precio; grupos con "Obligatorio"/"Opcional", regla (`textoRegla` de la 009 copiado a `publico/` o compartido), opciones con "+$X", botones de opción o casillas; "Elige N más"; cantidad 1–99; precio; "Agregar al pedido". Cubre: RF-05, RF-06, RF-07, RF-08, RF-09, RF-10, RF-16
- **Tarjeta configurable** (`MenuSucursal` + `SucursalPublicaPagina`): "Desde $X", botón "Elegir" (`aria-label` "Elegir {platillo}") y "N en tu pedido". Cubre: RF-04
- **`PedidoPagina` editable** (Frontend): filas con nombre, configuración, cantidad, precio unitario y subtotal; botones "Quitar uno de {platillo}", "Agregar uno de {platillo}" y "Quitar {platillo} del pedido"; aviso de líneas quitadas; deshabilitados con la sucursal cerrada. Cubre: RF-13, RF-14, RF-15, RF-16

## Datos

- Sin tablas ni migraciones. Se leen las de 005–011.
- Respuesta (platillo configurable, extracto):
  ```json
  { "id": "…", "nombre": "Pozole", "descripcion": "Con tostadas", "tipo": "configurable", "precioDesde": 95.00,
    "ingredientes": ["Maíz", "Cerdo"],
    "grupos": [ { "id": "…", "nombre": "Salsa", "minimo": 1, "maximo": 1, "esObligatorio": true,
                  "opciones": [ { "id": "…", "nombre": "Verde", "precioExtra": 0.00 } ] } ],
    "variantes": [ { "id": "…", "nombre": "Chico", "precio": 95.00, "grupos": [] },
                   { "id": "…", "nombre": "Grande", "precio": 120.00, "grupos": [ { "…": "Extras" } ] } ] }
  ```
- Navegador: `sessionStorage["carrito:{slug}:{sucursal}"] = { "v": 2, "lineas": [ { "varianteId": "…", "opcionIds": ["…"], "cantidad": 2 } ] }`.

## Manejo de errores

- API: los 404 de la 012 sin cambios; nunca 401/403.
- Navegador:
  - selección inválida → "Agregar al pedido" deshabilitado con "Elige N más" junto al grupo;
  - suma que pasa de 99 → se recorta a 99 con "Llegaste al máximo de 99 de este platillo.";
  - líneas inválidas al cargar → se quitan con el aviso de 012/RF-15;
  - `sessionStorage` roto o ausente → pedido vacío en memoria, sin error visible.

## Estrategia de pruebas

- **Application (xUnit, dobles)**: reparto de grupos entre platillo y variantes, grupos de variantes agotadas fuera, orden de grupos y opciones, opciones inactivas fuera (`013/RF-01`–`RF-03`).
- **WebApi (xUnit + `FabricaApi`)**: forma JSON exacta del configurable, los `simple` sin cambios, sin datos internos (`013/RF-01`–`RF-03`).
- **Integración (PostgreSQL)**: opciones reales, aislamiento A/B (RNF-01) y número fijo de consultas con 1 y con 10 platillos configurables con grupos y opciones (RNF-04).
- **Frontend (Vitest)**: `seleccion.ts` (aplicación de grupos, faltantes, precio en centavos con extras, limpieza al cambiar variante, texto de configuración); `carrito.ts` (conversión del formato de la 012, suma de líneas iguales, tope 99, líneas distintas, conciliación con variante, opción o regla que cambian); `PanelElegir` (botones de opción frente a casillas, deshabilitado al máximo, "Elige 1 más").
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**:
  - "Elegir" y "N en tu pedido" (`013/RF-04`);
  - el panel con descripción, ingredientes, variantes y grupos; cerrar con Escape (`013/RF-05`, `RF-06`);
  - un grupo que sólo aparece con la variante "Grande" y se limpia al volver a "Chico" (`013/RF-07`);
  - precio con extras y cantidad (`013/RF-08`);
  - "Agregar al pedido" deshabilitado hasta cumplir el obligatorio (`013/RF-09`);
  - misma configuración suma y otra crea otra línea; tope 99 (`013/RF-10`);
  - recargar conserva las líneas y lo guardado en formato 012 se convierte (`013/RF-11`, `RF-12`);
  - una línea con una opción que ya no está se quita con el aviso (`013/RF-13`);
  - "Tu pedido" con configuración, −/+ y quitar hasta vacío (`013/RF-14`, `RF-15`);
  - sucursal cerrada (`013/RF-16`).
- **Playwright e2e-stack**: el administrador crea "Pozole" con variantes Chico 95.00 y Grande 120.00, el grupo "Salsa" (de 1 a 1, opciones Verde $0 y Roja $0) vinculado al platillo y "Extras" (hasta 2, Queso $10) vinculado a Grande; el cliente elige Grande + Roja + Queso × 2, ve `$260.00`, lo agrega y lo ve en "Tu pedido" con "Grande · Salsa: Roja · Extras: Queso".
- Todos los nombres llevan el prefijo `013/RF-NN:`.
