---
feature: 026-us-02b-variantes-y-modificadores-en-el-c
estado: borrador
---
# Tareas: US-02b: variantes y modificadores en el chat de WhatsApp

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** por WhatsApp se pueden pedir los platillos con modificadores: tras elegir el tamaño, el bot recorre los
grupos (un toque por opción, «✅ Listo»/«Ninguno», «↩️ Volver a elegir», páginas), pregunta la cantidad y agrega la línea
con sus opciones; carrito, resumen final, ticket y pedido muestran y cobran las opciones.

**Arquitectura:**
- Domain (`WhatsApp/`): `ConversacionWhatsApp` gana la elección en curso (`GrupoEnCurso`, `OpcionesElegidas`);
  `CarritoWhatsApp.Agregar` combina por variante + conjunto de opciones; el cierre de la 025 pasa de «por variante» a
  «por línea».
- Application (`Features/WhatsApp/`): `ConstructorMenuOfrecido` (orden de grupos de 013/RF-02), `ReglaGrupoWhatsApp`,
  `PaginadorListasWhatsApp.Opciones` + ids nuevos, `EleccionWhatsApp`, `BotOpcionesWhatsApp`, ajustes en
  `MenuWhatsApp`, `BotCarritoWhatsApp`, `ResumenCarritoWhatsApp`, `ResumenFinalWhatsApp`, `CerrarPedidoWhatsAppCommand`,
  `TextosBotWhatsApp` y el orden de decisión de `BotMenuWhatsApp`.
- Infrastructure: dos columnas en `conversaciones_whatsapp`, migración `WhatsAppOpciones`.
- Sin cambios en la web, el backoffice, el tablero ni la impresión.

**Stack:** .NET 10, MediatR, EF Core + Npgsql (`xmin`), xUnit, Testcontainers; Playwright (e2e-stack). Sin paquetes
nuevos.

**Spec:** `specs/026-us-02b-variantes-y-modificadores-en-el-c/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Código de referencia: `ConversacionWhatsApp`, `CarritoWhatsApp`, `LineaCarritoWhatsApp`,
`ConstructorMenuOfrecido`, `MenuOfrecido`, `ValidadorPedido`, `GruposVisibles`, `MenuWhatsApp`, `BotMenuWhatsApp`,
`BotCarritoWhatsApp`, `DetallePlatilloWhatsApp`, `ResumenCarritoWhatsApp`, `ResumenFinalWhatsApp`,
`CerrarPedidoWhatsAppCommand`, `BotCierreWhatsApp`, `TextosBotWhatsApp`, `TextoWhatsApp`, `PaginadorListasWhatsApp`,
`InterpreteMensajeCliente`, `FormatoMonto`, `apps/web/src/menu/reglaSeleccion.ts`, dobles de
`tests/Restaurante.Application.Tests/Dobles/`, `apps/web/e2e-stack/whatsappCierre.spec.ts` y `whatsappComun.ts`.

## Restricciones globales

- **Nombres de las pruebas:** `026/RF-NN: …` (o `026/RNF-NN: …`) en xUnit (`DisplayName`) y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`. Migración (desde `apps/api`): `dotnet tool run dotnet-ef --
  migrations add WhatsAppOpciones --project src/Restaurante.Infrastructure --startup-project
  src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`. Un hook bloquea combinar `cd` con escrituras y
  escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Ids nuevos de fila:** `opc:{opcionId:N}` (opción), `opc-listo:{grupoId:N}` («✅ Listo» y «Ninguno»),
  `opc-rehacer:{grupoId:N}` («↩️ Volver a elegir»), `opcs:{grupoId:N}:{pagina}` («Ver más ▸» y «⬅ Volver al inicio»,
  página entera ≥ 1). `grupoId` es el grupo de la lista que lleva la fila. T-04 creó las filas de control sin grupo
  (`opc-listo`, `opc-rehacer`, `opcs:{pagina}`); T-13 les añade el grupo y esas formas sin grupo dejan de leerse (la
  feature no se ha desplegado, no hay listas viejas que respetar). Los de la 023–025 no cambian;
  `cant:{varianteId:N}:{n}` sigue siendo el botón de cantidad.
- **Lista de un grupo** (`MensajeSalienteWhatsApp.Lista`):
  - Cuerpo: `{grupo}: {regla}`; si hay elegidas en el grupo, `\nLlevas {k}: {nombres en orden de elección, unidos con
    ", "}`.
  - Regla (`ReglaGrupoWhatsApp`): `Elige {N}` si mínimo = máximo; `Hasta {N}` si mínimo = 0; si no `Elige {min} a
    {max}`.
  - Botón de la lista: `Ver opciones`.
  - Filas, en este orden: opciones no elegidas del grupo (orden del menú; título `TextoWhatsApp.TituloFila(nombre,
    null)`, descripción `+{FormatoMonto.Formatear(extra)}` o `null` si el extra es 0); `✅ Listo` si `k ≥ mínimo` y
    `k > 0` y `k < máximo`; `Ninguno` si `k = 0` y mínimo = 0; `↩️ Volver a elegir` si `k > 0`; `Ver más ▸` si quedan
    opciones en páginas siguientes; `⬅ Volver al inicio` en las páginas ≥ 2. Máximo 10 filas por página: las filas de
    control van en todas las páginas y las opciones ocupan el resto.
- **Textos nuevos exactos:** `Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.` (seguido de la lista
  de categorías, como `EnviarNoDisponibleAsync`). Se reutiliza `Eso ya no está disponible.` Se elimina
  `TextosBotWhatsApp.NoSePuedePedir`.
- **Renglón de opción** en resumen del carrito, resumen final y ticket de WhatsApp: `\n   + {opción}` (tres espacios)
  tras la línea `{cantidad}x {platillo} · {subtotal}`, una por opción, en el orden de RF-17.
- **Orden canónico de opciones:** grupos como 013/RF-02 (los del platillo por nombre normalizado, luego los de la
  variante por nombre normalizado, un grupo una sola vez en su primera aparición); opciones por `Orden`, nombre e id.
  `LineaCarritoWhatsApp.OpcionIds` se guarda en ese orden (así el pedido registra `OpcionLineaPedido.Orden` en ese orden)
  y dos líneas se comparan como conjunto.
- **Elección en curso:** se captura al inicio de cada mensaje y se borra (`DejarDeEsperar()`); sólo los pasos que la
  continúan la vuelven a fijar (patrón de la espera de cantidad de la 024).
- **Registros (Art. 1.5):** nunca el teléfono, el texto del cliente ni las opciones; sólo ids.
- **Art. 5:** glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`: «elección de opciones por WhatsApp»),
  `docs/context/architecture-map.md`, `docs/context/http/whatsapp.http` (ids `opc:`) y `docs/ONBOARDING.md` en T-12.

## Foco de revisión

1. **Grupo con menos opciones que su máximo** («Hasta 3» con 2 opciones activas): tras elegir las 2, la lista queda
   sólo con «✅ Listo» y «↩️ Volver a elegir» y el cliente puede seguir (prueba en T-06).
2. **Toque duplicado** de la misma opción (WhatsApp reentrega o doble toque): no se elige dos veces; se reenvía el
   grupo (RF-10, prueba en T-06).
3. **Grupo vinculado al platillo y a la variante:** se pregunta una sola vez (prueba en T-03).
4. **Carritos y botones de la 024 sin opciones:** un `cant:` de una variante sin grupos sigue agregando aunque la
   conversación haya caducado (RNF-03, prueba en T-07).
5. **Dos líneas de la misma variante con opciones distintas** en el cierre: quitar o cambiar el precio de una no toca
   la otra (prueba en T-09).
6. **Fila de control de una lista anterior** (doble toque en «Ninguno», «✅ Listo», «↩️ Volver a elegir» o una página):
   no actúa sobre el grupo en curso; se reenvía ese grupo (RF-10, prueba en T-13).

---

### T-01 [RF-05, RF-06, RF-08, RF-11]: Elección en curso en la conversación

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/ConversacionWhatsApp.cs`,
  `apps/api/src/Restaurante.Infrastructure/Persistencia/ConversacionWhatsAppConfiguration.cs`
- Crear: migración `WhatsAppOpciones`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/ConversacionWhatsAppTests.cs`,
  `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/RepositoriosWhatsAppTests.cs`

**Interfaces:**
- Produce en `ConversacionWhatsApp`: `Guid? GrupoEnCurso`, `IReadOnlyList<Guid> OpcionesElegidas` (orden de elección),
  `void EmpezarEleccion(Guid varianteId, Guid primerGrupoId)` (fija variante y grupo, vacía opciones),
  `void ElegirOpcion(Guid opcionId)` (añade al final; ignora si ya está), `void AvanzarAGrupo(Guid grupoId)`,
  `void QuitarOpciones(IEnumerable<Guid> opcionIds)`, `void EsperarCantidad(Guid varianteId)` (variante, `GrupoEnCurso
  = null`, conserva las opciones); `DejarDeEsperar()` y `Terminar()` borran variante, grupo y opciones.
- Columnas: `grupo_en_curso uuid null`, `opciones_elegidas uuid[] not null default '{}'`.

- [ ] **Paso 1: pruebas rojas** (Domain):
  - `026/RF-05: EmpezarEleccion fija variante y grupo sin opciones; ElegirOpcion las añade en orden y no repite`.
  - `026/RF-06: AvanzarAGrupo cambia el grupo y conserva las opciones; EsperarCantidad deja GrupoEnCurso null y
    conserva las opciones`.
  - `026/RF-08: QuitarOpciones quita sólo las indicadas`.
  - `026/RF-11: DejarDeEsperar y Terminar borran variante, grupo y opciones`.
  - `026/RNF-02 (integración): la conversación guarda y relee GrupoEnCurso y OpcionesElegidas en orden`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~026/"` → FAIL.
- [ ] **Paso 3:** implementar, configurar EF y generar la migración.
- [ ] **Paso 4:** Domain y la prueba de integración `026/` en verde; las `023/`/`024/` de la conversación siguen igual.
- [ ] **Paso 5: Commit** `feat(026): elección de opciones en la conversación de WhatsApp`.

### T-02 [RF-15]: Agregar al carrito con opciones

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/CarritoWhatsApp.cs`, `LineaCarritoWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/CarritoWhatsAppTests.cs`,
  `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/CarritoWhatsAppRepositoryTests.cs`

**Interfaces:**
- Produce: `ResultadoAgregarCarrito Agregar(Guid varianteId, IReadOnlyList<Guid> opcionIds, int cantidad, string
  idMensaje, DateTimeOffset ahora)` (guarda `opcionIds` tal cual llegan, ya en orden canónico; combina con la línea de
  misma variante y mismo conjunto de opciones). La sobrecarga actual `Agregar(varianteId, cantidad, idMensaje, ahora)`
  delega con `[]`. Constructor interno de `LineaCarritoWhatsApp` con `opcionIds`.

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-15: misma variante y mismas opciones en otro orden suman en una línea`.
  - `026/RF-15: misma variante con opciones distintas, o con y sin opciones, crea líneas separadas`.
  - `026/RF-15: los topes de 99 por línea y 20 líneas y la idempotencia por id de mensaje valen con opciones`.
  - `026/RF-15 (integración): una línea con opcion_ids se guarda y se relee con sus opciones en orden`.
- [ ] **Paso 2:** filtro `026/` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** en verde; las `024/` y `025/` del carrito siguen igual.
- [ ] **Paso 5: Commit** `feat(026): líneas del carrito de WhatsApp con opciones`.

### T-03 [RF-03, RF-04]: Orden de grupos y regla del grupo

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/Pedidos/RegistrarPedidoWeb/ConstructorMenuOfrecido.cs`
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/ReglaGrupoWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/ReglaGrupoWhatsAppTests.cs`, pruebas de
  `ConstructorMenuOfrecido` existentes (o nuevo `ConstructorMenuOfrecidoOrdenTests.cs` junto a ellas)

**Interfaces:**
- Produce: `VarianteOfrecida.Grupos` en el orden canónico (Restricciones globales), `GrupoOfrecido.Opciones` por orden,
  nombre e id; `static string ReglaGrupoWhatsApp.Texto(int minimo, int maximo)`.

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-03: los grupos del platillo van antes que los de la variante y cada nivel por nombre, aunque los ids estén
    en otro orden`.
  - `026/RF-03: un grupo vinculado al platillo y a la variante aparece una vez, en la posición del platillo`.
  - `026/RF-04: Texto(2,2) = "Elige 2"; Texto(0,3) = "Hasta 3"; Texto(1,2) = "Elige 1 a 2"`.
- [ ] **Paso 2:** filtro `026/` en Application → FAIL.
- [ ] **Paso 3:** ordenar en `ConstructorMenuOfrecido` (no en el repositorio) e implementar la regla.
- [ ] **Paso 4:** en verde; las pruebas `015/` y `025/` que usan el constructor siguen igual.
- [ ] **Paso 5: Commit** `feat(026): orden de grupos y regla para WhatsApp`.

### T-04 [RF-04, RF-06, RF-08, RF-09]: Filas e ids de la lista de opciones

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Mensajes/PaginadorListasWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/PaginadorListasWhatsAppTests.cs`

**Interfaces:**
- Produce: `SeleccionLista.Opcion(Guid OpcionId)`, `SeleccionLista.Listo`, `SeleccionLista.VolverAElegir`,
  `SeleccionLista.PaginaOpciones(int Pagina)`; `static string IdOpcion(Guid opcionId)`; constantes `IdListo =
  "opc-listo"`, `IdRehacer = "opc-rehacer"`, `TituloListo = "✅ Listo"`, `TituloNinguno = "Ninguno"`, `TituloRehacer =
  "↩️ Volver a elegir"`; `static IReadOnlyList<FilaLista> Opciones(IReadOnlyList<(Guid Id, string Titulo, string?
  Descripcion)> opciones, bool listo, bool ninguno, bool rehacer, int pagina)` (pagina fuera de rango se ajusta).

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-04: con 3 opciones y sin control, 3 filas opc:{id}`.
  - `026/RF-06: listo añade "✅ Listo" y ninguno añade "Ninguno", ambos con id opc-listo, tras las opciones`.
  - `026/RF-08: rehacer añade "↩️ Volver a elegir" (opc-rehacer) tras Listo`.
  - `026/RF-09: 12 opciones con Listo y Volver a elegir → página 1 con 7 opciones + controles + "Ver más ▸" (opcs:2);
    página 2 con las 5 restantes + controles + "⬅ Volver al inicio" (opcs:1); nunca más de 10 filas`.
  - `026/RF-09: TryLeerId lee opc:{N}, opc-listo, opc-rehacer y opcs:{n}; rechaza opcs:0 y guid inválido`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** en verde; las pruebas `023/`–`025/` del paginador siguen igual.
- [ ] **Paso 5: Commit** `feat(026): filas e ids de la lista de opciones`.

### T-05 [RF-01, RF-02]: Todo platillo a la venta se puede agregar

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/MenuWhatsApp.cs`, `BotMenuWhatsApp.cs`
  (detalle), `BotCarritoWhatsApp.cs` (lista de tamaños y `EsPedible`), `TextosBotWhatsApp.cs`
- Prueba: `MenuWhatsAppTests.cs`, `DetallePlatilloWhatsAppTests.cs`, `BotCarritoWhatsAppTests.cs`, `BotMenuWhatsAppTests.cs`

**Interfaces:**
- Produce: `PlatilloWhatsApp` sin `ExigeGrupoObligatorio`, `VariantesPedibles` ni `SePuedePedir`; `VarianteWhatsApp(Guid
  Id, string Nombre, decimal Precio)`; `MenuWhatsApp` deja de depender de `IGrupoModificadoresRepository`.

- [ ] **Paso 1: pruebas rojas** (sustituyen las de 024/RF-02 y la exclusión de 024/RF-03):
  - `026/RF-01: el detalle de un platillo con grupo obligatorio muestra Agregar y "¿Qué quieres hacer?"`.
  - `026/RF-02: la lista de tamaños incluye la variante con grupo obligatorio, en el orden del menú y con su precio`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar; eliminar `NoSePuedePedir` y las pruebas `024/RF-02`/`024/RF-03` que lo esperaban.
- [ ] **Paso 4:** Application en verde.
- [ ] **Paso 5: Commit** `feat(026): platillos con modificadores se pueden agregar por WhatsApp`.

### T-06 [RF-03, RF-04, RF-05, RF-06, RF-08, RF-09, RF-10, RF-13]: Recorrido de grupos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/EleccionWhatsApp.cs`,
  `BotOpcionesWhatsApp.cs`
- Modificar: `TextosBotWhatsApp.cs` (`CuerpoGrupo`, `BotonOpciones = "Ver opciones"`), `DependencyInjection.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/BotOpcionesWhatsAppTests.cs`

**Interfaces:**
- Consume: T-01, T-03, T-04; `ConstructorMenuOfrecido.ConstruirAsync`.
- Produce:
  - `sealed record EleccionWhatsApp(Guid VarianteId, Guid? GrupoEnCurso, IReadOnlyList<Guid> Opciones)` con
    `static EleccionWhatsApp? Desde(ConversacionWhatsApp)` y `bool EsperandoCantidad => GrupoEnCurso is null`.
  - `BotOpcionesWhatsApp(ConstructorMenuOfrecido, IMensajeroWhatsApp)`:
    - `Task<bool> EmpezarAsync(MensajeEntranteWhatsApp, ConversacionWhatsApp, Guid varianteId, CancellationToken)`:
      `false` si la variante no tiene grupos (quien llama pregunta la cantidad).
    - `Task<ResultadoOpciones> ElegirOpcionAsync(…, EleccionWhatsApp, Guid opcionId, …)`, `ListoAsync`,
      `VolverAElegirAsync`, `PaginaAsync(…, int pagina, …)`, `ReenviarAsync`.
    - `ResultadoOpciones`: `Continua` (lista enviada, elección fijada), `PedirCantidad(Guid VarianteId)` (elección en
      espera de cantidad; quien llama pregunta la cantidad), `NoDisponible` (variante fuera del menú: quien llama
      responde 024/RF-11).
  - Al reiniciar por menú cambiado (RF-13) envía `Eso ya no está disponible.` y el primer grupo.

- [ ] **Paso 1: pruebas rojas** (con `MensajeroWhatsAppEspia` y dobles de menú):
  - `026/RF-03: variante con grupos → primer grupo; variante sin grupos → EmpezarAsync devuelve false`.
  - `026/RF-04: cuerpo "Guisos: Elige 2", botón "Ver opciones", filas con "+$10.00" y sin descripción si cuesta 0`.
  - `026/RF-05: «Combinado → Elige 2 guisos»: la primera opción reenvía con "Llevas 1: Tinga" sin Tinga; la segunda pasa
    al siguiente grupo`.
  - `026/RF-05: al llegar al máximo del último grupo devuelve PedirCantidad y la conversación espera la cantidad con
    las opciones`.
  - `026/RF-06: con menos del mínimo no hay "✅ Listo"; un grupo opcional muestra "Ninguno"; Listo y Ninguno avanzan`.
  - `026/RF-06: grupo "Hasta 3" con 2 opciones: tras elegir ambas quedan sólo "✅ Listo" y "↩️ Volver a elegir"`.
  - `026/RF-08: Volver a elegir borra las del grupo en curso y conserva las de grupos anteriores`.
  - `026/RF-09: Ver más envía la página 2 sin cambiar lo elegido`.
  - `026/RF-10: tocar una opción ya elegida o de otro grupo reenvía la página 1 sin cambios`.
  - `026/RF-13: opción elegida que dejó de ofrecerse → "Eso ya no está disponible." y primer grupo con elección vacía;
    variante fuera del menú → NoDisponible`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** en verde.
- [ ] **Paso 5: Commit** `feat(026): recorrido de grupos de modificadores por WhatsApp`.

### T-07 [RF-03, RF-07, RF-12, RF-13, RF-16]: Agregar con opciones desde el bot del carrito

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotCarritoWhatsApp.cs`,
  `TextosBotWhatsApp.cs` (`EleccionTerminada`)
- Prueba: `BotCarritoWhatsAppTests.cs`

**Interfaces:**
- Consume: T-02, T-06.
- Produce: `ElegirAgregarAsync`/`ElegirVarianteAsync` llaman `BotOpcionesWhatsApp.EmpezarAsync` y sólo si devuelve
  `false` preguntan la cantidad; `AgregarAsync(mensaje, conversacion, varianteId, IReadOnlyList<Guid> opcionIds,
  cantidad, menu, ct)` valida con `ValidadorPedido` (precio visto = el calculado) antes de agregar y ordena las
  opciones en orden canónico; `Task EnviarEleccionTerminadaAsync(mensaje, menu, ct)`.

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-07: con la elección esperando la cantidad, 2 agrega la variante con sus opciones y responde como
    024/RF-10 con el total que incluye los extras`.
  - `026/RF-12: un cant: de una variante con grupos sin elección en curso responde "Esa elección ya terminó…" + categorías
    y no cambia el carrito`.
  - `026/RNF-03: un cant: de una variante sin grupos sin conversación vigente sigue agregando`.
  - `026/RF-13: si al dar la cantidad una opción ya no se ofrece, responde "Eso ya no está disponible." y reinicia los
    grupos`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** en verde; las `024/` siguen igual.
- [ ] **Paso 5: Commit** `feat(026): agregar al carrito con opciones desde WhatsApp`.

### T-08 [RF-16, RF-17, RF-18]: Resumen del carrito con opciones

**Archivos:**
- Modificar: `ResumenCarritoWhatsApp.cs` (`LineaVista` gana `IReadOnlyList<string> Opciones`), `TextosBotWhatsApp.cs`
  (`Resumen`)
- Prueba: `ResumenCarritoWhatsAppTests.cs`

**Interfaces:**
- Produce: `CalcularAsync` con precio = variante + extras actuales (usa `ConstructorMenuOfrecido` + `ValidadorPedido`
  para saber si la línea vale); `LineaVista(string Descripcion, int Cantidad, decimal? Subtotal, IReadOnlyList<string>
  Opciones)`.

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-16: el subtotal es (precio de la variante + extras) × cantidad con los precios actuales`.
  - `026/RF-17: el resumen escribe "\n   + Tinga\n   + Queso extra" bajo la línea, en orden de grupos y opciones`.
  - `026/RF-18: una línea con una opción que ya no se ofrece o que ya no cumple el mínimo es "ya no disponible" y no suma`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** en verde; las `024/` del resumen siguen igual.
- [ ] **Paso 5: Commit** `feat(026): resumen del carrito de WhatsApp con opciones`.

### T-09 [RF-16, RF-17, RF-18, RF-19]: Cierre y ticket con opciones

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/CarritoWhatsApp.cs` (`MostrarResumen` y `Quitar` por línea),
  `ResumenFinalWhatsApp.cs`, `CerrarPedidoWhatsAppCommand.cs`, `BotCierreWhatsApp.cs`, `TextosBotWhatsApp.cs`
  (resumen final, `LineaTicket`)
- Prueba: `CarritoWhatsAppCierreTests.cs`, `ResumenFinalWhatsAppTests.cs`, `CerrarPedidoWhatsAppTests.cs`,
  `BotCierreWhatsAppTests.cs`

**Interfaces:**
- Produce: `CarritoWhatsApp.MostrarResumen(string nombre, IReadOnlyDictionary<Guid, decimal> preciosPorLinea)` (clave =
  id de línea) y `CarritoWhatsApp.Quitar(Guid lineaId)`; `ResumenFinalWhatsApp` manda `l.OpcionIds` en
  `LineaSolicitada`; cambios y precios por línea; `LineaTicket` añade `\n   + {NombreOpcion}` por
  `LineaPedido.Opciones` ordenadas por `Orden`.

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-16: el resumen final cobra los extras y PrecioMostrado de la línea los incluye`.
  - `026/RF-17: resumen final y ticket muestran las opciones en renglones "   + "`.
  - `026/RF-18: al confirmar, una línea cuya opción ya no se ofrece se quita (025/RF-13) y la otra línea de la misma
    variante con otras opciones se queda`.
  - `026/RF-19: un cambio del costo extra respecto al resumen final responde el cambio de precio de esa línea y no
    registra; si no cambió, el pedido se registra con las opciones en orden canónico`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar; ajustar las pruebas `025/` que usaban `Quitar(varianteId)` o precios por variante.
- [ ] **Paso 4:** Domain y Application en verde.
- [ ] **Paso 5: Commit** `feat(026): cierre y ticket de WhatsApp con opciones`.

### T-10 [RF-10, RF-11, RF-12, RF-14]: Orden de decisión del bot

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotMenuWhatsApp.cs`
- Prueba: `BotMenuWhatsAppTests.cs`

**Interfaces:**
- Consume: T-06, T-07.
- Produce: al inicio se captura `EleccionWhatsApp.Desde(conversacion)` (sólo si la conversación está vigente) y se
  borra; paso 9 atiende `Opcion`, `Listo`, `VolverAElegir`, `PaginaOpciones` (sin elección capturada en grupo →
  `EnviarEleccionTerminadaAsync`) y `CantidadElegida` con la elección; paso 10: con elección en grupos, un texto no
  comando → `ReenviarAsync`; con elección esperando cantidad, como 024.

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-10: texto libre mientras se eligen opciones reenvía el grupo en curso y conserva la elección`.
  - `026/RF-11: CARRITO, otra categoría, otro platillo, CANCELAR o el saludo a mitad de la elección descartan la
    elección; luego un toque de opción responde "Esa elección ya terminó…"`.
  - `026/RF-12: un toque de opción con la conversación caducada responde "Esa elección ya terminó…" + categorías`.
  - `026/RF-14: fuera de horario un toque de opción, Listo o página responde el cerrado de la 023 y descarta la elección`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** Application completa en verde.
- [ ] **Paso 5: Commit** `feat(026): orden de decisión del bot con elección de opciones`.

### T-11 [RF-07, RF-15, RF-17, RF-19]: Flujo completo por la bandeja

**Archivos:**
- Crear: `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/OpcionesWhatsAppTests.cs`

- [ ] **Paso 1: pruebas** (procesador de la bandeja + `FabricaApi`, ids leídos de los mensajes salientes):
  - `026/RF-07: Agregar → tamaño → grupo obligatorio "Elige 2" → grupo opcional "Ninguno" → cantidad 2 agrega la
    línea con sus 2 opciones`.
  - `026/RF-15: repetir la misma elección suma en la misma línea; otra elección crea otra`.
  - `026/RF-19: terminar → nombre → confirmar registra el pedido con las opciones y el total con extras; el tablero de
    Caja muestra las opciones de la línea`.
  - `026/RF-17: el ticket de WhatsApp lista las opciones`.
- [ ] **Paso 2:** ejecutar; si alguna falla, corregir en producción (no en la prueba).
- [ ] **Paso 3:** WebApi completa en verde.
- [ ] **Paso 4: Commit** `test(026): elección de opciones por WhatsApp por la bandeja`.

### T-12 [RF-07, RF-17, RF-19]: Flujo con el sistema real y documentación

**Archivos:**
- Crear: `apps/web/e2e-stack/whatsappOpciones.spec.ts` (reutiliza `whatsappComun.ts`)
- Modificar: `docs/GLOSSARY.md`, `docs/context/glossary.md`, `docs/context/architecture-map.md`,
  `docs/context/http/whatsapp.http`, `docs/ONBOARDING.md`; revisar `whatsappCarrito.spec.ts` y `whatsappMenu.spec.ts`
  por textos retirados (`Este platillo aún no se puede pedir por WhatsApp.`)

- [ ] **Paso 1: prueba** `test("026/RF-07: el cliente pide por WhatsApp un platillo con modificadores")`, con
  `test.setTimeout(150_000)`: crea por la API de administración un platillo con un grupo obligatorio «Elige 2» y uno
  opcional, lo agrega por WhatsApp eligiendo opciones, salta el opcional con «Ninguno», da la cantidad, ve las
  opciones en el resumen final («   + …», RF-17), confirma y comprueba que el pedido aparece en el tablero de Caja
  (RF-19). Teléfono único por corrida; ids leídos del buzón.
- [ ] **Paso 2:** `npx playwright test -c playwright.stack.config.ts --list` (desde `apps/web`) lista la prueba y `tsc`
  limpio; si el stack se puede levantar, ejecutarla.
- [ ] **Paso 3:** documentación de Art. 5.
- [ ] **Paso 4: Commit** `test(026): opciones por WhatsApp con el sistema real y documentación`.

### T-13 [RF-06, RF-08, RF-09, RF-10]: Filas de control con el grupo de su lista

Enmienda tras la revisión final: sin el grupo en el id, un «Ninguno»/«✅ Listo», «↩️ Volver a elegir» o página de una
lista anterior (doble toque o reentrega) se aplicaba al grupo en curso; un doble toque en «Ninguno» cerraba en silencio
el siguiente grupo opcional.

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Mensajes/PaginadorListasWhatsApp.cs`,
  `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotOpcionesWhatsApp.cs`, `BotMenuWhatsApp.cs`,
  `docs/context/http/whatsapp.http`, `docs/context/glossary.md`, `docs/GLOSSARY.md` (donde citen los ids)
- Prueba: `PaginadorListasWhatsAppTests.cs`, `BotOpcionesWhatsAppTests.cs`, `BotMenuWhatsAppTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/OpcionesWhatsAppTests.cs`; revisar
  `apps/web/e2e-stack/whatsappOpciones.spec.ts` (ids leídos del buzón: no debe construir ids de control)

**Interfaces:**
- Produce: `SeleccionLista.Listo(Guid GrupoId)`, `SeleccionLista.VolverAElegir(Guid GrupoId)`,
  `SeleccionLista.PaginaOpciones(Guid GrupoId, int Pagina)`; `PaginadorListasWhatsApp.IdListo(Guid grupoId)`,
  `IdRehacer(Guid grupoId)`, `IdPaginaOpciones(Guid grupoId, int pagina)`; `Opciones(...)` recibe el `grupoId` de la
  lista. `BotOpcionesWhatsApp.ListoAsync`, `VolverAElegirAsync` y `PaginaAsync` reciben el grupo del toque: si no es el
  grupo en curso de la elección, reenvían la página 1 del grupo en curso sin cambiar la elección (RF-10); con la elección
  esperando la cantidad vuelven a pedirla conservando las opciones (como hoy, Ruling 2).

- [ ] **Paso 1: pruebas rojas:**
  - `026/RF-09: TryLeerId lee opc-listo:{N}, opc-rehacer:{N} y opcs:{N}:{n}; rechaza opc-listo, opc-rehacer y opcs:{n}
    sin grupo, opcs:{N}:0 y guid inválido`.
  - `026/RF-09: las filas de control de la lista de un grupo llevan su grupoId en todas las páginas`.
  - `026/RF-10: un «Ninguno» de una lista anterior (doble toque en un grupo opcional) reenvía el grupo opcional en curso
    sin cerrarlo y sin pedir la cantidad`.
  - `026/RF-10: un «↩️ Volver a elegir» de una lista anterior no borra lo elegido en el grupo en curso y lo reenvía`.
  - `026/RF-10: una página de una lista anterior reenvía la página 1 del grupo en curso`.
  - `026/RF-06: «✅ Listo» y «Ninguno» del grupo en curso siguen avanzando` (las pruebas existentes de T-06/T-10/T-11
    siguen en verde con los ids nuevos).
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar; actualizar los ids en `whatsapp.http` y los glosarios.
- [ ] **Paso 4:** Domain, Application y WebApi en verde; `tsc` limpio en `apps/web` si se tocó la spec e2e.
- [ ] **Paso 5: Commit** `fix(026): filas de control de la lista de opciones con su grupo`.
