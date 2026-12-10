---
feature: 018-web-06-cancelacion-de-pedidos
estado: borrador
---
# Diseño: WEB-06: Cancelación de Pedidos

## Enfoque elegido y alternativas descartadas

**Elegido: dos transiciones de dominio y dos acciones explícitas.** El agregado `Pedido` gana
`CancelarEnCaja(motivo, usuarioId, ahora)` y `CancelarPorCliente(ahora)`, cada una con sus estados de origen
permitidos. Caja cancela con una acción más del tablero, que reutiliza el ejecutor `AccionTablero` de la 017
(carga en la sucursal del contexto, reintento ante conflicto y aviso a los tableros) y después envía el WhatsApp.
El cliente cancela con una acción más de su página de confirmación, que reutiliza las reglas de la 016
(`PedidoPorConfirmar`: pedido pendiente y vigente, recargas ante conflicto). En el frontend, un diálogo nuevo en la
tarjeta de Caja y un botón nuevo en la página de confirmación.

Alternativas descartadas:
- **Un endpoint genérico "cambiar estado"** (`PATCH /pedidos/{id}` con el estado destino): obligaría a repetir en
  el controlador qué roles y qué datos pide cada transición, y abriría la puerta a transiciones no previstas.
- **Borrar el pedido cancelado**: se perdería quién, cuándo y por qué (RN-W6.3), el número del día quedaría con un
  hueco sin explicación y un pedido cobrado no dejaría rastro de la devolución.
- **Una sola transición `Cancelar` con un parámetro "origen"**: mezcla dos reglas distintas (Caja sólo desde
  `Confirmada`/`EnPreparacion` con motivo y usuario; el cliente sólo desde `PendienteConfirmacion` vigente, sin
  usuario) en un método con ramas; dos métodos dejan cada regla legible y probada por separado.

## Arquitectura

Se mantiene la Clean Architecture de la constitución (Domain ← Application ← Infrastructure/WebApi), sin
dependencias nuevas.

```
Caja (React)                                  Cliente (React)
  PedidoCaja ─ "Cancelar" ─ DialogoCancelacion   ConfirmarPedidoPagina ─ "Cancelar pedido"
        │ POST …/tablero/pedidos/{id}/cancelacion        │ POST …/pedidos/{id}/cancelacion (público)
        ▼                                                ▼
  TableroController                              PedidosPublicosController
        ▼ MediatR                                        ▼ MediatR
  CancelarPedidoCajaHandler                      CancelarPedidoClienteHandler
    ├─ AccionTablero.AplicarAsync                  ├─ PedidoPorConfirmar (pendiente, vigente, recargas)
    │    ├─ Pedido.CancelarEnCaja                  └─ Pedido.CancelarPorCliente
    │    ├─ guardar (reintento 1 vez)
    │    └─ INotificadorTablero (Actualizado) ──► SignalR ──► tableros recargan y el pedido desaparece
    └─ IEnviadorWhatsApp ("Tu pedido #N fue cancelado. Motivo: …")
```

Flujo de Caja: guardar → avisar a los tableros → enviar WhatsApp → responder. El WhatsApp va después del guardado y
fuera de cualquier transacción: un fallo del envío nunca deshace la cancelación (RNF-03). Las vistas Cocina y Caja
ya filtran por estado (017), así que un pedido `Cancelada` sale de ellas al recargar la lista tras el aviso.

## Componentes

### Dominio

- **Pedido (ampliado)**: propiedades `DateTimeOffset? CanceladoEn`, `Guid? CanceladoPorUsuarioId`,
  `string? MotivoCancelacion`.
  - `CancelarEnCaja(string motivo, Guid usuarioId, DateTimeOffset ahora)`: desde `Confirmada` o `EnPreparacion`
    pasa a `Cancelada` y fija los tres campos; `Pagado` y `PagadoEn` no cambian. Cualquier otro estado (también
    `Cancelada`: no es idempotente, RN-W6.1) → `TransicionInvalidaException(Estado, Cancelada)`, cuyo mensaje es
    "El pedido no se puede pasar de {Visible(desde)} a Cancelada". Motivo vacío o de más de 200 caracteres →
    `ArgumentException` (el validador lo rechaza antes; el dominio protege su invariante).
  - `CancelarPorCliente(DateTimeOffset ahora)`: desde `PendienteConfirmacion` no vencido pasa a `Cancelada` con
    `CanceladoEn = ahora`, `CanceladoPorUsuarioId = null` y `MotivoCancelacion = "Cancelado por el cliente"`
    (constante `Pedido.MotivoCanceladoPorCliente`). Otro estado → `TransicionInvalidaException`; pendiente vencido →
    la misma excepción (el handler lo trata antes, ver abajo).
  - `Confirmar()` ya rechaza cualquier estado distinto de `PendienteConfirmacion`; no cambia.
  Cubre: RF-04, RF-05, RF-15, RF-16, RF-18

### Application

- **MotivoCancelacion (enum) y TextosMotivoCancelacion**: `IngredienteAgotado` → "Se agotó un ingrediente",
  `PedidoCliente` → "El cliente lo pidió", `Duplicado` → "Pedido duplicado", `SucursalNoAtiende` → "La sucursal no
  puede atenderlo", `Otro` → el `detalle` recortado. Lo que se guarda en `MotivoCancelacion` y se escribe en el
  WhatsApp es ese texto. Cubre: RF-04, RF-10
- **CancelarPedidoCajaCommand(Guid PedidoId, MotivoCancelacion? Motivo, string? Detalle)** y su validador
  (FluentValidation): id no vacío; `Motivo` presente y valor definido del enum; con `Otro`, `Detalle` recortado de
  1 a 200 caracteres; sin `Otro`, `Detalle` se ignora. Fallo → `ValidationException` → 400 "Solicitud inválida".
  Cubre: RF-06
- **AccionTablero (ampliado)**: se extrae `Task<(Pedido Pedido, bool Cambio)> AplicarAsync(Guid pedidoId,
  Action<Pedido> transicion, CancellationToken ct)` con la lógica actual (carga, transición, guardado con un
  reintento, 409 al segundo conflicto, aviso `Actualizado`); `EjecutarAsync` queda como
  `AplicarAsync` + `Dto(...)`, sin cambiar su comportamiento. Un reintento que recarga un pedido ya `Cancelada` por
  otro cajero recibe la `TransicionInvalidaException` → 400. Cubre: RF-08, RF-09, RNF-05
- **CancelarPedidoCajaHandler**: obtiene el usuario del contexto (`IUsuarioActual.Id`) y la hora de
  `TimeProvider`; llama a `AplicarAsync` con `p => p.CancelarEnCaja(texto, usuarioId,
  ahora)`; si hubo cambio, busca la sucursal del pedido (su `WhatsApp`, como `ServicioCodigoPedido` de la 016) y
  envía "Tu pedido #{Numero} fue cancelado. Motivo: {texto}." al `TelefonoCliente`. `avisoEnviado` es el `bool`
  del envío; una excepción del enviador se captura, se registra con `LogWarning` sólo con el id del pedido y da
  `false`. Responde `CancelacionPedidoDto(Guid Id, string Estado, bool Pagado, bool AvisoEnviado)`.
  Cubre: RF-04, RF-09, RF-10, RF-11, RNF-02, RNF-03
- **CancelarPedidoClienteCommand(Guid PedidoId)** + validador (id no vacío) y **CancelarPedidoClienteHandler**:
  dentro de `PedidoPorConfirmar.ConRecargasAsync`, carga con `PedidoPorConfirmar.ObtenerAsync` (404 si no es de la
  sucursal del contexto), exige pendiente con la regla de `ExigirPendienteAsync` (`Expirada` o vencido → se expira
  si hace falta y 409 "Tu pedido expiró. Vuelve a hacerlo"; otro estado → 409 "Este pedido ya no se puede
  cancelar"), llama a `CancelarPorCliente(ahora)` y guarda. No envía WhatsApp ni avisa a los tableros. Para dar el
  mensaje propio, `ExigirPendienteAsync` gana un parámetro opcional con el mensaje de "otro estado" (por defecto el
  actual "Este pedido ya no se puede confirmar"), y `MensajesVerificacion` la constante `NoSePuedeCancelar`.
  Responde el mismo DTO público que `GET pedidos/{id}` para que la página pinte el estado nuevo.
  Cubre: RF-15, RF-16, RNF-05
- **ObtenerPedidoPublico (016)**: sin cambios de contrato; ya devuelve `estado`, que ahora puede ser `Cancelada`.
  Cubre: RF-17
- **ConfirmarPedidoWeb y ReenviarCodigoPedido (016)**: sin cambios; `ExigirPendienteAsync` ya rechaza `Cancelada`
  con 409 "Este pedido ya no se puede confirmar" antes de enviar nada. Las pruebas lo fijan. Cubre: RF-18

### Infrastructure

- **Configuración EF de Pedido**: columnas `cancelado_en` (`timestamptz`, nula), `cancelado_por_usuario_id`
  (`uuid`, nula, sin clave foránea, igual que el resto de referencias a usuarios de auditoría del proyecto) y
  `motivo_cancelacion` (`varchar(200)`, nula). Migración `AgregarCancelacionPedido`. El token de concurrencia
  existente del pedido cubre la cancelación. Cubre: RF-04, RF-15
- **EnviadorWhatsAppRegistro**: sin cambios en esta feature (ver la nota sobre su registro en "Manejo de
  errores").

### WebApi

- **TableroController**: `POST pedidos/{id:guid}/cancelacion` con cuerpo `{ motivo, detalle }` (`motivo` como texto
  del enum: `"IngredienteAgotado"`, …, `"Otro"`), con la misma autorización que "Pagado" y "Entregada" de la vista
  Caja: `[RequiereRol(Rol.AdministradorGeneral, Rol.AdministradorSucursal, Rol.Cajero)]` y el filtro de sucursal
  de la 017 (sin acceso → 404). Un `motivo`
  desconocido llega como nulo/indefinido y lo rechaza el validador (400). Responde 200 con
  `CancelacionPedidoDto`. Cubre: RF-04, RF-06, RF-07, RF-08
- **PedidosPublicosController**: `POST pedidos/{id:guid}/cancelacion`, anónimo como confirmación y reenvío (el id
  del pedido, no adivinable, es la credencial del enlace privado). Responde 200 con el DTO público.
  Cubre: RF-15, RF-16

### Frontend: Caja

- **presentacion.ts (ampliado)**: `MOTIVOS_CANCELACION`, la lista ordenada `{ valor, texto }` de los cinco motivos
  con los textos de RF-02. Cubre: RF-02
- **apiTablero.ts (ampliado)**: `cancelarPedido(slug, sucursal, id, { motivo, detalle })` →
  `{ id, estado, pagado, avisoEnviado }`, con el mismo manejo de errores que las demás acciones. Cubre: RF-04
- **DialogoCancelacion.tsx (nuevo)**: mismo patrón que `DialogoCobro` (`role="dialog"`, `aria-modal`, foco inicial
  en el primer motivo, Escape = "Volver"). Título "Cancelar el pedido #N"; `fieldset` con cinco radios; con "Otro",
  un `textarea` etiquetado "Escribe el motivo" con `maxLength=200`; si `pagado`, el aviso "⚠ Este pedido ya se cobró:
  devuelve {formatearPrecio(total)} al cliente."; botones "Volver" y "Sí, cancelar pedido" (deshabilitado hasta que
  el motivo sea válido; mientras se envía, deshabilitado y con "Cancelando…"). Botones de 44 px y variables de tema.
  Cubre: RF-02, RF-03, RNF-04
- **PedidoCaja.tsx (ampliado)**: botón "Cancelar" (estilo secundario de peligro) sólo si el estado es
  `Confirmada` o `EnPreparacion`; abre `DialogoCancelacion`. Al confirmar llama a `cancelarPedido`; en éxito
  avisa a la página con `onCancelado(numero, telefono, avisoEnviado)` e invalida la consulta del tablero; en error
  cierra el diálogo, muestra el mensaje con `mensajeDeAccion` en la tarjeta (como las demás acciones) e invalida la
  consulta. Cubre: RF-01, RF-12, RF-13
- **TableroCajaPagina.tsx (ampliado)**: guarda el último aviso de cancelación y lo muestra arriba de la lista
  (`role="status"`) con el texto de RF-12 y un botón "✕" (`aria-label="Cerrar aviso"`). Un aviso nuevo reemplaza
  al anterior. Cubre: RF-12
- **TableroCocinaPagina / TarjetaCocina**: sin botón de cancelar; ya dejan de mostrar el pedido al recargar tras el
  aviso en tiempo real (017). Cubre: RF-07, RF-09

### Frontend: Cliente

- **apiPedidos.ts (ampliado)**: `cancelarPedido(slug, sucursal, id)` → el pedido público. Cubre: RF-15
- **ConfirmarPedidoPagina.tsx (ampliado)**:
  - Con el pedido pendiente: botón secundario "Cancelar pedido" debajo de "Reenviar código"; al pulsarlo, una
    pregunta en línea (o diálogo con el mismo patrón) "¿Seguro que quieres cancelar el pedido #N?" con "Sí,
    cancelar" y "Volver".
  - Éxito: pinta el pedido devuelto; con estado `Cancelada` muestra el encabezado "Pedido #N cancelado" sin
    formulario de código ni botones.
  - Error 409/400: muestra el mensaje e invalida la consulta del pedido para pintar su estado real.
  - Al cargar un pedido `Cancelada` muestra "Pedido #N cancelado" en vez de "Este pedido ya no se puede
    confirmar" (los demás estados no cambian).
  Cubre: RF-14, RF-15, RF-16, RF-17, RNF-04

## Datos

Tabla `pedidos`, tres columnas nuevas y nulas (los pedidos existentes quedan con nulos):

| Columna | Tipo | Contenido |
|---|---|---|
| `cancelado_en` | `timestamptz` | Momento de la cancelación (UTC, de `TimeProvider`) |
| `cancelado_por_usuario_id` | `uuid` | Usuario de Caja que canceló; nulo si canceló el cliente |
| `motivo_cancelacion` | `varchar(200)` | Texto del motivo de la lista, el texto libre de "Otro", o "Cancelado por el cliente" |

Se guarda el texto y no el código del motivo: es lo que se envió al cliente y lo que pide RN-W6.3; un informe por
categoría queda fuera de alcance (mi decisión). Un pedido cancelado y `pagado = true` significa que hubo que
devolver el dinero; no hay tabla de devoluciones. La transición a `Cancelada` no toca `pagado` ni `pagado_en`.

## Manejo de errores

| Caso | Respuesta | Mensaje |
|---|---|---|
| Caja: estado no cancelable (`ListaParaEntrega`, `Entregada`, `Cancelada`, `Expirada`, `PendienteConfirmacion`) | 400 | "El pedido no se puede pasar de {estado} a Cancelada" |
| Caja: sin motivo, motivo desconocido, "Otro" sin texto o > 200 | 400 | "Solicitud inválida" con los errores del validador |
| Caja: sin sesión | 401 | — |
| Caja: rol sin permiso (p. ej. cocinero) | 403 | — |
| Caja: sucursal sin acceso; caja o cliente: pedido inexistente o de otra sucursal | 404 | "Pedido no encontrado" |
| Caja: dos conflictos de concurrencia seguidos | 409 | "El pedido cambió. Actualiza el tablero" |
| Caja: el WhatsApp devuelve `false` o lanza | 200 | `avisoEnviado: false`; log `Warning` con el id del pedido |
| Caja: el aviso a los tableros falla | 200 | Igual que en la 017: se registra y no cambia la respuesta |
| Cliente: pedido expirado o pendiente vencido | 409 | "Tu pedido expiró. Vuelve a hacerlo" |
| Cliente: pedido en cualquier otro estado no pendiente | 409 | "Este pedido ya no se puede cancelar" |
| Cliente: conflictos tras las recargas de la 016 | 409 | "Inténtalo de nuevo" |
| Confirmar o reenviar código de un pedido cancelado | 409 | "Este pedido ya no se puede confirmar" |

Ningún log ni aviso en tiempo real lleva nombre, teléfono, motivo ni texto del WhatsApp (RNF-02). El
`EnviadorWhatsAppRegistro` provisional sigue registrando teléfono y texto como hoy; enmascararlo es un pendiente
anterior a esta feature y no se toca aquí.

En el frontend, Caja muestra los errores en la tarjeta (RF-13) y recarga; la página del cliente muestra el mensaje
y recarga el pedido (RF-16). Un error de red sin respuesta se trata como en las acciones existentes.

## Estrategia de pruebas

Todas las pruebas llevan el RF en el nombre: `"018/RF-NN: …"`.

- **Dominio (xUnit, `Restaurante.Domain.Tests`)**:
  - `018/RF-04`: `CancelarEnCaja` desde `Confirmada` y desde `EnPreparacion` deja `Cancelada`, fecha, usuario y
    motivo; con `Pagado` verdadero lo conserva junto a `PagadoEn`.
  - `018/RF-05`: `CancelarEnCaja` desde `ListaParaEntrega`, `Entregada`, `Cancelada`, `Expirada` y
    `PendienteConfirmacion` lanza `TransicionInvalidaException` con "El pedido no se puede pasar de … a Cancelada"
    y no cambia nada (teoría con los cinco estados).
  - `018/RF-15`: `CancelarPorCliente` desde pendiente vigente deja `Cancelada`, usuario nulo y "Cancelado por el
    cliente".
  - `018/RF-16`: `CancelarPorCliente` desde `Confirmada` lanza y no cambia nada.
- **Application (xUnit con dobles, como en la 017)**:
  - `018/RF-06`: validador: sin motivo, valor fuera del enum, "Otro" vacío, sólo espacios y 201 caracteres →
    inválido; "Otro" con 200 caracteres y cada motivo de lista → válido.
  - `018/RF-10`: el handler envía exactamente "Tu pedido #7 fue cancelado. Motivo: Se agotó un ingrediente." desde
    el WhatsApp de la sucursal al teléfono del cliente y responde `AvisoEnviado = true`; con "Otro" el motivo es el
    detalle recortado.
  - `018/RF-11`: enviador que devuelve `false` y enviador que lanza → pedido `Cancelada` guardado,
    `AvisoEnviado = false`, log sin teléfono ni texto.
  - `018/RF-09`: tras cancelar se notifica `Actualizado` una vez con el id del pedido.
  - `018/RF-08`: conflicto en el primer guardado y pedido ya cancelado al recargar → 400; dos conflictos → 409.
  - `018/RF-15` / `018/RF-16`: handler del cliente: pendiente vigente → cancelado sin enviar ni notificar;
    confirmado → 409 "Este pedido ya no se puede cancelar"; pendiente vencido → se expira y 409 "Tu pedido expiró.
    Vuelve a hacerlo".
  - `018/RF-18`: confirmar y reenviar código de un pedido `Cancelada` → 409 sin envío.
  - `AccionTablero`: las pruebas de la 017 siguen pasando sin cambios tras extraer `AplicarAsync`.
- **WebApi (integración con Testcontainers PostgreSQL)**:
  - `018/RF-04`: cajero cancela un pedido `EnPreparacion` → 200, columnas guardadas en la base, `pagado` intacto.
  - `018/RF-07`: cocinero → 403; sin sesión → 401.
  - `018/RF-05`: pedido `ListaParaEntrega` → 400.
  - `018/RF-06`: "Otro" sin detalle → 400 "Solicitud inválida".
  - `018/RF-08`: pedido de otra sucursal → 404; cajero sin acceso a la sucursal de la ruta → 404.
  - `018/RF-15` / `018/RF-16`: el cliente cancela su pedido pendiente → 200 `Cancelada`; un pedido confirmado →
    409.
  - Migración aplicada sobre una base con pedidos existentes: columnas nulas.
  - `018/RNF-05`: la expiración masiva de pendientes (`ExecuteUpdate` en `PedidoRepository`, que no pasa por el
    agregado) y la cancelación del cliente sobre el mismo pedido: el estado final es `Expirada` o `Cancelada`,
    nunca una mezcla, y la petición perdedora recibe 409, no 500.
- **Vitest + Testing Library**:
  - `018/RF-01`: `PedidoCaja` muestra "Cancelar" en `Confirmada` y `EnPreparacion`, no en `ListaParaEntrega`.
  - `018/RF-02`: `DialogoCancelacion` lista los cinco motivos, el texto aparece sólo con "Otro" y el botón se
    habilita sólo con motivo válido.
  - `018/RF-03`: con `pagado` muestra el aviso de devolución con el total formateado; sin pagar no.
  - `018/RF-12`: aviso con y sin `avisoEnviado` (con el teléfono) y cierre con "✕".
  - `018/RF-13`: error del servidor → mensaje en la tarjeta.
  - `018/RF-14`, `018/RF-15`, `018/RF-16`, `018/RF-17`: página del cliente: botón y pregunta, estado cancelado tras
    cancelar, recarga ante 409, carga de un pedido `Cancelada`.
- **Playwright simulado (`apps/web/e2e/`, escritorio y móvil)**, con `simularTableroCaja`/`simularHub` de la 017
  ampliados con la acción de cancelar:
  - `018/RF-02` / `018/RF-12`: el cajero cancela un pedido "En preparación" con "Otro" y texto, ve el aviso "Se
    avisó al cliente" y el pedido desaparece.
  - `018/RF-03` / `018/RF-12`: cancela un pedido pagado, ve la advertencia de devolución y, con
    `avisoEnviado: false`, el aviso con el teléfono.
  - `018/RF-13`: la API responde 400 y el mensaje aparece en la tarjeta.
  - `018/RF-07`: con rol cocinero no aparece "Cancelar" en Cocina.
  - `018/RF-14` / `018/RF-15`: el cliente cancela su pedido pendiente y ve "Pedido #N cancelado".
  - `018/RF-17`: abrir el enlace de un pedido cancelado muestra "Pedido #N cancelado". La prueba existente de la
    016 que carga un pedido `Cancelada` y espera "Este pedido ya no se puede confirmar"
    (`e2e/confirmacionPedido.spec.ts`) se actualiza al texto nuevo: es el cambio de comportamiento que pide RF-17.
- **Playwright completo (`apps/web/e2e-stack/`, bloquea la última `/aceptar`)**:
  - `018/RF-09` / `018/RF-10`: con la vista Cocina abierta en otra página, el cajero cancela un pedido "En
    preparación"; desaparece de Cocina en menos de 2 s (RNF-01) y el log del enviador de WhatsApp contiene el
    mensaje de cancelación.
  - `018/RF-15`: el cliente cancela su pedido antes de verificarlo; nunca aparece en Cocina y el intento de
    confirmarlo después es rechazado.
