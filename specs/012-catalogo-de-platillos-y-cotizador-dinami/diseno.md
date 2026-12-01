---
feature: 012-catalogo-de-platillos-y-cotizador-dinami
estado: borrador
---
# Diseño: Catálogo de platillos y cotizador dinámico (WEB-01)

## Enfoque elegido y alternativas descartadas

- **Decisión del usuario sobre los platillos no simples (A):** sólo los platillos con una variante ofrecida y sin grupos visibles llevan control de cantidad; los demás muestran "Desde $X" y "Pronto podrás elegirlo en línea". Descartado (B): una fila +/− por variante sin modificadores, porque dejaría sin elegir los grupos obligatorios y produciría pedidos inválidos.
- **Decisión del usuario sobre "Continuar" (A):** abre "Tu pedido" con el aviso de WhatsApp; WEB-02 pondrá el formulario en esa misma pantalla. Descartado (B): abrir WhatsApp con el pedido escrito, porque llegaría como texto libre sin validación del servidor y chocaría con el chatbot.
- **Elegido (decisión del usuario, A): endpoint público a la medida del cliente**, `GET /api/r/{slug}/s/{sucursal}/menu`, que sólo devuelve lo que la pantalla usa (tipo, precio o precio desde, variante del simple). Descartado (B): devolver ya variantes, grupos y opciones, porque expondría y probaría datos que nadie usa y la forma del panel la decidirá WEB-01b. Descartado: armar el menú en el navegador con los endpoints actuales, que exigen sesión del personal.
- **Llamadas del agente (aceptadas con el diseño):**
  - lo agotado no se muestra (RN3.5 del backlog), igual que en el chatbot;
  - el estado de la sucursal (abierta, texto "Cerrado · …") sale del directorio de la 008, que la página ya consulta y deja en caché;
  - el carrito se guarda en `sessionStorage` como cantidades por variante; nombre y precio se toman siempre del menú actual;
  - el total se calcula en centavos enteros;
  - se muestra el nombre del platillo (no el nombre corto de WhatsApp).

## Arquitectura

Sobre la Clean Architecture de 001–011:

- **Domain** (`Menu/`): `TipoPlatilloPublico` (función pura que, con las variantes ofrecidas y si hay grupos visibles, decide `simple` o `configurable` y el precio) reutilizando `VariantesOfrecidas` (010) y `GrupoCompleto` (011).
- **Application** (`Features/MenuPublico/`): `ObtenerMenuPublicoQuery` y su handler, `MenuPublicoDto` e `IMenuPublicoRepository` (o una ampliación del repositorio de disponibilidad de la 010) para leer el menú a la venta, lo agotado de la sucursal y los grupos visibles de un golpe.
- **Infrastructure**: consultas EF sin seguimiento (menú, marcas de agotado de la sucursal, vínculos de grupos con el conteo de opciones activas), en número fijo.
- **WebApi**: `MenuPublicoController` en `api/r/{slug}/s/{sucursal}` con `[EndpointAnonimo]`; restaurante y sucursal los resuelven los middlewares existentes, como en `EstadoSucursalController`.
- **Frontend** (`apps/web/src/publico/`): `apiMenu.ts`, `carrito.ts` (estado y almacenamiento), `MenuSucursal`, `ControlCantidad`, `BarraTotal` y `PedidoPagina`; `SucursalPublicaPagina` deja el aviso "pronto" y monta el menú; nueva ruta `/r/:slug/s/:sucursal/pedido`.

## Componentes

- **`TipoPlatilloPublico.De(variantesOfrecidas, hayGruposVisibles)`** (Domain, puro): `simple` con la variante y su precio si hay exactamente una variante ofrecida y ningún grupo visible; `configurable` con el menor precio en otro caso; nada si no hay variantes ofrecidas. Cubre: RF-02, RF-03
- **Regla de grupo visible** (Application): un grupo vinculado al platillo o a una variante ofrecida cuenta si está activo y `GrupoCompleto.Es(grupo, opcionesActivas)`. Cubre: RF-04
- **`ObtenerMenuPublicoHandler`** (Application): lee el menú a la venta, las marcas de agotado de la sucursal y los grupos visibles; aplica `VariantesOfrecidas` y `TipoPlatilloPublico`; descarta platillos sin variantes ofrecidas y categorías vacías; ordena categorías y platillos por orden y nombre (y id). Cubre: RF-01, RF-02, RF-03
- **`MenuPublicoDto`** (Application): `{ categorias: [{ id, nombre, platillos: [{ id, nombre, descripcion, tipo, varianteId?, precio?, precioDesde? }] }] }`; sin ningún otro dato. Cubre: RF-03, RF-04
- **`MenuPublicoController`** (WebApi): `GET menu` anónimo; 404 "Restaurante no disponible" y "Sucursal no disponible" vienen de los middlewares existentes. Cubre: RF-01, RF-05
- **Repositorio del menú público** (Infrastructure): tres o cuatro consultas fijas (menú, agotados de la sucursal, vínculos de grupos de platillo y de variante con sus opciones activas), bajo el filtro global del restaurante. Cubre: RF-01, RF-04
- **`apiMenu.ts`** (Frontend): `claveMenu(slug, sucursal)` y `obtenerMenu(slug, sucursal)` sin token, con `encodeURIComponent`. Cubre: RF-06
- **`MenuSucursal`** (Frontend): secciones por categoría, tarjetas con nombre, descripción y precio (`formatearPrecio`), "Desde $X" y "Pronto podrás elegirlo en línea" para los configurables, avisos de menú vacío y de error. Cubre: RF-06, RF-07, RF-08
- **`SucursalPublicaPagina`** (Frontend, 008): sustituye el aviso "pronto" por `MenuSucursal`; con la sucursal cerrada muestra su `estado` y deshabilita cantidades y "Continuar"; conserva la redirección de 008/RF-11. Cubre: RF-06, RF-09, RF-10
- **`ControlCantidad`** (Frontend): botones "Quitar uno de {platillo}" y "Agregar uno de {platillo}", límites 0–99, deshabilitado cuando la sucursal está cerrada. Cubre: RF-11
- **`carrito.ts`** (Frontend, puro + `sessionStorage`):
  - clave `carrito:{slug}:{sucursal}`, valor `{ [varianteId]: cantidad }`; lectura y escritura con `try/catch` (sin almacenamiento, el carrito vive en memoria);
  - `conciliar(carrito, menu)` → líneas con nombre y precio del menú y la lista de variantes quitadas;
  - `totalEnCentavos(lineas)` y `contarArticulos(lineas)`.
  Cubre: RF-12, RF-14, RF-15
- **`BarraTotal`** (Frontend): barra fija con "Total a pagar", el total formateado, "1 artículo"/"N artículos" y "Continuar" (habilitado con ≥ 1 artículo y la sucursal abierta). Cubre: RF-12, RF-13
- **`PedidoPagina`** (Frontend): `/r/{slug}/s/{sucursal}/pedido`; título "Tu pedido", líneas con nombre, cantidad, precio unitario y subtotal, total, "Seguir pidiendo", aviso de WhatsApp con `formatearWhatsApp`/`enlaceWhatsApp` (008), "Tu pedido está vacío" con "Ver el menú", y la redirección de RF-10. Cubre: RF-16, RF-17, RF-18

## Datos

- Sin tablas ni migraciones nuevas: se leen las de 005–011 (`categorias`, `platillos`, `variantes`, `platillos_agotados`, `variantes_agotadas`, `grupos_modificadores`, vínculos de grupos y `opciones_modificador`).
- Respuesta de ejemplo:
  ```json
  { "categorias": [ { "id": "…", "nombre": "Pozoles", "platillos": [
      { "id": "…", "nombre": "Pozole rojo", "descripcion": "Con tostadas", "tipo": "configurable", "precioDesde": 95.00 },
      { "id": "…", "nombre": "Agua de jamaica", "descripcion": null, "tipo": "simple", "varianteId": "…", "precio": 33.33 } ] } ] }
  ```
- Navegador: `sessionStorage["carrito:{slug}:{sucursal}"] = { "<varianteId>": 3 }`.

## Manejo de errores

- 404 `application/problem+json`: "Restaurante no disponible" (restaurante inexistente o inactivo) y "Sucursal no disponible" (sucursal inexistente, inactiva o de otro restaurante). Nunca 401/403: el endpoint es público.
- Frontend:
  - error al cargar el menú → "No se pudo cargar el menú. Inténtalo de nuevo." (el directorio conserva su manejo de la 008);
  - sucursal ausente del directorio → `Navigate` a `/r/{slug}` con `sucursalNoDisponible`;
  - `sessionStorage` no disponible o con datos corruptos → carrito vacío en memoria, sin error visible.

## Estrategia de pruebas

- **Domain (xUnit)**: `TipoPlatilloPublico` en tabla: 1 variante sin grupos → simple con su precio; 2 variantes → configurable con el menor precio; 1 variante con grupo visible → configurable; 0 variantes → nada (`012/RF-03`).
- **Application (xUnit, dobles en memoria)**: grupos inactivos o incompletos no cuentan; grupo vinculado sólo a una variante agotada no cuenta; platillo agotado y categoría vacía desaparecen (`012/RF-02`, `012/RF-04`).
- **WebApi (xUnit + `FabricaApi`)**:
  - 200 sin token con el orden de categorías y platillos y los campos exactos (`012/RF-01`, `012/RF-03`);
  - agotados por sucursal: lo agotado en Centro sí aparece en Norte (`012/RF-02`);
  - la respuesta no contiene grupos, opciones ni inactivos (`012/RF-04`);
  - 404 de restaurante y sucursal, y aislamiento A/B (`012/RF-05`, RNF-01).
- **Integración (PostgreSQL)**: el menú público con datos reales (agotados, vínculos de grupos y opciones activas) y el número fijo de consultas (RNF-04).
- **Frontend (Vitest)**: `carrito.ts` (límites, `totalEnCentavos` con 3 × 33.33 = 9999, conciliación que quita lo que ya no es simple, almacenamiento por sucursal y tolerancia a `sessionStorage` roto); `ControlCantidad`; `BarraTotal` (singular y plural, habilitación con $0.00).
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**:
  - el menú en la página de la sucursal, el configurable con "Desde" y el aviso (`012/RF-06`, `RF-07`);
  - menú vacío y error (`012/RF-08`);
  - sucursal cerrada con controles deshabilitados (`012/RF-09`);
  - + hasta 99 y − hasta 0, total y artículos, "Continuar" con un artículo de $0.00 (`012/RF-11`–`RF-13`);
  - recargar conserva las cantidades y otra sucursal no las ve (`012/RF-14`);
  - un platillo que dejó de estar a la venta se quita con el aviso (`012/RF-15`);
  - "Tu pedido" con líneas, total, "Seguir pidiendo", aviso de WhatsApp y vacío (`012/RF-16`–`RF-18`).
- **Playwright e2e-stack**: el administrador crea categoría y platillos (uno simple de $33.33 y uno con dos variantes), el cliente abre la sucursal desde el directorio, agrega 3 del simple, ve "Total a pagar $99.99", ve el configurable con "Desde" y llega a "Tu pedido".
- Todos los nombres llevan el prefijo `012/RF-NN:`.
