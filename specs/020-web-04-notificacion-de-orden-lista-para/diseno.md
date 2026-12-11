---
feature: 020-web-04-notificacion-de-orden-lista-para
estado: borrador
---
# Diseño: WEB-04: Notificación de Orden Lista para Entrega

## Enfoque elegido y alternativas descartadas

**Elegido: un campo booleano en `Pedido` y el envío dentro de `MarcarListaHandler`, con el mismo patrón que la
cancelación de 018.** El handler aplica la transición con `AccionTablero.AplicarAsync` (guarda, reintenta y avisa a
los tableros); sólo si hubo cambio envía el WhatsApp. Si el envío falla, marca `Pedido.AvisoListaFallido`, guarda
(con un reintento ante conflicto) y vuelve a avisar a los tableros. Caja lee el campo en su consulta y la tarjeta
muestra la etiqueta.

Descartadas:
- **Una tabla genérica de avisos al cliente** (pedido, tipo, éxito, fecha), que serviría también para la
  cancelación: más general, pero hoy sólo un aviso necesita quedar guardado; la cancelación ya informa a quien
  cancela en el momento. Se puede extraer cuando llegue un segundo caso.
- **Envío en segundo plano con cola y reintentos (outbox):** más robusto ante un proveedor lento, pero con el
  enviador provisional no aporta nada y añade infraestructura. Encaja mejor con HT-WA.
- **Aviso momentáneo para Cocina, como en 018:** quien tiene que vocear es Caja y la tarjeta desaparece de Cocina al
  marcarla; un aviso efímero se perdería.

## Arquitectura

- **Domain** (`Pedidos/Pedido.cs`): campo `AvisoListaFallido` y método `MarcarAvisoListaFallido()`.
- **Application** (`Features/Tablero/`):
  - `Acciones/MarcarListaHandler.cs`: deja de usar `EjecutarAsync`; usa `AplicarAsync`, envía y, si falla, marca.
  - `Acciones/MensajeLista.cs` (nuevo): texto exacto del WhatsApp.
  - `AccionTablero`: nuevo método público para guardar un cambio que no es de estado ni de pago (la marca) con el
    mismo reintento y aviso.
  - `ObtenerTableroCaja/`: `PedidoCajaDto` gana `AvisoListaFallido`.
- **Infrastructure**: columna en `pedidos` y migración `AgregarAvisoListaFallido`.
- **WebApi**: sin rutas nuevas; la respuesta de `…/lista` no cambia.
- **Frontend** (`apps/web/src/tablero/`): `apiTablero.ts` (`avisoListaFallido` en el pedido de Caja) y
  `PedidoCaja.tsx` (etiqueta).

## Componentes

- **`Pedido.AvisoListaFallido` (bool, `false` por defecto) y `Pedido.MarcarAvisoListaFallido()`** (Domain): pone el
  campo en `true`; repetirlo no cambia nada; no lanza por estado (si el pedido ya avanzó, la marca es inofensiva:
  Caja sólo la muestra en `ListaParaEntrega`). Cubre: RF-05
- **`MensajeLista.Texto(string nombre, int numero) → string`** (Application, estático): devuelve
  `¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a recogerla.`. Cubre: RF-01
- **`MarcarListaHandler`** (Application): `var (pedido, cambio) = await accion.AplicarAsync(id, p => p.MarcarLista(), ct)`;
  si `cambio`, busca la sucursal (`ISucursalRepository.ObtenerPorIdAsync`) y llama
  `IEnviadorWhatsApp.EnviarAsync(sucursal.WhatsApp, pedido.TelefonoCliente, MensajeLista.Texto(pedido.NombreCliente, pedido.Numero), CancellationToken.None)`.
  Un `false`, una excepción o una sucursal nula cuentan como fallo: log `Warning` con sólo el id del pedido (sin
  adjuntar la excepción, cuyo mensaje podría llevar el teléfono) y `accion.MarcarAsync(pedido.Id, p => p.MarcarAvisoListaFallido())`.
  Devuelve el mismo `AccionTableroDto` de 017 en todos los casos. Una transición inválida lanza antes de enviar.
  Cubre: RF-01, RF-02, RF-03, RF-04, RF-05, RF-09, RNF-01
- **`AccionTablero.MarcarAsync(Guid pedidoId, Action<Pedido> marca)`** (Application): carga, aplica la marca y guarda
  con `CancellationToken.None`; ante `ConflictoConcurrenciaException` descarta, recarga y reaplica una vez; si
  vuelve a fallar, o el pedido ya no existe, registra sólo el id del pedido y no lanza. Tras guardar, avisa a los
  tableros con `TipoCambioTablero.Actualizado` (mismo `AvisarAsync` privado). Cubre: RF-05, RF-08, RNF-02
- **`PedidoCajaDto.AvisoListaFallido`** y su mapeo en `ObtenerTableroCajaHandler` (Application). El JSON lo expone
  como `avisoListaFallido`. Cubre: RF-06
- **Persistencia** (Infrastructure): `PedidoConfiguration` mapea `AvisoListaFallido` a una columna booleana no nula
  con valor por defecto `false`, siguiendo la convención de nombres de las columnas existentes; migración
  `AgregarAvisoListaFallido`. Cubre: RF-05, RF-06
- **`PedidoCaja` en `apiTablero.ts`** gana `avisoListaFallido: boolean`; **`PedidoCaja.tsx`** muestra, si
  `estado === 'ListaParaEntrega' && avisoListaFallido`, un párrafo `role="status"` con clase `.avisoVocear` y el texto
  `⚠ No se pudo avisar por WhatsApp — vocear al cliente`, sólo con variables de tema. La vista se refresca con el
  aviso en tiempo real que ya invalida la consulta del tablero (017). Cubre: RF-07, RF-08, RNF-03
- **Documentación** (Art. 5): `docs/context/http/tablero.http` (el `POST …/lista` envía el aviso; el `GET …/caja`
  devuelve `avisoListaFallido`), `docs/GLOSSARY.md` y `docs/context/glossary.md` ("aviso de orden lista", "aviso
  de lista fallido") y `docs/context/architecture-map.md` (piezas nuevas). Cubre: RNF-04

## Datos

- Tabla `pedidos`: nueva columna booleana no nula `aviso_lista_fallido` (o el nombre que dicte la convención de
  `PedidoConfiguration`), por defecto `false`. Los pedidos existentes quedan en `false`.
- `GET …/tablero/caja`: cada pedido gana `"avisoListaFallido": false|true`.
- `POST …/tablero/pedidos/{id}/lista`: sin cambios en la petición ni en la respuesta.

## Manejo de errores

| Situación | Resultado |
|---|---|
| Transición inválida | 400 de 017; no se envía nada |
| Pedido inexistente | 404 de 017 |
| Ya estaba `ListaParaEntrega` | 200; sin envío ni marca |
| Enviador devuelve `false`, lanza o sucursal nula | 200 a Cocina; se marca `AvisoListaFallido`, se guarda y se avisa a los tableros; log `Warning` con el id |
| Conflicto al guardar la marca | se recarga y reaplica una vez; si persiste, log `Warning` con el id y 200 a Cocina |
| Conflicto en la transición | reintento y 409 de 017; no se envía nada |

## Estrategia de pruebas

- **Domain (xUnit):** `020/RF-05`: `MarcarAvisoListaFallido` pone `true` y es idempotente; un pedido nuevo empieza en
  `false`.
- **Application (xUnit, dobles):**
  - `020/RF-01`: al marcar "Lista" un pedido `EnPreparacion`, el enviador recibe el número de la sucursal, el
    teléfono del cliente y el texto exacto (nombre `Ana`, pedido `#7`).
  - `020/RF-02`: un pedido ya `ListaParaEntrega` no provoca envío; el envío ocurre después del guardado.
  - `020/RF-03`: "Lista" sobre `Confirmada` lanza la transición inválida y no envía.
  - `020/RF-04`: la respuesta es el `AccionTableroDto` de 017 con el envío correcto y con el fallido.
  - `020/RF-05`: enviador `false`, enviador que lanza y sucursal nula marcan `AvisoListaFallido`, guardan y avisan a
    los tableros dos veces (transición y marca).
  - `020/RF-09`: el log del fallo lleva el id y no el nombre, el teléfono ni el texto.
  - `020/RNF-02`: un conflicto al guardar la marca recarga y reaplica; dos conflictos registran y no lanzan.
- **Infrastructure (xUnit + PostgreSQL, `Category=Integracion`):** `020/RF-05`: la marca se guarda y se lee; los
  pedidos sin marca leen `false`.
- **WebApi (xUnit, `FabricaApi`):** `020/RF-06`: `GET …/tablero/caja` devuelve `avisoListaFallido` falso por defecto
  y verdadero tras un envío fallido (enviador de prueba que devuelve `false`); `020/RF-04`: `POST …/lista` responde
  200 con el mismo cuerpo de 017 aunque el envío falle.
- **Vitest:** `020/RF-07`: `PedidoCaja` muestra la etiqueta sólo con `ListaParaEntrega` y `avisoListaFallido`
  verdadero, y no la muestra en los otros casos.
- **Playwright simulado (`apps/web/e2e/`, `UI: sí`, escritorio y móvil):** `020/RF-07`: la vista Caja con un pedido
  listo y `avisoListaFallido: true` muestra la etiqueta y con `false` no; `020/RF-08`: tras un aviso en tiempo real
  simulado y la recarga de la consulta, la etiqueta aparece sin recargar la página.
- **Playwright e2e-stack (`apps/web/e2e-stack/`):** `020/RF-01`, `RF-06`: con el sistema levantado, Cocina marca
  "Lista" un pedido y Caja lo ve "Lista para entregar" sin la etiqueta (el enviador provisional siempre envía).
  El texto del WhatsApp no se puede leer desde el navegador; lo cubren las pruebas de Application.
