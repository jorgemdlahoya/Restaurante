---
feature: 024-us-02a-agregar-articulos-y-cantidades-al
estado: borrador
---
# Diseño: US-02a: Agregar artículos y cantidades al carrito por WhatsApp

## Enfoque elegido y alternativas descartadas

**Elegido (A): el carrito en tablas propias.** Dos tablas nuevas, `carritos_whatsapp` y `lineas_carrito_whatsapp`,
por sucursal y teléfono, con su propia caducidad de 2 horas. La conversación de la 023 sólo recuerda si el bot espera
una cantidad y de qué variante. Los precios no se copian al carrito: se leen del menú en cada respuesta. Mantiene el
carrito separado de los pedidos reales y deja a US-03 (convertir el carrito en pedido con `ValidadorPedido`) y a US-04
(editar líneas) un modelo limpio, con el mismo patrón de tablas por sucursal que ya usan bandeja, conversación y bajas.

Descartadas:
- **B. El carrito como bloque JSON dentro de la conversación**: menos piezas, pero mezcla dos caducidades (30 min y
  2 h) y obliga a US-03 y US-04 a leer y reescribir el bloque entero en cada cambio.
- **C. Un pedido en «borrador»**: reutiliza la tabla de pedidos, pero habría que excluir los borradores del tablero,
  la impresión, la numeración diaria y la expiración de pedidos; un carrito abandonado podría llegar a cocina.

Otras decisiones tomadas en el análisis (con el usuario):
- Alcance A: se elige la variante en esta feature; los modificadores quedan para US-02b. Un platillo que exige
  modificadores muestra «Este platillo aún no se puede pedir por WhatsApp.».
- «Terminar pedido» muestra el resumen con el aviso de que el cierre llega pronto y conserva el carrito.
- El carrito dura 2 horas sin cambios y la bienvenida lo recuerda.

Decisiones del analista (propuestas en la conversación sin objeción):
- Cantidad por botón o texto, con palabras de «uno» a «diez»; «CANCELAR» vacía el carrito; «Ver carrito» y «Terminar»
  muestran el mismo resumen; las líneas agotadas se marcan «ya no disponible».
- Máximo **20 líneas** por carrito (RF-09): mantiene el resumen muy por debajo de los 4096 caracteres de un texto de
  WhatsApp; la web no tiene un tope de líneas, pero allí no hay ese límite de mensaje. Las líneas «ya no disponible»
  cuentan (no se pueden quitar hasta US-04), por eso el mensaje del tope sugiere CANCELAR.
- CARRITO y TERMINAR escritos son comandos: funcionan aunque la conversación de 30 min haya caducado. Fuera de
  horario, todo salvo BAJA y CANCELAR recibe el mensaje de cerrado.
- El paréntesis con la variante depende del catálogo (variantes activas), no del stock.
- El recordatorio de la bienvenida va como un segundo mensaje con botones, porque una lista de WhatsApp no admite
  botones (RF-18).
- Con más de 10 variantes que se pueden pedir, la lista muestra las 10 primeras en el orden del menú (límite de filas
  de WhatsApp; hoy ningún platillo se acerca).
- «artículos» = suma de cantidades de las líneas a la venta; con 1 se escribe «1 artículo».

## Arquitectura

Extiende el bot de la 023; no cambia la recepción, la bandeja, el procesador ni el buzón.

```
ProcesadorBandejaWhatsApp ──▶ AtenderMensajeWhatsAppCommand ──▶ BotMenuWhatsApp
                                                                   │ InterpreteMensajeCliente (+ CANCELAR, CARRITO,
                                                                   │   TERMINAR, cantidades, ids agr/var/cant/…)
                                                                   ├──▶ BotCarritoWhatsApp (nuevo)
                                                                   │       ├─ ICarritoWhatsAppRepository
                                                                   │       ├─ MenuWhatsApp (+ variantes pedibles)
                                                                   │       └─ ResumenCarritoWhatsApp
                                                                   └──▶ IMensajeroWhatsApp (buzón)
ProcesadorBandejaWhatsApp.PurgarSiTocaAsync ──▶ PurgarCarritosWhatsAppCommand (junto a la purga del buzón)
```

Orden de decisión en `BotMenuWhatsApp` (extiende el de la 023):
1. **BAJA**: baja de avisos + vaciar carrito + terminar conversación (RF-20).
2. Sucursal o restaurante inactivos → texto de inactiva.
3. **CANCELAR**: vaciar carrito, dejar de esperar cantidad, respuesta + categorías (RF-19). Funciona también fuera de
   horario.
4. **Reintento de un agregado**: si el carrito tiene `ultimo_mensaje_aplicado` igual al id de WhatsApp de este
   mensaje, no se reinterpreta nada: se reenvía la confirmación con el carrito actual (ver «Manejo de errores»).
5. **Fuera de horario**: todo lo demás (bienvenida, selecciones, CARRITO, TERMINAR, número escrito, texto mientras se
   espera cantidad) → mensaje de cerrado, y se borra la espera (RF-12, 023/RF-11).
6. **CARRITO** / **TERMINAR** escritos → resumen (RF-13, RF-15, RF-16), **aunque la conversación de 30 min haya
   caducado**: son comandos, como MENÚ, CANCELAR y BAJA.
7. Bienvenida (conversación no vigente, saludo o MENÚ) → como hoy, + recordatorio si hay carrito (RF-18).
8. Selección de lista o botón (ids de la 023 + nuevos) → navegación o carrito.
9. Si la conversación vigente espera cantidad: cantidad válida → agregar (RF-05); cualquier otra cosa → re-preguntar
   (RF-06).
10. Ayuda (RF-21).

Toda acción que no sea la espera de cantidad borra la espera (`VarianteEnEspera = null`).

## Componentes

- **InterpreteMensajeCliente** (extendido): nuevas intenciones `Cancelar` («cancelar»), `VerCarrito` («carrito»),
  `Terminar` («terminar») y `Cantidad(int)`. La cantidad se lee del **texto original recortado** (no del normalizado
  de la 023, que convertiría «-1» en «1» y «2.5» en «2 5»): sólo dígitos (`^[0-9]{1,3}$`), o una palabra de «uno»/«una»
  a «diez» comparada ya normalizada. Cualquier otra cosa («-1», «2.5», «1 000», «x3») no es cantidad. El rango 1–99 lo
  valida el bot. Cubre: RF-05, RF-06, RF-13, RF-15, RF-19, RF-21
- **PaginadorListasWhatsApp / SeleccionLista** (extendidos): ids nuevos, con GUID en formato `N`:
  `agr:{platilloId}` (Agregar), `var:{varianteId}` (fila de variante), `cant:{varianteId}:{n}` (botón de cantidad,
  autosuficiente para que un botón viejo siga funcionando), `carrito` (Ver carrito), `terminar` (Terminar pedido);
  «Agregar más» reutiliza `volver:cats`. Cubre: RF-01, RF-03, RF-04, RF-10, RF-13, RF-15, RF-18
- **MenuWhatsApp** (extendido): por cada platillo, sus variantes «pedibles por WhatsApp»: las variantes a la venta
  (`VariantesOfrecidas`) sin un grupo obligatorio visible propio, y ninguna si el platillo tiene un grupo obligatorio
  visible global. «Obligatorio visible» = grupo vinculado, activo y completo (`GruposVisibles.Filtrar`, la misma regla
  que la web) con `Minimo > 0`. Cubre:
  RF-01, RF-02, RF-03, RF-11, RNF-02
- **DetallePlatilloWhatsApp / BotMenuWhatsApp** (extendidos): el detalle lleva los botones `Agregar` · `Ver platillos`
  · `Ver categorías` (máximo 3 de WhatsApp) cuando el platillo tiene alguna variante pedible; si no, el cuerpo de los
  botones es «Este platillo aún no se puede pedir por WhatsApp.» sin «Agregar». La ayuda cambia de texto. Cubre: RF-01,
  RF-02, RF-21
- **BotCarritoWhatsApp** (nuevo, Application): atiende `agr:`, `var:`, `cant:`, la cantidad escrita, `carrito`,
  `terminar`, CANCELAR y el vaciado por BAJA.
  - `agr:` con 2+ variantes pedibles → lista «¿Qué tamaño quieres?» (título = nombre de la variante, descripción =
    precio, botón de lista «Ver tamaños»); con 1 → pregunta de cantidad. Guarda `VarianteEnEspera`.
  - `var:` → pregunta de cantidad y guarda `VarianteEnEspera`.
  - `cant:` o cantidad escrita → valida 1–99, comprueba que la variante siga pedible (si no → RF-11), aplica
    `CarritoWhatsApp.Agregar` y responde la confirmación con los tres botones.
  - Usa `ResumenCarritoWhatsApp` para totales y textos.
  Cubre: RF-03, RF-04, RF-05, RF-06, RF-07, RF-08, RF-09, RF-10, RF-11, RF-12, RF-13, RF-15, RF-16, RF-19, RF-20
- **ResumenCarritoWhatsApp** (nuevo, Application): combina las líneas con el menú actual: precio vigente, «ya no
  disponible» si la variante no está a la venta, nombre del platillo (de `TituloWhatsApp`/nombre completo según el
  límite del texto) con la variante entre paréntesis según el **catálogo**, no la existencia: el paréntesis va si el
  platillo tiene más de una variante activa (`Activa`), aunque alguna esté agotada o exija modificadores, para que el
  texto no cambie con el stock; artículos y total con `FormatoMonto`. Nombres y número de variantes activas se leen del
  catálogo para todas las líneas (también las que ya no están a la venta).
  Cubre: RF-10, RF-13, RF-14, RF-15, RF-18, RNF-02
- **TextosBotWhatsApp** (extendido): todos los textos fijos de los RF (pregunta de tamaño y de cantidad, error de
  cantidad, tope de 99 y de 20 líneas, confirmación, resumen, cierre próximo, carrito vacío, recordatorio, cancelación,
  ayuda, no se puede pedir). Cubre: RF-02 a RF-21
- **Bienvenida** (en `BotMenuWhatsApp`): tras la lista de categorías, si el carrito vigente no está vacío, envía
  «Tienes {n} artículos en tu carrito ({total}).» con botones `Ver carrito` · `Terminar pedido`. Cubre: RF-18
- **CarritoWhatsApp** (Domain, `IEntidadDeSucursal`): `Crear(restauranteId, sucursalId, telefono, ahora)`;
  `Agregar(varianteId, cantidad, idMensaje, ahora)` → resultado `Agregada | Sumada | ExcedeMaximoPorLinea(actual) |
  ExcedeMaximoLineas`; `Vaciar()`; `EstaVigente(ahora)` (`ahora - UltimoCambio < 2 h`); constantes
  `MaximoPorLinea = 99`, `MaximoLineas = 20`, `Vigencia = 2 h`. Sólo `Agregar` cambia `UltimoCambio`. Cubre: RF-07,
  RF-08, RF-09, RF-17
- **LineaCarritoWhatsApp** (Domain): `VarianteId`, `Cantidad`, `OpcionIds` (lista vacía en esta feature; la usará
  US-02b para la regla «misma configuración»). Cubre: RF-07
- **ConversacionWhatsApp** (extendida): `VarianteEnEspera` (`Guid?`), `EsperarCantidad(varianteId)`,
  `DejarDeEsperar()`; `Terminar()` también la borra. Una espera sólo vale dentro de una conversación vigente (30 min);
  un número escrito con la conversación caducada recibe la bienvenida (023/RF-14). Cubre: RF-05, RF-06, RF-19
- **ICarritoWhatsAppRepository** (Application) + **CarritoWhatsAppRepository** (Infrastructure):
  `ObtenerAsync(telefono)` (filtrado por la sucursal del contexto, con sus líneas), `Agregar(carrito)`,
  `Quitar(carrito)`, `BorrarCaducadosAsync(limite)` (sin contexto, `IgnoreQueryFilters`, por lotes). Un carrito
  caducado que se lee se trata como vacío y se borra. Cubre: RF-16, RF-17, RF-19, RF-20
- **PurgarCarritosWhatsAppCommand** (Application): borra los carritos con `ultimo_cambio` de hace más de 2 h; lo lanza
  el procesador de la bandeja en el mismo paso, como máximo una vez por minuto, que la purga del buzón. Cubre: RF-17
- **E2E de la suite completa** (`apps/web/e2e-stack/whatsappCarrito.spec.ts`): con el mismo arranque firmado de
  `whatsappMenu.spec.ts`, agrega un platillo con variantes y otro de una sola variante, suma uno repetido, ve el carrito
  y termina el pedido, leyendo el buzón. Cubre: RF-03, RF-04, RF-07, RF-10, RF-13, RF-15

## Datos

Migración EF `WhatsAppCarrito`:

- `carritos_whatsapp`: `id` (uuid, PK), `restaurante_id`, `sucursal_id`, `telefono` (E.164, 16), `ultimo_cambio`
  (timestamptz), `ultimo_mensaje_aplicado` (texto, 128, nulable: id de WhatsApp del último agregado, para no aplicar
  dos veces un reintento), `xmin` (concurrencia). Índice único (`sucursal_id`, `telefono`); índice por `ultimo_cambio` para la
  purga. Filtros globales por restaurante y sucursal (convención `IEntidadDeSucursal`).
- `lineas_carrito_whatsapp`: `id` (uuid, PK), `carrito_id` (FK, borrado en cascada), `variante_id` (uuid, sin FK al
  menú: la variante puede desactivarse sin romper el carrito), `cantidad` (int, 1–99, check), `opcion_ids` (uuid[],
  vacío por defecto), `orden` (int, orden de inserción para el resumen).
- `conversaciones_whatsapp`: columna nueva `variante_en_espera` (uuid, nulable).

El teléfono del carrito es un dato personal: se borra con el carrito a las 2 horas (minimización, Aviso de
Privacidad).

## Manejo de errores

- Un id de botón o fila mal formado o desconocido → intención no reconocida (ayuda), como en la 023.
- Platillo o variante que dejó de venderse o de poder pedirse entre mensajes → RF-11, sin tocar el carrito.
- Tope de 99 o de 20 líneas → mensaje de RF-08 / RF-09 y el carrito no cambia; la espera de cantidad se borra.
- Conflicto de concurrencia al guardar (`xmin`) → la excepción hace fallar el mensaje y el procesador de la 023 lo
  reintenta (hasta 3), conservando el orden por conversación.
- Un agregado no debe aplicarse dos veces. El mensajero del buzón guarda al enviar sobre el mismo `DbContext`
  (comportamiento de la 023), así que el cambio del carrito puede quedar guardado aunque el mensaje falle después y se
  reintente. Para eso el carrito guarda el id de WhatsApp del último mensaje que le sumó (`ultimo_mensaje_aplicado`):
  si el reintento trae el mismo id, el bot no reinterpreta el mensaje (paso 4 del orden de decisión: aunque la espera
  de cantidad ya se haya borrado, un «3» escrito no cae en la ayuda) y sólo reenvía la confirmación con el carrito
  actual. Como los mensajes de un cliente se atienden en orden (RNF-03), basta con recordar el último.
- Ningún log lleva teléfono, texto ni líneas del carrito; sólo ids (RNF-01).

## Estrategia de pruebas

Todas las pruebas se nombran `"024/RF-NN: ..."`.

- **Domain** (`CarritoWhatsAppTests`): agregar crea línea; misma variante suma (RF-07); otra variante crea línea;
  98 + 2 → `ExcedeMaximoPorLinea(98)` sin cambios (RF-08); línea 21 → `ExcedeMaximoLineas` (RF-09); vigencia en
  1 h 59 min y caducidad a las 2 h (RF-17); `Vaciar`. `ConversacionWhatsApp`: espera y `Terminar` la borra.
- **Application**:
  - `InterpreteMensajeCliente`: «Cancelar», «CARRITO», «terminar!», «4», «  12 », «0», «100», «-1», «2.5», «dos»,
    «Una», «diez», «once» (no es palabra válida → inválida), «1 000», «x3», ids `agr:`/`var:`/`cant:`/`carrito`/`terminar` válidos y
    mal formados.
  - `MenuWhatsApp`: grupo obligatorio global → sin variantes pedibles (RF-02); obligatorio de una variante → esa
    variante fuera (RF-03); grupo obligatorio incompleto o inactivo → no cuenta; grupo opcional → no cuenta.
  - `BotCarritoWhatsApp` / `BotMenuWhatsApp` con dobles en memoria (carritos, conversaciones, bajas, mensajero
    espía, reloj): detalle con y sin «Agregar» (RF-01, RF-02); lista de tamaños y pregunta de cantidad (RF-03,
    RF-04); cantidad por botón y por texto (RF-05); cantidad inválida re-pregunta (RF-06); suma y tope (RF-07, RF-08,
    RF-09); confirmación con variante y sin ella, «1 artículo» (RF-10); variante agotada entre mensajes (RF-11); fuera
    de horario (RF-12); resumen con línea agotada y precio cambiado (RF-13, RF-14); terminar con y sin carrito (RF-15,
    RF-16); carrito caducado (RF-16, RF-17); recordatorio en bienvenida (RF-18); CANCELAR con y sin carrito, y que
    borra la espera (RF-19); BAJA vacía el carrito (RF-20); ayuda (RF-21); número con la conversación caducada →
    bienvenida; CARRITO y TERMINAR con la conversación caducada y el carrito vigente → resumen (RF-13, RF-15); fuera
    de horario un número escrito o CARRITO → cerrado y la espera se borra (RF-12); reintento del mismo mensaje
    (botón `cant:` y «3» escrito) no suma dos veces y reenvía la confirmación (RNF-03); el tope de 20 cuenta líneas
    agotadas (RF-09).
  - `ResumenCarritoWhatsApp`: formatos de monto, paréntesis de variante, total que excluye agotadas.
- **Infrastructure** (integración con PostgreSQL, Testcontainers): repositorio de carrito con filtro por sucursal
  (otro tenant no lo ve), índice único (sucursal, teléfono), cascada de líneas, `opcion_ids` vacío, purga de
  caducados sin contexto (RF-17), concurrencia `xmin`, columna `variante_en_espera`.
- **WebApi**: el procesador lanza la purga de carritos junto a la del buzón; un flujo completo por la bandeja
  (agregar y ver carrito) con los dobles de `FabricaApi`.
- **E2E (`apps/web/e2e-stack/whatsappCarrito.spec.ts`)**: flujo real con el sistema levantado (RF-03, RF-04, RF-07,
  RF-10, RF-13, RF-15).
- RNF-01: prueba de que el log de atender un mensaje con carrito no contiene el teléfono ni nombres de platillos.
