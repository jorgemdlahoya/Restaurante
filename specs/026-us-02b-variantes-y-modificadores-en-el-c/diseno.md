---
feature: 026-us-02b-variantes-y-modificadores-en-el-c
estado: borrador
---
# Diseño: US-02b: variantes y modificadores en el chat de WhatsApp

## Enfoque elegido y alternativas descartadas

**Elegido (A): la elección en curso vive en la conversación de WhatsApp.** `ConversacionWhatsApp` ya guarda la
variante cuya cantidad se espera (024, `VarianteEnEspera`); se amplía con el grupo en curso y las opciones elegidas.
Caduca sola con la conversación de 30 minutos y cualquier otra acción la borra, exactamente la regla acordada, con el
mismo patrón de la 024 (capturar la espera al inicio del mensaje, borrarla y que sólo el paso que la continúa la vuelva a
fijar). Coste: una migración pequeña (dos columnas en `conversaciones_whatsapp`).

Descartadas:
- **B. Línea en borrador en el carrito:** aprovecha `LineaCarritoWhatsApp.OpcionIds`, pero el carrito vive 2 horas: habría
  que limpiar borradores huérfanos y excluirlos del resumen, el total, el tope de 20 líneas y el cierre de la 025.
- **C. Estado en el id de cada fila:** sin migración, pero el id de una fila admite 200 caracteres y cada opción ocupa 32
  (un grupo «Hasta 5» lo rompe) y tocar una lista vieja reviviría elecciones pasadas.

Mecánica de elección acordada con el usuario: un toque por opción (lista que se reenvía con el avance), grupos
opcionales siempre preguntados con la fila «Ninguno», fila «✅ Listo» al cumplir el mínimo y fila «↩️ Volver a elegir».

## Arquitectura

Todo ocurre en las capas existentes del bot (Clean Architecture, 000): Domain (`ConversacionWhatsApp`,
`CarritoWhatsApp`), Application (`Features/WhatsApp/Bot`, `Features/WhatsApp/Mensajes`) e Infrastructure (configuración
EF y migración). No hay endpoints nuevos ni cambios en la web.

Fuente única de las reglas de grupos (RNF-01): `MenuWhatsApp` deja de calcular por su cuenta «exige grupo obligatorio» y
el bot obtiene los grupos que aplican a una variante de `MenuOfrecido` (armado por `ConstructorMenuOfrecido`, el mismo
del pedido web y del cierre), que ya trae los grupos del platillo y de la variante sin duplicados, con mínimo, máximo y
opciones activas con su costo extra. `ConstructorMenuOfrecido` garantiza el orden de 013/RF-02 (grupos del platillo por
nombre, luego los de la variante por nombre; opciones por orden y nombre); si hoy depende del orden del repositorio, se
ordena explícitamente ahí (beneficia también a la web y al cierre, que no dependen del orden).

Flujo de un mensaje (orden de decisión de `BotMenuWhatsApp`, ampliado):
1. Al inicio se captura la **elección en curso** de la conversación vigente (variante, grupo en curso, opciones,
   o «esperando cantidad») y se borra, como hoy la espera de la cantidad.
2. Los pasos 1–8 actuales (BAJA, inactiva, CANCELAR, reintento ya aplicado, nombre esperado, fuera de horario, CARRITO/
   TERMINAR, saludo, bienvenida) no cambian: cualquiera de ellos deja la elección borrada (RF-11, RF-14).
3. Paso 9, selección de lista: las nuevas selecciones de opción (`opc:`, `opc-listo:`, `opc-rehacer:`, `opcs:`) y la
   cantidad (`cant:`) se atienden con la elección capturada; si no hay elección que las respalde → RF-12. Las filas de
   control llevan el grupo de su lista: si no es el grupo en curso, el toque es de una lista anterior y se reenvía el
   grupo en curso (RF-10).
4. Paso 10, texto mientras hay elección capturada: si se espera la cantidad, como 024/RF-05/06; si se eligen opciones,
   un texto que no es comando reenvía el grupo en curso (RF-10).

## Componentes

- **`ConversacionWhatsApp` (Domain, ampliada):** además de `VarianteEnEspera`, `GrupoEnCurso` (`Guid?`; `null` con
  variante = esperando la cantidad) y `OpcionesElegidas` (lista ordenada de `Guid`, en el orden en que se eligieron).
  Métodos: `EmpezarEleccion(varianteId, primerGrupoId)`, `ElegirOpcion(opcionId)`, `AvanzarAGrupo(grupoId)`,
  `QuitarOpciones(IEnumerable<Guid>)` (para «Volver a elegir»), `EsperarCantidad(varianteId)` (conserva las opciones);
  `DejarDeEsperar()` y `Terminar()` borran todo. Cubre: RF-03, RF-05, RF-06, RF-08, RF-11, RNF-02
- **`EleccionWhatsApp` (Application, nuevo):** valor inmutable capturado al inicio del mensaje (variante, grupo en curso,
  opciones elegidas) con las consultas que usa el bot: grupos que aplican (desde `VarianteOfrecida.Grupos`), elegidas
  del grupo en curso, si cumple el mínimo o llegó al máximo y siguiente grupo. Cubre: RF-03, RF-05, RF-06, RF-13
- **`BotOpcionesWhatsApp` (Application, nuevo):** atiende el recorrido de grupos.
  - `EmpezarAsync(variante)`: si la variante tiene grupos, guarda la elección y envía el primer grupo; si no, delega en
    `BotCarritoWhatsApp` la pregunta de cantidad (024/RF-04). Cubre: RF-03
  - `EnviarGrupoAsync(eleccion, pagina)`: arma la lista del grupo (cuerpo «{grupo}: {regla}» + «Llevas {k}: …», botón
    «Ver opciones», filas de opción con «+$X.XX», filas de control y paginación). Cubre: RF-04, RF-06, RF-08, RF-09,
    RNF-05
  - `ElegirOpcionAsync`, `ListoAsync`, `VolverAElegirAsync`, `PaginaAsync`, `ReenviarAsync` (texto o fila que no
    corresponde). Cubre: RF-05, RF-06, RF-08, RF-09, RF-10
  - Validación contra el menú actual en cada toque: variante no ofrecida → 024/RF-11 (texto «Eso ya no está
    disponible.» + categorías) y se descarta; opción o grupo que ya no aplica → «Eso ya no está disponible.» y reinicio
    desde el primer grupo. Cubre: RF-13
  - Elección terminada (sin elección capturada que respalde el toque) → «Esa elección ya terminó. Vuelve a tocar
    «Agregar» en el platillo.» + categorías. Cubre: RF-12
  - Fuera de horario: las acciones nuevas pasan por el paso 5 de `BotMenuWhatsApp` (mensaje de cerrado de la 023) con la
    elección ya borrada al inicio del mensaje. Cubre: RF-14
- **`ReglaGrupoWhatsApp` (Application, nuevo, función pura):** «Elige N» / «Hasta N» / «Elige N a M» (mismo texto que
  `apps/web/src/menu/reglaSeleccion.ts`, 009/RF-19). Cubre: RF-04
- **`PaginadorListasWhatsApp` (ampliado):** ids `opc:{opcionId:N}`, `opc-listo:{grupoId:N}`, `opc-rehacer:{grupoId:N}`,
  `opcs:{grupoId:N}:{pagina}` (las filas de control llevan el grupo de su lista para reconocer un toque de una lista
  anterior); nuevas `SeleccionLista.Opcion(Guid)`, `Listo(Guid grupoId)`, `VolverAElegir(Guid grupoId)`,
  `PaginaOpciones(Guid grupoId, int pagina)`; función `Opciones(...)` que reparte
  en páginas de 10 filas con las filas de control en cada página, «Ver más ▸» y «⬅ Volver al inicio». Títulos: «✅ Listo»,
  «Ninguno», «↩️ Volver a elegir». Cubre: RF-06, RF-08, RF-09, RNF-05
- **`MenuWhatsApp` / `PlatilloWhatsApp` / `VarianteWhatsApp` (simplificados):** desaparecen `ExigeGrupoObligatorio` y
  `Pedible`; toda variante a la venta se puede pedir y el detalle siempre ofrece «Agregar». Cubre: RF-01, RF-02
- **`DetallePlatilloWhatsApp` y `BotCarritoWhatsApp.ElegirAgregarAsync/ElegirVarianteAsync`:** sin el texto «Este
  platillo aún no se puede pedir por WhatsApp.»; con una variante o tras elegirla, llaman a `BotOpcionesWhatsApp.
  EmpezarAsync`. Cubre: RF-01, RF-02, RF-03
- **`BotCarritoWhatsApp.AgregarAsync` (ampliado):** recibe las opciones; valida la línea con `ValidadorPedido` antes de
  agregar (RF-13); responde como 024/RF-10. La cantidad de una variante con grupos sólo vale si la elección capturada
  es de esa variante y está «esperando cantidad»; si no → RF-12. Cubre: RF-07, RF-12, RF-13, RNF-03
- **`CarritoWhatsApp.Agregar(varianteId, opcionIds, cantidad, idMensaje, ahora)` (Domain):** combina con una línea sólo
  si coinciden variante y conjunto de opciones (comparado como conjunto, guardado ordenado por id para que sea estable);
  mismos topes de 99 y 20 líneas e idempotencia por id de mensaje. La sobrecarga sin opciones se conserva para la 024.
  Cubre: RF-15, RNF-03
- **`ResumenCarritoWhatsApp` (ampliado):** precio unitario = variante + extras actuales; `LineaVista` gana
  `Opciones` (nombres en el orden de RF-17); una línea cuya combinación ya no valida (`ValidadorPedido` la quitaría) es
  «ya no disponible». Cubre: RF-16, RF-17, RF-18
- **`ResumenFinalWhatsApp` y `CerrarPedidoWhatsAppCommand` (025, ajustados):** mandan `l.OpcionIds` en
  `LineaSolicitada` (hoy van vacías) y `PrecioMostrado` incluye los extras; el pedido se registra con sus opciones, así
  que tablero e impresión las muestran sin cambios. Cubre: RF-16, RF-18, RF-19
- **`TextosBotWhatsApp` (ampliado):** `Resumen`, resumen final y `LineaTicket` escriben «   + {opción}» por opción
  debajo de la línea (el ticket con `LineaPedido.Opciones` en su orden); textos nuevos `CuerpoGrupo`, `BotonOpciones`
  («Ver opciones»), `EleccionTerminada`. Cubre: RF-04, RF-12, RF-17

## Datos

- **Migración `WhatsAppOpciones`** sobre `conversaciones_whatsapp`: `grupo_en_curso uuid null` y `opciones_elegidas
  uuid[] not null default '{}'`. Sin claves foráneas (el menú puede cambiar; se valida en cada toque).
- **`lineas_carrito_whatsapp.opcion_ids`** ya existe (024, `uuid[]`, por defecto vacío): ahora se llena. Sin cambios de
  esquema en el carrito ni en pedidos (las líneas de pedido ya guardan opciones desde la 015).
- La elección en curso no se guarda en ningún otro sitio (RNF-02); `PurgarCarritosWhatsApp` no cambia.

## Manejo de errores

- **Menú cambiado a mitad de la elección:** cada toque recalcula los grupos desde `MenuOfrecido`; variante fuera →
  024/RF-11; opción elegida o grupo en curso que ya no aplica → aviso y reinicio desde el primer grupo (RF-13). Al
  agregar se valida la combinación completa con `ValidadorPedido`.
- **Toques viejos o repetidos:** una fila de otro grupo o ya elegida reenvía el grupo en curso (RF-10); sin elección →
  RF-12. El reintento de un mensaje ya aplicado sigue el paso 4 de la 025 (`YaAplicado`, sin sumar otra vez).
- **Concurrencia:** la conversación y el carrito ya se guardan por mensaje en serie por teléfono (bandeja de la 023/
  025); el conflicto de `xmin` del carrito sigue el manejo existente.
- **Fuera de horario:** 024/RF-12 se extiende a todas las acciones nuevas (RF-14).
- **Sin datos personales en logs** (RNF-04).

## Estrategia de pruebas

Nombres con el RF calificado: `026/RF-NN: …` (xUnit `DisplayName`, Playwright `test(...)`).

- **Domain (xUnit):** `ConversacionWhatsApp` (empezar, elegir, avanzar, quitar opciones, esperar cantidad conservando
  opciones, `DejarDeEsperar`/`Terminar` borran todo); `CarritoWhatsApp.Agregar` combina por variante + conjunto de
  opciones, distintas opciones → líneas separadas, topes y orden de elección indistinto (RF-15).
- **Application (xUnit, con dobles en memoria):** `ReglaGrupoWhatsApp` (3 reglas); `PaginadorListasWhatsApp.Opciones`
  (filas de control, 10 filas, páginas, ids); `BotOpcionesWhatsApp`: «Combinado → Elige 2 guisos» llega al máximo y pasa
  solo; selección por debajo del mínimo no muestra «Listo»; grupo opcional con «Ninguno»; «Volver a elegir» conserva
  los grupos anteriores; texto libre y fila vieja reenvían; elección terminada; menú cambiado (opción y variante);
  fuera de horario; resumen con extras y renglones «+»; ticket con opciones; cierre que manda opciones y detecta
  cambio de costo extra.
- **WebApi (xUnit, `FabricaApi` + procesador de la bandeja):** flujo completo por la bandeja: Agregar → tamaño → 2 grupos
  (uno obligatorio de máximo 2 y uno opcional saltado) → cantidad → carrito → terminar → nombre → confirmar; el pedido
  queda con sus opciones y precio con extras (RF-07, RF-15–RF-19). Las pruebas 024 que esperaban «Este platillo aún no se
  puede pedir por WhatsApp.» se sustituyen por `026/RF-01`/`RF-02`.
- **Infrastructure (integración PostgreSQL, `[Trait("Category","Integracion")]`):** la conversación persiste
  `grupo_en_curso` y `opciones_elegidas`; una línea de carrito con `opcion_ids` se guarda, se combina y se registra como
  pedido con sus opciones.
- **e2e-stack (Playwright, `apps/web/e2e-stack/whatsappOpciones.spec.ts`):** con el sistema real y el buzón simulado,
  un platillo con grupo obligatorio y uno opcional se pide de principio a fin y el tablero de Caja muestra el pedido
  (ids leídos del buzón, teléfono único por corrida). `whatsappCarrito.spec.ts` se revisa por si dependía del texto
  retirado de 024/RF-02.
- Documentación de Art. 5: glosarios, `architecture-map`, `whatsapp.http` (ejemplos de ids `opc:`), ONBOARDING.
