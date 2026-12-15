---
feature: 027-us-04-ver-y-editar-el-carrito-en-el-chat
estado: borrador
---
# Diseño: US-04: ver y editar el carrito en el chatbot

## Enfoque elegido y alternativas descartadas

**Elegido (A): ids con la línea y un campo en la conversación.** Cada fila y botón de edición lleva el id de la línea
del carrito sobre la que actúa (`edl:`, `qtl:`, `cql:`, `sqt:`), así que un toque viejo actúa sobre esa línea o, si ya no
existe, se detecta (RF-12), nunca sobre otra (lección de 026/T-13). La cantidad nueva se escribe; mientras tanto
`ConversacionWhatsApp` guarda la línea que espera su cantidad (`LineaEnEspera`), con el mismo patrón que la variante en
espera de la 024: se captura al inicio del mensaje, se borra y sólo el paso que la continúa la vuelve a fijar. Coste:
una migración pequeña (una columna en `conversaciones_whatsapp`).

Descartadas:
- **B. Botones de cantidad sin estado** (`cant-linea:{lineaId}:{n}`): sin migración, pero sólo caben 3 botones por
  mensaje; de 4 a 99 habría que escribir de todos modos y el número escrito necesita saber de qué línea es.
- **C. Toda la edición en la conversación** (línea elegida, acción y cantidad, sin ids en los botones): un toque de un
  mensaje anterior actuaría sobre la línea que se está editando ahora, no sobre la del mensaje que tocó el cliente.

Alcance acordado con el usuario: sólo quitar y cambiar cantidad; «Editar carrito» en el resumen del carrito y en el
resumen final.

## Arquitectura

Todo ocurre en las capas existentes del bot (Clean Architecture, 000): Domain (`CarritoWhatsApp`,
`LineaCarritoWhatsApp`, `ConversacionWhatsApp`), Application (`Features/WhatsApp/Bot`, `Features/WhatsApp/Mensajes`) e
Infrastructure (configuración EF y migración). No hay endpoints nuevos ni cambios en la web, el tablero ni la impresión.

Ids nuevos (`PaginadorListasWhatsApp`, todos con Guid en formato `N`, muy por debajo de 200 caracteres):

| Id | Selección | Origen |
|----|-----------|--------|
| `editar` | `EditarCarrito` | botón «Editar carrito» (RF-01, RF-02) |
| `edls:{pagina}` | `PaginaLineas(int)` | filas «Ver más ▸» y «⬅ Volver al inicio» (`edls:1`) (RF-04) |
| `edl:{lineaId}` | `Linea(Guid)` | fila de una línea (RF-05) |
| `qtl:{lineaId}` | `QuitarLinea(Guid)` | botón «Quitar» (RF-06) |
| `cql:{lineaId}` | `CambiarCantidadLinea(Guid)` | botón «Cambiar cantidad» (RF-07) |
| `sqt:{lineaId}` | `ConfirmarQuitarLinea(Guid)` | botón «Sí, quitar» (RF-09) |

«Volver al carrito» y «No» reutilizan `carrito` (`SeleccionLista.VerCarrito`, 024): muestran el resumen sin cambiarlo.

Flujo de un mensaje (orden de decisión de `BotMenuWhatsApp`, ampliado):
1. Al inicio se captura `LineaEnEspera` de la conversación vigente junto con la variante en espera y la elección de
   opciones, y `DejarDeEsperar()` la borra con ellas.
2. Paso 4 (reintento ya aplicado): si el carrito tiene `UltimoMensajeAplicado` igual al id del mensaje y la intención
   es `QuitarLinea`, `ConfirmarQuitarLinea` o una cantidad escrita, se responde el resumen del carrito sin aplicar
   nada (RF-17); la cantidad escrita ya cae hoy en ese caso.
3. Paso 5 (fuera de horario): las acciones nuevas no son acciones de cierre, así que reciben el mensaje de cerrado; la
   espera ya quedó borrada en el paso 1 (RF-15). No hay cambios en el paso.
4. Pasos 6–8 (CARRITO/TERMINAR, saludo esperando nombre, bienvenida con MENÚ o saludo) no cambian: atienden el comando
   con la espera ya borrada (RF-11).
5. Paso 9 (selección): las seis selecciones nuevas van a `BotEdicionCarritoWhatsApp`; toda otra selección se atiende
   como hoy y la espera queda borrada (RF-11).
6. Paso nuevo entre 10 y 11, **cantidad de una línea**: si hay `LineaEnEspera` capturada y el mensaje no se atendió
   antes, una cantidad 1–99 la cambia (RF-08), 0 pide confirmar (RF-09) y cualquier otra cosa (otra cantidad, texto no
   reconocido, otro tipo de mensaje) responde «Escribe un número del 0 al 99.» y vuelve a fijar la espera (RF-10).
7. Paso 11 (nombre esperado, 025/RF-03): no toma el texto como nombre si había `LineaEnEspera` capturada (igual que hoy
   con la variante en espera).

## Componentes

- **`LineaCarritoWhatsApp` (ampliado):** `internal void FijarCantidad(int cantidad)`. Cubre: RF-08
- **`CarritoWhatsApp` (ampliado):**
  - `bool QuitarLinea(Guid lineaId, string idMensaje, DateTimeOffset ahora)`: si la línea existe la quita, reordena,
    `ReiniciarCierre()`, `UltimoCambio = ahora` y `UltimoMensajeAplicado = idMensaje`, y devuelve `true`; si no existe
    no cambia nada y devuelve `false`. El `Quitar(lineaId)` actual (lo usa el cierre, 026/RF-18) no cambia.
  - `ResultadoCambiarCantidad CambiarCantidad(Guid lineaId, int cantidad, string idMensaje, DateTimeOffset ahora)`
    con resultados `Cambiada`, `SinCambio` (misma cantidad: no toca nada) y `LineaNoEncontrada`; `Cambiada` fija la
    cantidad (no la suma) y hace lo mismo que `QuitarLinea` con el cierre, `UltimoCambio` y `UltimoMensajeAplicado`;
    fuera de 1–`MaximoPorLinea` lanza `ArgumentOutOfRangeException` (el bot valida antes).
  - Ninguno mira si la variante sigue a la venta. Cubre: RF-06, RF-08, RF-09, RF-12, RF-14, RF-16, RF-17
- **`ConversacionWhatsApp` (ampliado):** `Guid? LineaEnEspera`; `EsperarCantidadDeLinea(Guid lineaId)` la fija y borra
  la variante en espera y la elección de opciones; `EmpezarEleccion`, `EsperarCantidad`, `DejarDeEsperar()` y
  `Terminar()` la borran. Cubre: RF-07, RF-10, RF-11, RNF-04
- **`InterpreteMensajeCliente` (ampliado):** «cero» (normalizado) se interpreta como `Cantidad(0)`; «0» ya lo es. En la
  espera de la 024 sigue siendo inválido (024/RF-06). Cubre: RF-09
- **`PaginadorListasWhatsApp` (ampliado):** las seis selecciones e ids de la tabla, con sus `Id…` y su lectura en
  `TryLeerId` (un Guid o página malformados → id no reconocido, como hoy); `Lineas(filas, pagina)` reparte como
  `Categorias` (sin volver en la primera página, «Ver más ▸» → `edls:{n+1}`, «⬅ Volver al inicio» → `edls:1`).
  Cubre: RF-03, RF-04, RF-05, RF-06, RF-07, RF-09, RNF-02
- **`TextosBotWhatsApp` (ampliado):** `BotonEditarCarrito` «Editar carrito», `CuerpoLineas` «¿Qué platillo quieres
  cambiar?», `BotonLineas` «Elegir platillo», `TituloFilaLinea`/`DescripcionFilaLinea` (RF-03, recortadas con
  `TextoWhatsApp`), `DetalleLinea` (RF-05, con «   + {opción}» como `Resumen`), `BotonQuitar` «Quitar»,
  `BotonCambiarCantidad` «Cambiar cantidad», `BotonVolverCarrito` «Volver al carrito», `LineaQuitada(platillo)`,
  `PreguntaCantidadLinea(cantidad)`, `CantidadCambiada(cantidad, platillo)`, `CantidadLineaInvalida` «Escribe un número
  del 0 al 99.», `ConfirmarQuitar(platillo)`, `BotonSiQuitar` «Sí, quitar», `BotonNo` «No», `LineaYaNoEsta` «Esa línea
  ya no está en tu carrito.». El nombre «{platillo}» lleva la variante entre paréntesis con la misma regla que
  024/RF-10. Cubre: RF-03, RF-05, RF-06, RF-07, RF-08, RF-09, RF-10, RF-12, RNF-02
- **`BotCarritoWhatsApp` (ampliado):** el resumen de 024/RF-13 (`VerCarritoAsync` y todo lugar que lo envía) lleva los
  botones «Agregar más» (`volver:cats`), «Editar carrito» (`editar`) y «Terminar pedido» (`terminar`); se expone un
  método para enviarlo con un texto previo opcional («Quitamos …», «Listo: …», «Esa línea ya no está …»), que reutiliza
  `BotEdicionCarritoWhatsApp`. El mensaje de agregado (024/RF-10) no cambia. Cubre: RF-01, RNF-03
- **`BotCierreWhatsApp` (ampliado):** el resumen final lleva «Confirmar pedido», «Agregar más» y «Editar carrito».
  Cubre: RF-02
- **`BotEdicionCarritoWhatsApp` (nuevo, `Features/WhatsApp/Bot`):** atiende las seis selecciones y la cantidad de una
  línea. Carga el carrito del teléfono; vacío o caducado (`EstaVigente` falso) → «Tu carrito está vacío.» + categorías
  (RF-13); línea inexistente → `LineaYaNoEsta` + resumen o vacío (RF-12). Arma filas y textos con `ResumenCarritoWhatsApp`
  (precios actuales, «ya no disponible», opciones) para que coincidan con el resumen. Métodos:
  `MostrarLineasAsync(pagina)`, `MostrarLineaAsync(lineaId)`, `QuitarAsync(lineaId)` (RF-06; si queda vacío → vacío +
  categorías), `PedirCantidadAsync(lineaId)` (fija `EsperarCantidadDeLinea`, RF-07),
  `RecibirCantidadAsync(lineaId, cantidad)` (1–99 → `CambiarCantidad`; 0 → `ConfirmarQuitar` con `sqt:`/`carrito`;
  otro → `CantidadLineaInvalida` y vuelve a fijar la espera) y `ConfirmarQuitarAsync(lineaId)` (= `QuitarAsync`). Los
  cambios se guardan con el manejo de concurrencia existente del carrito. Cubre: RF-03, RF-04, RF-05, RF-06, RF-07,
  RF-08, RF-09, RF-10, RF-12, RF-13, RF-14, RF-16, RNF-01, RNF-03
- **`BotMenuWhatsApp` (ampliado):** captura y borra `LineaEnEspera` (paso 1), casos de reintento del paso 4, ruteo del
  paso 9 al bot de edición, paso nuevo de cantidad de una línea y exclusión en el paso 11, según la Arquitectura.
  Cubre: RF-10, RF-11, RF-15, RF-17
- **Infrastructure:** `ConversacionWhatsAppConfiguration` mapea `linea_en_espera`; migración `WhatsAppEdicionCarrito`.
  Cubre: RNF-04
- **Documentación (Art. 5):** glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`), `architecture-map`,
  `docs/context/http/whatsapp.http` (ejemplos de `editar`, `edl:`, `qtl:`, `cql:`, `sqt:`) y `docs/ONBOARDING.md`.
  Cubre: RF-01, RF-03

## Datos

- **Migración `WhatsAppEdicionCarrito`** sobre `conversaciones_whatsapp`: `linea_en_espera uuid null`, sin clave
  foránea (la línea puede desaparecer; se valida en cada mensaje, RF-12).
- Sin cambios de esquema en `carritos_whatsapp` ni en `lineas_carrito_whatsapp`: la cantidad, el orden, el paso del
  cierre, `ultimo_cambio` y `ultimo_mensaje_aplicado` ya existen.
- La espera no se guarda en ningún otro sitio (RNF-04); `PurgarCarritosWhatsApp` no cambia.

## Manejo de errores

- **Toques viejos o de otro carrito:** la línea se busca por id en el carrito vigente del teléfono; si no está (ya
  quitada, carrito vaciado, cancelado, caducado o confirmado) → RF-12 o RF-13, sin cambios. Un «Quitar» viejo de una
  línea que sigue existiendo la quita: es la línea que el cliente vio.
- **Cantidad fuera de rango:** el bot valida 0–99 antes de llamar al dominio; el dominio además protege 1–99.
- **Reintentos del proveedor:** `UltimoMensajeAplicado` (paso 4) evita aplicar dos veces quitar o cambiar; cambiar a la
  misma cantidad es `SinCambio`.
- **Concurrencia:** los mensajes de un teléfono se procesan en serie por la bandeja (023/025); el conflicto de `xmin`
  del carrito sigue el manejo existente.
- **Fuera de horario:** mensaje de cerrado de la 023 para todas las acciones nuevas (RF-15).
- **Sin datos personales en logs** (RNF-01): sólo ids y resultados.

## Estrategia de pruebas

Nombres con el RF calificado: `027/RF-NN: …` (xUnit `DisplayName`, Playwright `test(...)`).

- **Domain (xUnit):** `CarritoWhatsApp.QuitarLinea` (quita y reordena, reinicia el cierre, cambia `UltimoCambio` y
  `UltimoMensajeAplicado`, línea inexistente sin cambios); `CambiarCantidad` (fija sin sumar, `SinCambio`,
  `LineaNoEncontrada`, rango, reinicia el cierre); `ConversacionWhatsApp` (`EsperarCantidadDeLinea` borra la variante
  y la elección; `DejarDeEsperar`/`Terminar`/`EmpezarEleccion`/`EsperarCantidad` la borran).
- **Application (xUnit, dobles en memoria):** `PaginadorListasWhatsApp` (ids y lectura de las seis selecciones, ids
  malformados, 20 líneas en páginas); `InterpreteMensajeCliente` («cero»); `BotEdicionCarritoWhatsApp`: lista con
  títulos, descripciones con opciones y «ya no disponible», recortes; detalle de línea; quitar con y sin líneas
  restantes; cambiar a 5, a la misma cantidad, a 0 → confirmar → «Sí, quitar» / «No»; 100, «-1», «2.5», texto y foto →
  inválido; línea inexistente; carrito vacío y caducado; línea no disponible editable; `BotMenuWhatsApp`: resumen con
  3 botones, resumen final con 3 botones, comando/saludo/otra fila durante la espera, fuera de horario, reintento del
  mismo mensaje, número durante la espera de nombre con línea en espera, edición que invalida un «Confirmar pedido»
  anterior y hace pedir de nuevo el nombre.
- **WebApi (xUnit, `FabricaApi` + procesador de la bandeja):** flujo por la bandeja: agregar 2 platillos → CARRITO →
  «Editar carrito» → línea → «Cambiar cantidad» → «3» → resumen con el total recalculado → «Editar carrito» → «Quitar»
  → resumen → TERMINAR → nombre → «Editar carrito» → quitar la última → «Tu carrito está vacío.» (RF-01..RF-09, RF-14).
- **Infrastructure (integración PostgreSQL, `[Trait("Category","Integracion")]`):** la conversación persiste
  `linea_en_espera`.
- **e2e-stack (Playwright, `apps/web/e2e-stack/whatsappEditarCarrito.spec.ts`):** con el sistema real y el buzón
  simulado, cambiar la cantidad y quitar una línea, y confirmar el pedido editado; Caja ve las cantidades editadas
  (ids leídos del buzón, teléfono único por corrida, helpers de `whatsappComun.ts`). `whatsappCarrito.spec.ts` y
  `whatsappCierre.spec.ts` se revisan por si esperaban dos botones en los resúmenes.
