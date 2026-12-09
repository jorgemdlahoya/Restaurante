---
feature: 015-registro-del-pedido-web-con-datos-del-cl
estado: borrador
---
# Diseño: Registro del pedido web con datos del cliente y consentimiento (WEB-02b)

## Enfoque elegido y alternativas descartadas

- **Sin WEB-03 (decisión del usuario, A):** el pedido queda en `PendienteConfirmacion` y la pantalla lo dice; descartado (B) registrarlo como `Confirmada` sin código, porque salta la verificación del teléfono y obligaría a cambiar el comportamiento después.
- **Cierre (decisión del usuario, A):** margen de 30 minutos tras el cierre; descartados (B) rechazar todo con la sucursal cerrada y (C) aceptar siempre.
- **Arquitectura (decisión del usuario, A):** agregado `Pedido` y servicio de dominio `ValidadorPedido` (validación de líneas y precio), con un caso de uso `RegistrarPedidoWeb` que sólo adapta la entrada; descartado (B) poner las reglas en el caso de uso, porque el chatbot (US-03) tendría que duplicarlas.
- **Llamadas del agente (aceptadas con el diseño):**
  - clave de idempotencia generada por el navegador (uuid) y única por sucursal: un doble clic o un reintento devuelven el mismo pedido;
  - el navegador envía el precio unitario y el total que vio, para detectar cambios (P-31); el servidor responde 409 si el precio unitario de alguna línea difiere;
  - numeración con una tabla de secuencias por sucursal y día local, bloqueada con `SELECT … FOR UPDATE`;
  - el 409 de cierre reutiliza el texto del estado de atención (003/008);
  - México fijo (+52).

## Arquitectura

Sobre la Clean Architecture de 001–014:

- **Domain** (`Pedidos/`):
  - `Pedido` (agregado, `IEntidadDeRestaurante`, `IEntidadDeSucursal`): `Id`, `RestauranteId`, `SucursalId`, `Numero`, `FechaLocal`, `Canal` (`Web`), `Estado` (`PendienteConfirmacion`), `NombreCliente`, `TelefonoCliente`, `Total`, `CreadoEn`, `ClaveIdempotencia`, `Lineas`;
  - `LineaPedido` (copia: platillo, variante, opciones con costo, precio unitario, cantidad, subtotal) y `OpcionLineaPedido`;
  - `EstadoPedido` y `CanalPedido` (enums con la máquina de estados del backlog; aquí sólo se crea en `PendienteConfirmacion`);
  - `DatosCliente` (`Nombre`, `Telefono`): reglas de RF-02/RF-03 (`NombreCliente.Errores`, `TelefonoMexico.Normalizar`);
  - `ValidadorPedido`: con el menú ofrecido de la sucursal (variantes ofrecidas, grupos visibles por platillo y variante, opciones activas) valida cada línea y calcula su precio; devuelve líneas válidas con su copia y la lista de cambios (`quitada` / `precio`);
  - `Consentimiento` (`IEntidadDeRestaurante`): `Telefono`, `AceptadoEn`, `VersionAviso`, `SucursalId`, `Canal`;
  - `MargenCierre.Acepta(estadoAtencion, ahora)`: abierta, o cerró hace ≤ 30 min.
- **Application** (`Features/Pedidos/RegistrarPedidoWeb/`): comando, validador (FluentValidation para forma y RF-02/RF-08), handler que:
  1. comprueba sucursal (inactiva → 404) y margen de cierre (409);
  2. si la clave de idempotencia ya existe, devuelve ese pedido;
  3. obtiene el aviso vigente (014) o 409;
  4. carga el menú ofrecido (lecturas de 012/013) y llama a `ValidadorPedido`; si hay cambios → 409 con detalle;
  5. en una transacción: siguiente número, pedido con líneas y consentimiento.
  - `IPedidoRepository` (`ObtenerPorClaveAsync`, `SiguienteNumeroAsync(sucursalId, fechaLocal)`, `Agregar`, `GuardarCambiosAsync`) e `IConsentimientoRepository`.
- **Infrastructure**: tablas, configuraciones EF y migración `PedidosWeb`; `SiguienteNumeroAsync` con `INSERT … ON CONFLICT DO NOTHING` + `SELECT … FOR UPDATE` dentro de la transacción del guardado.
- **WebApi**: `PedidosPublicosController` en `api/r/{slug}/s/{sucursal}` con `[EndpointAnonimo]`, `POST pedidos`; `cantidad` con `JsonNumberHandling.Strict`; respuestas `201`, `200` (idempotencia), `400`, `404`, `409` (`application/problem+json` con extensión `cambios` y `total`).
- **Frontend** (`apps/web/src/publico/`): `apiPedidos.ts` (`registrarPedido`), `datosCliente.ts` (reglas espejo de RF-02), `FormularioPedido` y cambios en `PedidoPagina` (formulario, 409 de cambios, éxito, margen de cierre); `carrito.ts` gana `aplicarCambios`.

## Componentes

- **`NombreCliente` y `TelefonoMexico`** (Domain, puros): nombre 3–80 tras `Trim` con `^[\p{L}][\p{L}\s'’-]*$`; teléfono: quitar espacios, guiones y paréntesis, exigir 10 dígitos, devolver `+52XXXXXXXXXX`. Cubre: RF-02, RF-03
- **`ValidadorPedido`** (Domain, puro): entrada `MenuOfrecido` (por variante: platillo, nombres, precio, grupos que aplican con opciones activas) y líneas pedidas; salida líneas válidas (`LineaPedido` con copia y precio) y cambios; usa `GrupoCompleto`/reglas de mínimo y máximo; compara el precio esperado con el calculado. Cubre: RF-04, RF-05, RF-10, RNF-01, RNF-04
- **`Pedido`** (Domain): `Crear(restauranteId, sucursalId, numero, fechaLocal, canal, datosCliente, lineas, clave, ahora)` con total = Σ subtotales; estado inicial `PendienteConfirmacion`. Cubre: RF-01, RF-04, RF-05
- **`MargenCierre`** (Domain, puro): abierta o `ahora − ultimoCierre ≤ 30 min`. Cubre: RF-11
- **`Consentimiento`** (Domain). Cubre: RF-09
- **`ValidadorRegistrarPedidoWeb`** (Application): forma y reglas de RF-02 y RF-08 (400 por campo; claves `nombre`, `telefono`, `consentimiento`, `lineas`, `lineas[i].cantidad`). Cubre: RF-02, RF-08
- **`RegistrarPedidoWebHandler`** (Application): orden de comprobaciones del apartado Arquitectura; reutiliza `IDisponibilidadRepository` y `IGrupoModificadoresRepository`/`IOpcionModificadorRepository` (012/013) para armar el `MenuOfrecido`, `IProveedorAvisoPrivacidad` (014) y el estado de atención (003). Cubre: RF-01, RF-07, RF-09, RF-10, RF-11, RF-12
- **Persistencia** (Infrastructure): tablas `pedidos`, `lineas_pedido`, `opciones_linea_pedido`, `consentimientos`, `secuencias_pedido`; índice único `(sucursal_id, clave_idempotencia)` y `(sucursal_id, fecha_local, numero)`; filtro global de restaurante. Cubre: RF-06, RF-07, RNF-02, RNF-03
- **`PedidosPublicosController`** (WebApi). Cubre: RF-01, RF-12
- **`apiPedidos.ts` y `datosCliente.ts`** (Frontend): `registrarPedido(slug, sucursal, cuerpo)`; `ErrorCambiosPedido` con la lista de cambios; reglas de nombre y teléfono. Cubre: RF-14
- **`FormularioPedido`** (Frontend): campos, casilla con `textoConsentimiento` (de `obtenerAviso`, 014), enlace al aviso con `target="_blank"`, "Enviar pedido" con estado ocupado; clave de idempotencia creada al montar y conservada hasta el éxito. Cubre: RF-13, RF-14, RF-16
- **`PedidoPagina` ampliada** (Frontend): formulario bajo las líneas; 409 de cambios → "Tu pedido cambió" con la lista y `aplicarCambios` sobre el carrito; éxito → "Pedido #N registrado", total, aviso y WhatsApp, carrito vacío; margen de cierre → aviso y envío permitido; 409 de cierre o aviso → mensaje sin vaciar. Cubre: RF-15, RF-16, RF-17

## Datos

- `pedidos`: `id`, `restaurante_id`, `sucursal_id`, `numero int`, `fecha_local date`, `canal text`, `estado text`, `nombre_cliente varchar(80)`, `telefono_cliente varchar(16)`, `total numeric(10,2)`, `creado_en timestamptz`, `clave_idempotencia uuid`; únicos `(sucursal_id, clave_idempotencia)` y `(sucursal_id, fecha_local, numero)`.
- `lineas_pedido`: `id`, `pedido_id` (cascade), `orden`, `platillo_id`, `variante_id`, `nombre_platillo`, `nombre_variante`, `precio_unitario numeric(10,2)`, `cantidad int check 1..99`, `subtotal numeric(10,2)`.
- `opciones_linea_pedido`: `linea_id`, `opcion_id`, `nombre_grupo`, `nombre_opcion`, `precio_extra numeric(10,2)`.
- `consentimientos`: `id`, `restaurante_id`, `sucursal_id`, `telefono`, `aceptado_en`, `version_aviso`, `canal`, `pedido_id`.
- `secuencias_pedido`: `sucursal_id`, `fecha_local`, `ultimo_numero`; PK `(sucursal_id, fecha_local)`.
- Petición:
  ```json
  { "nombre": "José Ñúñez", "telefono": "55 1234 5678", "consentimiento": true,
    "claveIdempotencia": "6f1c…", "totalVisto": 260.00,
    "lineas": [ { "varianteId": "…", "opcionIds": ["…"], "cantidad": 2, "precioUnitario": 130.00 } ] }
  ```
- 409 de cambios: `{ "title": "El pedido cambió", "status": 409, "cambios": [ { "indice": 0, "tipo": "precio", "precioAnterior": 130.00, "precioNuevo": 135.00 }, { "indice": 1, "tipo": "quitada" } ], "total": 270.00 }`.

## Manejo de errores

- 400 `ValidationProblemDetails` por campo (RF-02, RF-08); mensajes: "El nombre debe tener al menos 3 caracteres", "El nombre no puede superar 80 caracteres", "El nombre sólo puede tener letras, espacios, apóstrofo y guion", "El teléfono debe tener 10 dígitos", "Debes aceptar el Aviso de Privacidad", "Agrega al menos un platillo", "La cantidad debe estar entre 1 y 99", "Hay platillos repetidos con la misma configuración".
- 404 "Restaurante no disponible" / "Sucursal no disponible".
- 409 "El pedido cambió" (con `cambios` y `total`), "Estamos cerrados, abrimos {día} a las {hora}" / "Estamos cerrados por el momento", "Aviso de privacidad no disponible".
- Frontend: errores por campo; 409 mostrados como aviso; error de red → "No se pudo enviar el pedido. Inténtalo de nuevo." sin vaciar el pedido.

## Estrategia de pruebas

- **Domain (xUnit)**: `NombreCliente` ("José Ñúñez" y "O'Neil-Pérez" válidos; "Al", "Juan123", "Ana!" inválidos) y `TelefonoMexico` ("55 1234 5678" → "+525512345678"; 9 dígitos o letras inválidos) (`015/RF-02`, `RF-03`); `ValidadorPedido` (precio con extras, variante agotada → `quitada`, opción de otro grupo → `quitada`, mínimo no cumplido → `quitada`, precio cambiado → `precio`, variante de otro restaurante → `quitada`) (`015/RF-04`, `RF-10`); `Pedido.Crear` con copias y total (`015/RF-05`); `MargenCierre` (abierta, 10 min tras el cierre, 31 min) (`015/RF-11`).
- **Application (xUnit, dobles)**: orden de comprobaciones; idempotencia; consentimiento con la versión del aviso; aviso no disponible → 409 (`015/RF-07`, `RF-09`).
- **WebApi (xUnit + `FabricaApi`)**: 201 con número; 400 por campo; total manipulado ignorado; 409 de cambios con detalle; 409 de cierre; 404; aislamiento A/B (`015/RF-01`, `RF-02`, `RF-08`, `RF-10`–`RF-12`).
- **Integración (PostgreSQL)**: transacción completa con consentimiento; números consecutivos por sucursal y día, sin repetir con 10 registros simultáneos; idempotencia con índice único; `numeric(10,2)` (`015/RF-05`, `RF-06`, `RF-07`, RNF-03).
- **Frontend (Vitest)**: reglas de `datosCliente.ts`; `aplicarCambios` del carrito; `FormularioPedido` (casilla, errores).
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**: formulario con casilla y enlace al aviso en otra pestaña (`015/RF-13`); validación en el navegador y 400 del servidor (`RF-14`); 409 de cambios y reenvío (`RF-15`); éxito con número, aviso y carrito vacío, doble clic con la misma clave (`RF-16`); margen de cierre y 409 de cierre (`RF-17`).
- **Playwright e2e-stack**: con el aviso de ejemplo montado, el cliente arma un pedido (un simple y un configurable), lo envía con "José Ñúñez" y "55 1234 5678" y ve "Pedido #1 registrado"; un segundo pedido es el #2.
- Todos los nombres llevan el prefijo `015/RF-NN:`.
