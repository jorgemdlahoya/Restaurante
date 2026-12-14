---
feature: 027-us-04-ver-y-editar-el-carrito-en-el-chat
estado: borrador
---
# Tareas: US-04: ver y editar el carrito en el chatbot

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** desde el resumen del carrito o el resumen final, el cliente de WhatsApp toca «Editar carrito», elige una
línea y la quita o le cambia la cantidad (escrita, 0 pide confirmar), y el bot responde con el carrito actualizado.

**Arquitectura:**
- Domain (`WhatsApp/`): `CarritoWhatsApp.QuitarLinea` y `CambiarCantidad` (reinician el cierre, `UltimoCambio`,
  `UltimoMensajeAplicado`); `ConversacionWhatsApp.LineaEnEspera`.
- Application (`Features/WhatsApp/`): seis selecciones e ids nuevos en `PaginadorListasWhatsApp` y su lista
  `Lineas`; «cero» en `InterpreteMensajeCliente`; `LineaVista` gana el id de la línea; bot nuevo
  `BotEdicionCarritoWhatsApp`; tres botones en los resúmenes (`BotCarritoWhatsApp`, `BotCierreWhatsApp`); ruteo y
  espera en `BotMenuWhatsApp`; textos en `TextosBotWhatsApp`.
- Infrastructure: columna `linea_en_espera` en `conversaciones_whatsapp`, migración `WhatsAppEdicionCarrito`.
- Sin cambios en la web, el backoffice, el tablero ni la impresión.

**Stack:** .NET 10, MediatR, EF Core + Npgsql (`xmin`), xUnit, Testcontainers; Playwright (e2e-stack). Sin paquetes
nuevos.

**Spec:** `specs/027-us-04-ver-y-editar-el-carrito-en-el-chat/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Código de referencia: `CarritoWhatsApp`, `LineaCarritoWhatsApp`, `ConversacionWhatsApp`,
`ConversacionWhatsAppConfiguration`, `PaginadorListasWhatsApp` (`Categorias`, `Repartir`, `TryLeerId`),
`InterpreteMensajeCliente`, `ResumenCarritoWhatsApp` (`VistaCarrito`, `LineaVista`), `BotCarritoWhatsApp`
(`VerCarritoAsync`, `VistaVigenteAsync`, `EnviarVacioAsync`), `BotCierreWhatsApp` (`MostrarResumenAsync`),
`BotMenuWhatsApp` (orden de decisión), `TextosBotWhatsApp` (`Resumen`), `TextoWhatsApp`, `FormatoMonto`, dobles de
`apps/api/tests/Restaurante.Application.Tests/Dobles/`, `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/OpcionesWhatsAppTests.cs`,
`apps/web/e2e-stack/whatsappComun.ts`.

## Restricciones globales

- **Nombres de las pruebas:** `027/RF-NN: …` (o `027/RNF-NN: …`) en xUnit (`DisplayName`) y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`. Migración (desde `apps/api`): `dotnet tool run dotnet-ef --
  migrations add WhatsAppEdicionCarrito --project src/Restaurante.Infrastructure --startup-project
  src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`. Un hook bloquea combinar `cd` con escrituras y
  escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Ids nuevos** (Guid en formato `N`; página entera ≥ 1; un Guid o una página malformados no se reconocen, como hoy):
  `editar` → `SeleccionLista.EditarCarrito`; `edls:{pagina}` → `PaginaLineas(int Pagina)`; `edl:{lineaId}` →
  `Linea(Guid LineaId)`; `qtl:{lineaId}` → `QuitarLinea(Guid LineaId)`; `cql:{lineaId}` → `CambiarCantidadLinea(Guid
  LineaId)`; `sqt:{lineaId}` → `ConfirmarQuitarLinea(Guid LineaId)`. «Volver al carrito» y «No» usan `carrito`
  (`IdVerCarrito`). Los ids de la 023–026 no cambian.
- **Botones de los resúmenes:** resumen del carrito (024/RF-13) = `volver:cats` «Agregar más», `editar` «Editar
  carrito», `terminar` «Terminar pedido»; resumen final (025/RF-05) = `IdConfirmar(...)` «Confirmar pedido»,
  `volver:cats` «Agregar más», `editar` «Editar carrito». El mensaje de agregado (024/RF-10) y el recordatorio
  (024/RF-18) no cambian.
- **Textos exactos** (`TextosBotWhatsApp`; `{platillo}` = `LineaVista.Descripcion`, que ya lleva la variante entre
  paréntesis cuando toca; `{subtotal}` = `FormatoMonto.Formatear`):
  - `BotonEditarCarrito` «Editar carrito»; `CuerpoLineas` «¿Qué platillo quieres cambiar?»; `BotonLineas` «Elegir
    platillo».
  - Fila de línea: título `TextoWhatsApp.Recortar($"{cantidad}x {platillo}", 24)`; descripción
    `TextoWhatsApp.Recortar(({subtotal} o "ya no disponible") + (opciones ? " · " + string.Join(", ", opciones) : ""),
    72)`.
  - `DetalleLinea`: `{cantidad}x {platillo} · {subtotal o "ya no disponible"}` + `\n   + {opción}` por opción +
    `\n\n¿Qué quieres hacer?` (cuerpo de un mensaje de botones `qtl:` «Quitar», `cql:` «Cambiar cantidad», `carrito`
    «Volver al carrito»).
  - `LineaQuitada(platillo)` «Quitamos {platillo} de tu carrito.»
  - `PreguntaCantidadLinea(cantidad)` «Llevas {cantidad}. ¿Cuántos quieres? Escribe un número del 0 al 99; con 0 lo
    quitas.»
  - `CantidadCambiada(cantidad, platillo)` «Listo: {cantidad}x {platillo}.»
  - `CantidadLineaInvalida` «Escribe un número del 0 al 99.»
  - `ConfirmarQuitar(platillo)` «¿Quitar {platillo} de tu carrito?» con `sqt:` «Sí, quitar» y `carrito` «No».
  - `LineaYaNoEsta` «Esa línea ya no está en tu carrito.»
  - Se reutilizan `CarritoVacio` «Tu carrito está vacío.» + lista de categorías y el mensaje de cerrado de la 023.
- **Respuesta tras un cambio:** un mensaje de texto con el aviso («Quitamos …», «Listo: …», «Esa línea ya no está …»)
  y después el resumen del carrito con sus tres botones; si el carrito queda vacío, `CarritoVacio` + categorías.
- **Espera de la cantidad de una línea:** se captura al inicio del mensaje con la variante en espera y la elección
  (sólo con la conversación vigente) y `DejarDeEsperar()` la borra; sólo el paso de la cantidad de una línea (mensaje
  inválido) y `PedirCantidadAsync` la vuelven a fijar.
- **Registros (Art. 1.5):** nunca el teléfono, el texto del cliente ni el contenido del carrito; sólo ids y resultados.
- **Art. 5:** glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`: «edición del carrito por WhatsApp»),
  `docs/context/architecture-map.md`, `docs/context/http/whatsapp.http` (ids `editar`, `edl:`, `qtl:`, `cql:`,
  `sqt:`) y `docs/ONBOARDING.md` en T-08.

## Foco de revisión

1. **Doble toque en «Quitar» o «Sí, quitar»** (WhatsApp reentrega con otro id o el cliente toca dos veces): el
   segundo toque responde «Esa línea ya no está en tu carrito.» + resumen, sin error (prueba en T-06).
2. **Carrito caducado (2 h) mientras se espera la cantidad de una línea:** el número escrito responde «Tu carrito está
   vacío.» + categorías, sin crear carrito (prueba en T-06).
3. **Texto que parece nombre mientras se espera la cantidad de una línea** (tras TERMINAR se pidió el nombre y luego
   se tocó «Editar carrito»): «Juan» responde «Escribe un número del 0 al 99.», no se toma como nombre (prueba en T-07).
4. **«Confirmar pedido» de un resumen final anterior a una edición:** responde «Ese resumen ya no está vigente.» y el
   resumen del carrito (025/RF-11), sin registrar el pedido (prueba en T-07).
5. **Carrito con 20 líneas:** la lista se reparte en páginas; las filas de la página 2 llevan los ids `edl:` de sus
   líneas y «⬅ Volver al inicio» es `edls:1` (prueba en T-03).

---

### T-01 [RF-06, RF-08, RF-12, RF-14, RF-16, RF-17]: Quitar una línea y cambiar su cantidad en el carrito

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/CarritoWhatsApp.cs`, `LineaCarritoWhatsApp.cs`
- Crear: `apps/api/src/Restaurante.Domain/WhatsApp/ResultadoCambiarCantidad.cs`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/CarritoWhatsAppEdicionTests.cs`

**Interfaces:**
- Produce en `CarritoWhatsApp`:
  - `bool QuitarLinea(Guid lineaId, string idMensaje, DateTimeOffset ahora)`: si existe, la quita, reordena
    (`Orden` 0..n-1), `ReiniciarCierre()`, `UltimoCambio = ahora`, `UltimoMensajeAplicado = idMensaje` → `true`; si no,
    no cambia nada → `false`.
  - `ResultadoCambiarCantidad CambiarCantidad(Guid lineaId, int cantidad, string idMensaje, DateTimeOffset ahora)`:
    `cantidad` fuera de 1..`MaximoPorLinea` → `ArgumentOutOfRangeException`; línea inexistente → `LineaNoEncontrada`;
    misma cantidad → `SinCambio` (no toca nada); otra → fija la cantidad y hace lo mismo que `QuitarLinea` con el
    cierre, `UltimoCambio` y `UltimoMensajeAplicado` → `Cambiada`.
  - `enum ResultadoCambiarCantidad { Cambiada, SinCambio, LineaNoEncontrada }`.
- `LineaCarritoWhatsApp`: `internal void FijarCantidad(int cantidad)`.
- `Quitar(Guid lineaId)` (cierre, 026/RF-18) no cambia.

- [ ] **Paso 1: pruebas rojas** (Domain):
  - `027/RF-06: QuitarLinea quita la línea, reordena las demás, cambia UltimoCambio y UltimoMensajeAplicado y devuelve true`.
  - `027/RF-14: QuitarLinea y CambiarCantidad con el resumen mostrado dejan PasoCierre en Ninguno y borran los precios mostrados`.
  - `027/RF-08: CambiarCantidad fija la cantidad (de 2 a 5 queda 5) y devuelve Cambiada`.
  - `027/RF-08: CambiarCantidad a la misma cantidad devuelve SinCambio sin tocar UltimoCambio, el cierre ni UltimoMensajeAplicado`.
  - `027/RF-08: CambiarCantidad con 0 o 100 lanza ArgumentOutOfRangeException`.
  - `027/RF-12: QuitarLinea y CambiarCantidad de una línea inexistente no cambian nada (false / LineaNoEncontrada)`.
  - `027/RF-16: una línea se quita y cambia sin mirar el menú` (carrito con una variante cualquiera; no hay dependencia
    del menú en el dominio).
  - `027/RF-17: QuitarLinea y CambiarCantidad dejan UltimoMensajeAplicado con el id del mensaje`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~027/"` → FAIL (no compila).
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** Domain completa en verde.
- [ ] **Paso 5: Commit** `feat(027): quitar una línea y cambiar su cantidad en el carrito de WhatsApp`.

### T-02 [RF-07, RF-11]: Línea en espera de su cantidad en la conversación

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/ConversacionWhatsApp.cs`,
  `apps/api/src/Restaurante.Infrastructure/Persistencia/ConversacionWhatsAppConfiguration.cs`
- Crear: migración `WhatsAppEdicionCarrito`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/ConversacionWhatsAppTests.cs`,
  `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/RepositoriosWhatsAppTests.cs`

**Interfaces:**
- Produce en `ConversacionWhatsApp`: `Guid? LineaEnEspera`; `void EsperarCantidadDeLinea(Guid lineaId)` (la fija y
  borra `VarianteEnEspera`, `GrupoEnCurso` y `OpcionesElegidas`); `EmpezarEleccion`, `EsperarCantidad`,
  `DejarDeEsperar()` y `Terminar()` la borran.
- Columna: `linea_en_espera uuid null`, sin clave foránea.

- [ ] **Paso 1: pruebas rojas:**
  - `027/RF-07: EsperarCantidadDeLinea fija LineaEnEspera y borra la variante en espera y la elección de opciones`.
  - `027/RF-11: DejarDeEsperar, Terminar, EmpezarEleccion y EsperarCantidad borran LineaEnEspera`.
  - `027/RNF-04 (integración): la conversación guarda y relee LineaEnEspera`.
- [ ] **Paso 2:** filtro `027/` en Domain → FAIL.
- [ ] **Paso 3:** implementar, configurar EF y generar la migración.
- [ ] **Paso 4:** Domain y la prueba de integración `027/` en verde; las `023/`–`026/` de la conversación siguen igual.
- [ ] **Paso 5: Commit** `feat(027): línea en espera de su cantidad en la conversación de WhatsApp`.

### T-03 [RF-03, RF-04, RF-05, RF-06, RF-07, RF-09]: Ids, lista de líneas y «cero»

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Mensajes/PaginadorListasWhatsApp.cs`,
  `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/InterpreteMensajeCliente.cs`
- Prueba: `PaginadorListasWhatsAppTests.cs`, `InterpreteMensajeClienteTests.cs`

**Interfaces:**
- Produce en `PaginadorListasWhatsApp`: las seis `SeleccionLista` de las Restricciones globales; `const string
  IdEditarCarrito = "editar"`; `static string IdPaginaLineas(int pagina)`, `IdLinea(Guid)`, `IdQuitarLinea(Guid)`,
  `IdCambiarCantidadLinea(Guid)`, `IdConfirmarQuitarLinea(Guid)`; lectura en `TryLeerId`;
  `static IReadOnlyList<FilaLista> Lineas(IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> lineas, int
  pagina)`: reparte como `Categorias` (`Repartir(..., volverEnPrimera: false)`, página fuera de rango se acota), filas
  `edl:{id}`, «Ver más ▸» → `edls:{n+1}`, «⬅ Volver al inicio» → `edls:1`.
- `InterpreteMensajeCliente`: «cero» (normalizado, sin importar mayúsculas ni acentos) → `IntencionCliente.Cantidad(0)`.

- [ ] **Paso 1: pruebas rojas:**
  - `027/RF-03: cada Id… se lee de vuelta con TryLeerId en su SeleccionLista con el mismo Guid`.
  - `027/RF-05: edl:, qtl:, cql: y sqt: con un Guid malformado, edls:0 y edls:x no se reconocen`.
  - `027/RF-04: 5 líneas → una página de 5 filas sin navegación`.
  - `027/RF-04: 20 líneas → página 1 con 9 líneas + "Ver más ▸" (edls:2); página 2 con las líneas siguientes, sus ids edl: y "⬅ Volver al inicio" (edls:1); ninguna página pasa de 10 filas`.
  - `027/RF-09: "cero", "Cero" y "0" se interpretan como Cantidad(0)`.
  - `027/RF-06: qtl:{id} se lee como QuitarLinea` y `027/RF-07: cql:{id} se lee como CambiarCantidadLinea`.
- [ ] **Paso 2:** filtro `027/` en Application → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** Application completa en verde (las `024/RF-06` con «0» siguen pidiendo «Escribe un número del 1 al 99.»).
- [ ] **Paso 5: Commit** `feat(027): ids de edición del carrito y lista de líneas`.

### T-04 [RF-01, RF-02]: «Editar carrito» en los resúmenes

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotCarritoWhatsApp.cs`,
  `BotCierreWhatsApp.cs`, `TextosBotWhatsApp.cs`
- Prueba: `BotCarritoWhatsAppTests.cs`, `BotCierreWhatsAppTests.cs`; ajustar las pruebas `024/`/`025/` que contaban
  dos botones en esos resúmenes

**Interfaces:**
- Consume: `PaginadorListasWhatsApp.IdEditarCarrito` (T-03).
- Produce en `BotCarritoWhatsApp`: `Task EnviarResumenAsync(MensajeEntranteWhatsApp mensaje, VistaMenuWhatsApp menu,
  string? aviso, CancellationToken ct)`: si `aviso` no es null lo envía como texto; luego el resumen del carrito vigente
  (texto `Resumen` + botones de las Restricciones globales) o, si no hay líneas que mostrar, `CarritoVacio` +
  categorías. `VerCarritoAsync` delega con `aviso: null`. `TextosBotWhatsApp.BotonEditarCarrito`.

- [ ] **Paso 1: pruebas rojas:**
  - `027/RF-01: CARRITO con artículos responde el resumen y los botones "Agregar más" (volver:cats), "Editar carrito" (editar) y "Terminar pedido" (terminar), en ese orden`.
  - `027/RF-01: EnviarResumenAsync con aviso envía primero el aviso y luego el resumen; con el carrito vacío, el aviso, "Tu carrito está vacío." y categorías`.
  - `027/RF-02: el resumen final lleva "Confirmar pedido", "Agregar más" y "Editar carrito", en ese orden`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar y ajustar las aserciones de dos botones de las pruebas `024/`/`025/` existentes (sólo el
  conteo/orden de botones, no su intención).
- [ ] **Paso 4:** Application y WebApi completas en verde.
- [ ] **Paso 5: Commit** `feat(027): botón Editar carrito en el resumen del carrito y el resumen final`.

### T-05 [RF-03, RF-04, RF-05, RF-12, RF-13, RF-16]: Lista de líneas y detalle de una línea

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotEdicionCarritoWhatsApp.cs`
- Modificar: `ResumenCarritoWhatsApp.cs` (`LineaVista` gana el id), `TextosBotWhatsApp.cs`,
  `apps/api/src/Restaurante.Application/DependencyInjection.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/BotEdicionCarritoWhatsAppTests.cs`; ajustar
  las 5 construcciones de `LineaVista`

**Interfaces:**
- Consume: T-03 (`Lineas`, ids), T-04 (`EnviarResumenAsync`).
- Produce:
  - `LineaVista(Guid LineaId, string Descripcion, int Cantidad, decimal? Subtotal, IReadOnlyList<string> Opciones)`.
  - `BotEdicionCarritoWhatsApp` (scoped; depende de `ICarritoWhatsAppRepository`, `ResumenCarritoWhatsApp`,
    `BotCarritoWhatsApp`, `IMensajeroWhatsApp`, `IReloj`): `Task MostrarLineasAsync(MensajeEntranteWhatsApp mensaje,
    VistaMenuWhatsApp menu, int pagina, CancellationToken ct)` y `Task MostrarLineaAsync(MensajeEntranteWhatsApp
    mensaje, VistaMenuWhatsApp menu, Guid lineaId, CancellationToken ct)`.
  - Regla de búsqueda (la usan también T-06): carrito inexistente, caducado (`!EstaVigente(reloj.Ahora)`) o con la vista
    vacía → `CarritoVacio` + categorías (RF-13); línea que no está en la vista → `EnviarResumenAsync(…,
    LineaYaNoEsta, …)` (RF-12).
  - Textos de fila y `DetalleLinea` de las Restricciones globales.

- [ ] **Paso 1: pruebas rojas** (dobles en memoria):
  - `027/RF-03: Editar carrito con 2 líneas envía la lista "¿Qué platillo quieres cambiar?" con el botón "Elegir platillo" y filas "2x Taco" / "$90.00 · Pastor, Salsa verde" en el orden del carrito`.
  - `027/RF-03: un título de más de 24 y una descripción de más de 72 caracteres se recortan con TextoWhatsApp.Recortar`.
  - `027/RF-04: MostrarLineasAsync con la página 2 de un carrito de 12 líneas envía las líneas 10 a 12 con "⬅ Volver al inicio"`.
  - `027/RF-05: tocar una línea envía "2x Combinado (Grande) · $180.00\n   + Tinga\n   + Pastor\n\n¿Qué quieres hacer?" con "Quitar" (qtl:), "Cambiar cantidad" (cql:) y "Volver al carrito" (carrito)`.
  - `027/RF-16: una línea que ya no está a la venta sale en la lista con la descripción "ya no disponible" y su detalle dice "· ya no disponible"`.
  - `027/RF-13: Editar carrito con el carrito vacío o caducado responde "Tu carrito está vacío." y la lista de categorías`.
  - `027/RF-12: tocar edl: de una línea que ya no está responde "Esa línea ya no está en tu carrito." y el resumen del carrito`.
  - `027/RNF-02: ningún botón pasa de 20 caracteres y ninguna lista de 10 filas`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar y registrar el bot en DI.
- [ ] **Paso 4:** Application completa en verde.
- [ ] **Paso 5: Commit** `feat(027): lista de líneas y detalle de una línea del carrito por WhatsApp`.

### T-06 [RF-06, RF-07, RF-08, RF-09, RF-10, RF-12, RF-13, RF-14, RF-16]: Quitar y cambiar la cantidad desde el bot

**Archivos:**
- Modificar: `BotEdicionCarritoWhatsApp.cs`, `TextosBotWhatsApp.cs`
- Prueba: `BotEdicionCarritoWhatsAppTests.cs`

**Interfaces:**
- Consume: T-01, T-02, T-05.
- Produce en `BotEdicionCarritoWhatsApp` (todos con `MensajeEntranteWhatsApp mensaje`, `VistaMenuWhatsApp menu`,
  `CancellationToken ct`; misma regla de búsqueda que T-05):
  - `Task QuitarAsync(mensaje, menu, Guid lineaId, ct)`: `QuitarLinea(lineaId, mensaje.IdWhatsApp, reloj.Ahora)` y
    `EnviarResumenAsync(…, LineaQuitada(platillo), …)`; vacío tras quitar → aviso + `CarritoVacio` + categorías.
  - `Task ConfirmarQuitarAsync(...)` = `QuitarAsync`.
  - `Task PedirCantidadAsync(mensaje, ConversacionWhatsApp conversacion, menu, Guid lineaId, ct)`:
    `EsperarCantidadDeLinea(lineaId)` y `PreguntaCantidadLinea(cantidad)`.
  - `Task RecibirCantidadAsync(mensaje, ConversacionWhatsApp conversacion, menu, Guid lineaId, IntencionCliente
    intencion, ct)`: `Cantidad` 1–99 → `CambiarCantidad` y `EnviarResumenAsync(…, CantidadCambiada(n, platillo), …)`
    (también con `SinCambio`); `Cantidad(0)` → botones `ConfirmarQuitar(platillo)` / «Sí, quitar» (`sqt:`) / «No»
    (`carrito`), sin espera; cualquier otra intención (otra cantidad, `NoReconocido`, mensaje no texto) →
    `CantidadLineaInvalida` y `EsperarCantidadDeLinea(lineaId)` otra vez.

- [ ] **Paso 1: pruebas rojas:**
  - `027/RF-06: Quitar responde "Quitamos Taco (Grande) de tu carrito." y el resumen sin esa línea, con el total recalculado`.
  - `027/RF-06: quitar la última línea responde el aviso, "Tu carrito está vacío." y categorías`.
  - `027/RF-07: Cambiar cantidad responde "Llevas 2. ¿Cuántos quieres? Escribe un número del 0 al 99; con 0 lo quitas." y deja la conversación esperando esa línea`.
  - `027/RF-08: escribir 5 deja la línea en 5 (no 7) y responde "Listo: 5x Taco." y el resumen con el total nuevo`.
  - `027/RF-08: escribir la misma cantidad responde igual y no reinicia el cierre`.
  - `027/RF-09: escribir 0 pregunta "¿Quitar Taco de tu carrito?" con "Sí, quitar" (sqt:) y "No" (carrito); "Sí, quitar" la quita`.
  - `027/RF-10: 100, "-1", "2.5", "hola qué tal" y una imagen responden "Escribe un número del 0 al 99." y siguen esperando la línea`.
  - `027/RF-12: un segundo "Quitar" o "Sí, quitar" de la misma línea responde "Esa línea ya no está en tu carrito." y el resumen` (Foco 1).
  - `027/RF-12: un número para una línea que ya no está responde "Esa línea ya no está en tu carrito."`.
  - `027/RF-13: un número con el carrito caducado responde "Tu carrito está vacío." y categorías, sin crear carrito` (Foco 2).
  - `027/RF-14: quitar o cambiar con el resumen final mostrado deja PasoCierre en Ninguno`.
  - `027/RF-16: una línea que ya no está a la venta se quita y cambia de cantidad`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** Application completa en verde.
- [ ] **Paso 5: Commit** `feat(027): quitar y cambiar la cantidad de una línea por WhatsApp`.

### T-07 [RF-10, RF-11, RF-14, RF-15, RF-17]: Orden de decisión del bot con la edición

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotMenuWhatsApp.cs`
- Prueba: `BotMenuWhatsAppTests.cs` (su fábrica construye también `BotEdicionCarritoWhatsApp`)

**Interfaces:**
- Consume: T-02, T-05, T-06.
- Produce (según `diseno.md`, Arquitectura): al inicio se captura `LineaEnEspera` (sólo conversación vigente); paso 4:
  con `UltimoMensajeAplicado` igual al id del mensaje, `QuitarLinea` y `ConfirmarQuitarLinea` responden
  `VerCarritoAsync` sin aplicar; paso 9: `EditarCarrito` → `MostrarLineasAsync(1)`, `PaginaLineas` →
  `MostrarLineasAsync(n)`, `Linea` → `MostrarLineaAsync`, `QuitarLinea` → `QuitarAsync`, `CambiarCantidadLinea` →
  `PedirCantidadAsync`, `ConfirmarQuitarLinea` → `ConfirmarQuitarAsync`; paso nuevo antes del 11: con `LineaEnEspera`
  capturada → `RecibirCantidadAsync`; paso 11 exige además que no hubiera `LineaEnEspera`. El constructor gana
  `BotEdicionCarritoWhatsApp edicion`.

- [ ] **Paso 1: pruebas rojas:**
  - `027/RF-11: CARRITO, MENÚ, un saludo, CANCELAR o tocar una categoría mientras se espera la cantidad de una línea se atienden como siempre y luego "3" no cambia la línea`.
  - `027/RF-11: la espera de una línea no sobrevive al fin de la conversación de 30 minutos`.
  - `027/RF-10: tras TERMINAR (pide nombre) → Editar carrito → Cambiar cantidad, escribir "Juan" responde "Escribe un número del 0 al 99." y no lo toma como nombre` (Foco 3).
  - `027/RF-14: tras el resumen final, Editar → Quitar una línea → el "Confirmar pedido" anterior responde "Ese resumen ya no está vigente." y el resumen del carrito; TERMINAR vuelve a pedir el nombre con "Usar {nombre}"` (Foco 4).
  - `027/RF-15: fuera de horario, Editar carrito, una fila edl:, Quitar, Cambiar cantidad, Sí, quitar y la cantidad escrita responden el cerrado de la 023 sin cambiar el carrito y sin espera`.
  - `027/RF-17: el mismo mensaje de "Quitar", "Sí, quitar" o de la cantidad escrita procesado dos veces aplica el cambio una vez y la segunda responde el resumen`.
- [ ] **Paso 2:** filtro → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** Application completa en verde.
- [ ] **Paso 5: Commit** `feat(027): orden de decisión del bot con la edición del carrito`.

### T-08 [RF-06, RF-08, RF-09, RF-14]: Flujo completo, sistema real y documentación

**Archivos:**
- Crear: `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/EdicionCarritoWhatsAppTests.cs`,
  `apps/web/e2e-stack/whatsappEditarCarrito.spec.ts` (reutiliza `whatsappComun.ts`)
- Modificar: `docs/GLOSSARY.md`, `docs/context/glossary.md`, `docs/context/architecture-map.md`,
  `docs/context/http/whatsapp.http`, `docs/ONBOARDING.md`; revisar `apps/web/e2e-stack/whatsappCarrito.spec.ts` y
  `whatsappCierre.spec.ts` por aserciones de dos botones en los resúmenes

- [ ] **Paso 1: pruebas WebApi** (procesador de la bandeja + `FabricaApi`, ids leídos de los mensajes salientes, como
  `OpcionesWhatsAppTests`):
  - `027/RF-08: agregar 2 platillos → CARRITO → Editar carrito → línea → Cambiar cantidad → "3" → el resumen muestra 3x y el total recalculado`.
  - `027/RF-06: Editar carrito → línea → Quitar → el resumen ya no la tiene`.
  - `027/RF-09: Cambiar cantidad → "0" → Sí, quitar → "Tu carrito está vacío." y categorías`.
  - `027/RF-14: TERMINAR → nombre → Editar carrito en el resumen final → Cambiar cantidad → TERMINAR pide el nombre otra vez → confirmar registra el pedido con la cantidad editada`.
- [ ] **Paso 2:** WebApi completa en verde; si algo falla, corregir en producción (no en la prueba).
- [ ] **Paso 3: prueba e2e-stack** `test("027/RF-08: el cliente edita su carrito por WhatsApp y confirma")`, con
  `test.setTimeout(150_000)`: crea por la API de administración 2 platillos, los agrega por WhatsApp, cambia la
  cantidad de uno y quita el otro desde «Editar carrito», termina, da el nombre, confirma y comprueba en el tablero de
  Caja la cantidad editada. Teléfono único por corrida; ids leídos del buzón.
- [ ] **Paso 4:** `npx playwright test -c playwright.stack.config.ts --list` (desde `apps/web`) lista la prueba y `tsc`
  limpio; si el stack se puede levantar, ejecutarla.
- [ ] **Paso 5:** documentación de Art. 5.
- [ ] **Paso 6: Commit** `test(027): edición del carrito por WhatsApp por la bandeja, con el sistema real y documentación`.
