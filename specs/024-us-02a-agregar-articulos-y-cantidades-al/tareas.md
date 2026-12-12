---
feature: 024-us-02a-agregar-articulos-y-cantidades-al
estado: borrador
---
# Tareas: US-02a: Agregar artículos y cantidades al carrito por WhatsApp

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** desde el detalle de un platillo en el bot de WhatsApp, el cliente agrega el platillo a su carrito
eligiendo variante y cantidad, ve el carrito con su total, «termina» el pedido (resumen con aviso de cierre próximo),
lo vacía con CANCELAR, y el carrito caduca a las 2 horas sin cambios.

**Arquitectura:**
- Domain (`WhatsApp/`): `CarritoWhatsApp` + `LineaCarritoWhatsApp` (nuevos); `ConversacionWhatsApp` gana
  `VarianteEnEspera`.
- Application (`Features/WhatsApp/`): `ICarritoWhatsAppRepository`; intérprete e ids extendidos; `MenuWhatsApp` con
  variantes pedibles; `ResumenCarritoWhatsApp` y `BotCarritoWhatsApp` (nuevos); `BotMenuWhatsApp` con el nuevo orden de
  decisión; `PurgarCarritosWhatsAppCommand`.
- Infrastructure: 2 tablas + columna, migración `WhatsAppCarrito`, `CarritoWhatsAppRepository`.
- WebApi: el procesador de la bandeja lanza la purga de carritos junto a la del buzón.

**Stack:** .NET 10, MediatR, EF Core + Npgsql (`xmin`), xUnit, Testcontainers; Playwright (e2e-stack). Sin paquetes
nuevos.

**Spec:** `specs/024-us-02a-agregar-articulos-y-cantidades-al/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Código de referencia (feature 023): `BotMenuWhatsApp`, `AtenderMensajeWhatsAppCommand`,
`InterpreteMensajeCliente`, `PaginadorListasWhatsApp`, `MenuWhatsApp`, `DetallePlatilloWhatsApp`, `TextosBotWhatsApp`,
`TextoWhatsApp`, `ConversacionWhatsApp` (+ configuración y repositorio), `PurgarBuzonWhatsAppCommand`,
`ProcesadorBandejaWhatsApp`, dobles `ConversacionesWhatsAppEnMemoria`, `BajasAvisosEnMemoria`,
`MensajeroWhatsAppEspia`, `apps/web/e2e-stack/whatsappMenu.spec.ts`. Reglas del menú: `VariantesOfrecidas`,
`GruposVisibles.Filtrar`, `IGrupoModificadoresRepository.ListarVinculosDeGruposActivosAsync`. Montos: `FormatoMonto`.

## Restricciones globales

- **Nombres de las pruebas:** `024/RF-NN: …` (o `024/RNF-NN: …`) en xUnit (`DisplayName`) y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`. Migración: `dotnet tool run dotnet-ef -- migrations add
  WhatsAppCarrito --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure
  --output-dir Persistencia/Migraciones` (desde `apps/api`). Un hook bloquea combinar `cd` con escrituras y escribir
  archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Límites:** `CarritoWhatsApp.MaximoPorLinea = 99`, `MaximoLineas = 20` (cuentan también las líneas que ya no están a
  la venta), `Vigencia = 2 h` desde `UltimoCambio` (sólo agregar lo cambia; vigente si `ahora - UltimoCambio < 2 h`).
  Conversación vigente: < 30 min (023). Lista de variantes: máximo 10 filas, las primeras en el orden del menú. WhatsApp:
  máximo 3 botones de respuesta, título de botón 20, cuerpo de botones 1024, título de fila 24, descripción 72.
- **Ids nuevos** (GUID formato `N`): `agr:{platilloId}`, `var:{varianteId}`, `cant:{varianteId}:{n}` (n 1–99),
  `carrito`, `terminar`. «Agregar más» = `volver:cats` (023).
- **Botones** (títulos exactos): detalle `Agregar` · `Ver platillos` · `Ver categorías`; cantidad `1` · `2` · `3`;
  tras agregar y en los topes `Agregar más` · `Ver carrito` · `Terminar pedido`; tras el resumen `Agregar más` ·
  `Terminar pedido`; tras terminar `Agregar más` · `Ver carrito`; recordatorio `Ver carrito` · `Terminar pedido`.
- **Textos exactos** (en `TextosBotWhatsApp`):
  - No se puede pedir (cuerpo de los botones del detalle): `Este platillo aún no se puede pedir por WhatsApp.`
  - Lista de tamaños: cuerpo `¿Qué tamaño quieres?`, botón de lista `Ver tamaños`, fila título = nombre de la variante
    (`TextoWhatsApp.TituloFila`), descripción = `FormatoMonto.Formatear(precio)`.
  - Cantidad (cuerpo de los botones): `¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.`
  - Cantidad inválida (cuerpo de los botones): `Escribe un número del 1 al 99.`
  - Confirmación (cuerpo de los botones): `{cantidad}x {platillo} agregado. Tu carrito: {artículos} · {total}` donde
    `{artículos}` = `1 artículo` o `{n} artículos`.
  - Tope por línea (cuerpo): `No puedes llevar más de 99 de un mismo platillo. Ya tienes {n} en tu carrito.`
  - Tope de líneas (cuerpo): `Tu carrito ya tiene 20 platillos distintos, que es el máximo. Escribe CANCELAR si
    quieres vaciarlo.`
  - Resumen (mensaje de texto): `🛒 Tu carrito:` + salto + una línea por línea `{cantidad}x {platillo} · {subtotal}` o
    `{cantidad}x {platillo} · ya no disponible` + salto + `Total: {total}`; luego un mensaje de botones con cuerpo
    `¿Qué quieres hacer?`.
  - Terminar (texto): el resumen + salto doble + `El cierre de pedidos por WhatsApp estará disponible muy pronto.`;
    luego botones con cuerpo `¿Qué quieres hacer?`.
  - Carrito vacío (texto): `Tu carrito está vacío.`, luego la lista de categorías.
  - Recordatorio (cuerpo de botones, tras la lista de la bienvenida): `Tienes {artículos} en tu carrito ({total}).`
  - Cancelar (texto): `Listo, vacié tu carrito.`, luego la lista de categorías.
  - Ayuda: `No entendí tu mensaje. Escribe MENÚ para ver el menú, CARRITO para ver tu carrito, CANCELAR para vaciarlo
    o BAJA para dejar de recibir avisos.`
  - `{platillo}` = nombre completo del platillo + ` ({variante})` si el platillo tiene más de una variante `Activa` en
    el catálogo (aunque esté agotada o exija modificadores). Montos con `FormatoMonto.Formatear`.
- **Cantidad escrita:** se lee del texto original recortado: `^[0-9]{1,3}$`, o tras la normalización de la 023 una de
  `uno`, `una`, `dos`, `tres`, `cuatro`, `cinco`, `seis`, `siete`, `ocho`, `nueve`, `diez`. Comandos: `cancelar`,
  `carrito`, `terminar` (normalizados como `menu`/`baja`).
- **Orden de decisión del bot** (diseño): BAJA → inactiva → CANCELAR → reintento ya aplicado → fuera de horario
  (cerrado + borrar espera) → CARRITO/TERMINAR escritos → bienvenida (+ recordatorio) → selección → espera de cantidad
  → ayuda. Toda acción salvo la espera borra `VarianteEnEspera`.
- **Registros (Art. 1.5):** nunca el teléfono completo, el texto de los mensajes ni el contenido del carrito; sólo ids.
- **Art. 5:** glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`: «carrito de WhatsApp»),
  `docs/context/architecture-map.md`, `docs/context/http/whatsapp.http` (ejemplos de agregar y ver carrito) en T-09.

## Foco de revisión

1. Un reintento del mismo mensaje (la bandeja reintenta tras un fallo después del primer envío del buzón) no suma dos
   veces, sea botón `cant:` o un «3» escrito cuya espera ya se borró (prueba en T-07).
2. «-1», «2.5», «1 000» y «x3» no se interpretan como cantidad aunque la normalización de la 023 los convierta en
   dígitos (prueba en T-03).
3. Una variante que se agota o pasa a exigir un grupo obligatorio entre «Agregar» y la cantidad responde «Eso ya no
   está disponible.» y el carrito no cambia (prueba en T-06).
4. El carrito de un teléfono en la sucursal A no aparece al escribir a la sucursal B (filtro por sucursal), ni la purga
   necesita contexto (prueba en T-02).
5. Con la conversación de 30 min caducada y el carrito vigente, «CARRITO» muestra el resumen y un «4» suelto recibe la
   bienvenida con recordatorio, no se agrega (prueba en T-07).

---

### T-01 [RF-07, RF-08, RF-09, RF-17]: Carrito en el dominio y espera de cantidad

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/WhatsApp/CarritoWhatsApp.cs`, `LineaCarritoWhatsApp.cs`,
  `ResultadoAgregarCarrito.cs`
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/ConversacionWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/CarritoWhatsAppTests.cs`, `ConversacionWhatsAppTests.cs`

**Interfaces:**
- Produce:
  - `CarritoWhatsApp : IEntidadDeSucursal` con `Crear(Guid restauranteId, Guid sucursalId, string telefono,
    DateTimeOffset ahora)` (teléfono E.164, `TelefonoWhatsApp.ExigirE164`), `IReadOnlyList<LineaCarritoWhatsApp>
    Lineas`, `DateTimeOffset UltimoCambio`, `string? UltimoMensajeAplicado`, `bool EstaVigente(DateTimeOffset)`,
    `ResultadoAgregarCarrito Agregar(Guid varianteId, int cantidad, string idMensaje, DateTimeOffset ahora)`,
    `void Vaciar()`, constantes `MaximoPorLinea = 99`, `MaximoLineas = 20`, `static readonly TimeSpan Vigencia`.
  - `abstract record ResultadoAgregarCarrito` con `Agregada`, `Sumada(int Total)`, `ExcedeMaximoPorLinea(int Actual)`,
    `ExcedeMaximoLineas`, `YaAplicado`.
  - `LineaCarritoWhatsApp`: `Id`, `CarritoId`, `VarianteId`, `Cantidad`, `IReadOnlyList<Guid> OpcionIds` (vacía),
    `Orden`.
  - `ConversacionWhatsApp`: `Guid? VarianteEnEspera`, `EsperarCantidad(Guid varianteId)`, `DejarDeEsperar()`;
    `Terminar()` también borra la espera.
- Reglas: `Agregar` lanza `ArgumentOutOfRangeException` si `cantidad` no está en 1–99; si `idMensaje ==
  UltimoMensajeAplicado` devuelve `YaAplicado` sin cambios; con los topes devuelve el resultado sin cambios; si no,
  suma o crea la línea, fija `UltimoCambio = ahora` y `UltimoMensajeAplicado = idMensaje`. `Vaciar` quita las líneas y
  borra `UltimoMensajeAplicado`.

- [ ] **Paso 1: pruebas rojas:**
  - `024/RF-07: agregar la misma variante suma la cantidad en la misma línea`;
    `024/RF-07: otra variante crea una línea nueva con OpcionIds vacía`.
  - `024/RF-08: 98 + 2 devuelve ExcedeMaximoPorLinea(98) sin cambiar el carrito`; `024/RF-08: 98 + 1 deja 99`.
  - `024/RF-09: la línea 21 devuelve ExcedeMaximoLineas; sumar a una línea existente con 20 líneas sí se permite`.
  - `024/RF-17: el carrito sigue vigente a 1:59:59 del último cambio y caduca a las 2:00:00`.
  - `024/RNF-03: un segundo Agregar con el mismo idMensaje devuelve YaAplicado y no suma`.
  - `024/RF-05: EsperarCantidad guarda la variante; Terminar y DejarDeEsperar la borran`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~024/"` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** mismas pruebas → PASS; Domain completo en verde.
- [ ] **Paso 5: Commit** `feat(024): carrito de WhatsApp en el dominio`.

### T-02 [RF-16, RF-17, RF-20]: Persistencia del carrito y de la espera de cantidad

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/ICarritoWhatsAppRepository.cs`
- Crear en `apps/api/src/Restaurante.Infrastructure/Persistencia/`: `CarritoWhatsAppConfiguration.cs`,
  `LineaCarritoWhatsAppConfiguration.cs`, `CarritoWhatsAppRepository.cs`; migración `WhatsAppCarrito` en
  `Persistencia/Migraciones/`
- Modificar: `ConversacionWhatsAppConfiguration.cs` (columna `variante_en_espera`), `RestauranteDbContext` (DbSets),
  `apps/api/src/Restaurante.Infrastructure/DependencyInjection.cs`
- Crear dobles: `apps/api/tests/Restaurante.Application.Tests/Dobles/CarritosWhatsAppEnMemoria.cs`; en
  `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/WhatsAppEnMemoria.cs` el equivalente, registrado en
  `FabricaApi`
- Prueba: `apps/api/tests/Restaurante.Infrastructure.Tests/` (integración, `CarritoWhatsAppRepositoryTests`)

**Interfaces:**
- Produce `ICarritoWhatsAppRepository`:
  - `Task<CarritoWhatsApp?> ObtenerAsync(string telefono, CancellationToken ct)` — sucursal del contexto, con líneas;
    devuelve el carrito aunque esté caducado (decide quien llama).
  - `void Agregar(CarritoWhatsApp carrito)`, `void Quitar(CarritoWhatsApp carrito)`.
  - `Task<int> BorrarCaducadosAsync(DateTimeOffset limite, CancellationToken ct)` — sin contexto
    (`IgnoreQueryFilters`), borra los de `ultimo_cambio < limite` con sus líneas, por lotes de 500.
  - `Task GuardarCambiosAsync(CancellationToken ct)`.
- Tablas y columnas del diseño («Datos»): `carritos_whatsapp` (único `sucursal_id, telefono`; índice `ultimo_cambio`;
  `ultimo_mensaje_aplicado` varchar 128 nulable; `xmin`), `lineas_carrito_whatsapp` (FK cascada, check `cantidad
  between 1 and 99`, `opcion_ids uuid[]` default `{}`, `orden`), `conversaciones_whatsapp.variante_en_espera`.

- [ ] **Paso 1: pruebas rojas (integración):**
  - `024/RF-17: BorrarCaducadosAsync borra sin contexto los carritos de cualquier sucursal con último cambio anterior
    al límite, con sus líneas, y conserva los vigentes`.
  - `024/RF-16: ObtenerAsync en la sucursal B no ve el carrito del mismo teléfono en la sucursal A`.
  - `024/RF-20: Quitar borra el carrito y sus líneas en cascada`.
  - `024/RF-07: guardar y releer conserva líneas en orden, OpcionIds vacía y UltimoMensajeAplicado`.
  - `024/RF-05: la conversación guarda y relee VarianteEnEspera`.
  - `024/RNF-03: dos contextos que modifican el mismo carrito: el segundo guardado lanza DbUpdateConcurrencyException`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~024/"` → FAIL.
- [ ] **Paso 3:** implementar configuraciones, repositorio, migración (revisar que sólo agrega las 2 tablas y la
  columna), DI y dobles.
- [ ] **Paso 4:** mismas pruebas → PASS; suite no-integración en verde (los dobles compilan).
- [ ] **Paso 5: Commit** `feat(024): persistencia del carrito de WhatsApp`.

### T-03 [RF-05, RF-06, RF-13, RF-15, RF-19, RF-21]: Intérprete de comandos, cantidades e ids del carrito

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/InterpreteMensajeCliente.cs`,
  `apps/api/src/Restaurante.Application/Features/WhatsApp/Mensajes/PaginadorListasWhatsApp.cs` (y `SeleccionLista`)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/WhatsApp/` (`InterpreteMensajeClienteTests`,
  `PaginadorListasWhatsAppTests`)

**Interfaces:**
- Produce:
  - `IntencionCliente.Cancelar`, `VerCarrito`, `Terminar`, `Cantidad(int Valor)` (sólo si el texto es cantidad con
    la regla global; el rango lo valida el bot, así que «0» y «100» son `Cantidad(0)`/`Cantidad(100)`).
  - `SeleccionLista.Agregar(Guid PlatilloId)`, `Variante(Guid VarianteId)`, `CantidadElegida(Guid VarianteId, int
    Cantidad)`, `VerCarrito`, `Terminar`; `TryLeerId` los reconoce (`cant:` con n fuera de 1–99 o no numérico → no
    reconocido).
  - `static string PaginadorListasWhatsApp.IdAgregar(Guid)`, `IdVariante(Guid)`, `IdCantidad(Guid, int)`, constantes
    `IdVerCarrito = "carrito"`, `IdTerminar = "terminar"`.

- [ ] **Paso 1: pruebas rojas:**
  - `024/RF-19: «Cancelar», «CANCELAR!» y «cancelár» son Cancelar`; `024/RF-13: «carrito» es VerCarrito`;
    `024/RF-15: «Terminar.» es Terminar`.
  - `024/RF-05: «4», «  12 », «099» y «dos», «Una», «DIEZ» son Cantidad(4/12/99/2/1/10)`.
  - `024/RF-06: «-1», «2.5», «1 000», «x3», «once» y «1000» no son Cantidad`; `«0» es Cantidad(0)`.
  - `024/RF-21: «hola» sigue siendo Saludo y un texto libre NoReconocido`.
  - `024/RF-05: los ids agr:, var:, cant:{id}:3, carrito y terminar se leen; cant:{id}:0, cant:{id}:abc y agr:xyz no`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~024/"` → FAIL.
- [ ] **Paso 3:** implementar (la cantidad se evalúa sobre `texto.Trim()` antes de normalizar).
- [ ] **Paso 4:** PASS; las pruebas `023/` del intérprete siguen en verde.
- [ ] **Paso 5: Commit** `feat(024): comandos, cantidades e ids del carrito en el intérprete`.

### T-04 [RF-01, RF-02, RF-03, RF-11]: Variantes pedibles por WhatsApp y botón «Agregar» en el detalle

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/MenuWhatsApp.cs`,
  `BotMenuWhatsApp.cs` (botones del detalle), `TextosBotWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/WhatsApp/MenuWhatsAppTests.cs`, `BotMenuWhatsAppTests.cs`

**Interfaces:**
- Consume: `IGrupoModificadoresRepository.ListarVinculosDeGruposActivosAsync`, `GruposVisibles.Filtrar`.
- Produce:
  - `PlatilloWhatsApp.Variantes` pasa a `IReadOnlyList<VarianteWhatsApp>` con `record VarianteWhatsApp(Guid Id, string
    Nombre, decimal Precio, bool Pedible)` (las a la venta; `Pedible` = sin grupo obligatorio visible propio) y
    `bool PlatilloWhatsApp.SePuedePedir` (= sin grupo obligatorio visible global y alguna variante `Pedible`).
    Los usos de la 023 (`Min(v => v.Precio)`, detalle) se ajustan sin cambiar su salida.
  - `IReadOnlyList<VarianteWhatsApp> PlatilloWhatsApp.VariantesPedibles`.
  - Detalle: botones `agr:{id}` `Agregar` · `Ver platillos` · `Ver categorías` si `SePuedePedir`; si no, cuerpo `Este
    platillo aún no se puede pedir por WhatsApp.` y sólo los 2 botones de la 023.

- [ ] **Paso 1: pruebas rojas:**
  - `024/RF-02: un grupo obligatorio visible del platillo deja SePuedePedir=false`;
    `024/RF-03: un grupo obligatorio visible de una variante la deja Pedible=false y las demás sí`;
    `024/RF-02: un grupo obligatorio inactivo o incompleto, o un grupo opcional, no cuenta`.
  - `024/RF-01: el detalle de un platillo pedible lleva Agregar, Ver platillos y Ver categorías en ese orden`.
  - `024/RF-02: el detalle de un platillo no pedible lleva el texto de no se puede pedir y sin Agregar`.
  - `023/RF-15` y `023/RF-17` existentes siguen en verde (descripción «Desde $…» y precios del detalle).
- [ ] **Paso 2:** filtro `DisplayName~024/` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; suite de Application en verde.
- [ ] **Paso 5: Commit** `feat(024): variantes pedibles y botón Agregar en el detalle`.

### T-05 [RF-10, RF-13, RF-14, RF-18]: Resumen del carrito con precios actuales

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/ResumenCarritoWhatsApp.cs`
- Modificar: `TextosBotWhatsApp.cs` (textos de confirmación, resumen, recordatorio, artículos)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/WhatsApp/ResumenCarritoWhatsAppTests.cs`

**Interfaces:**
- Consume: `VistaMenuWhatsApp` (precio y venta), `IVarianteRepository.ObtenerPorIdAsync`,
  `IVarianteRepository.ListarPorPlatilloAsync`, `IPlatilloRepository.ObtenerPorIdAsync` (nombres y variantes activas
  del catálogo, aunque no estén a la venta).
- Produce `ResumenCarritoWhatsApp` (scoped) con `Task<VistaCarrito> CalcularAsync(CarritoWhatsApp carrito,
  VistaMenuWhatsApp menu, CancellationToken ct)`; `record VistaCarrito(IReadOnlyList<LineaVista> Lineas, int Articulos,
  decimal Total)`; `record LineaVista(string Descripcion, int Cantidad, decimal? Subtotal)` (`null` = ya no
  disponible); `static string TextosBotWhatsApp.Articulos(int)`, `Resumen(VistaCarrito)`, `Confirmacion(int cantidad,
  string platillo, VistaCarrito)`, `Recordatorio(VistaCarrito)`; `string ResumenCarritoWhatsApp.NombreLinea(...)`
  para la confirmación.

- [ ] **Paso 1: pruebas rojas:**
  - `024/RF-13: el resumen lista «2x Pozole (Grande) · $240.00» y «Total: $270.00» con el formato exacto`.
  - `024/RF-14: un precio cambiado se refleja en el subtotal; una variante agotada sale «· ya no disponible» y no suma
    al total ni a los artículos`.
  - `024/RF-10: sin paréntesis si el platillo tiene una sola variante activa; con paréntesis si tiene dos aunque una
    esté agotada`; `024/RF-10: «1 artículo» y «3 artículos»`.
  - `024/RF-18: el recordatorio dice «Tienes 3 artículos en tu carrito ($270.00).»`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5: Commit** `feat(024): resumen del carrito de WhatsApp`.

### T-06 [RF-03, RF-04, RF-05, RF-06, RF-07, RF-08, RF-09, RF-10, RF-11]: Agregar al carrito desde el bot

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotCarritoWhatsApp.cs` (+ registro scoped en
  `apps/api/src/Restaurante.Application/DependencyInjection.cs`)
- Modificar: `TextosBotWhatsApp.cs` (tamaño, cantidad, inválida, topes)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/WhatsApp/BotCarritoWhatsAppTests.cs`

**Interfaces:**
- Consume: T-01..T-05, `IMensajeroWhatsApp`, `IReloj`, `ICarritoWhatsAppRepository`.
- Produce `BotCarritoWhatsApp` con métodos que **no guardan** (lo hace quien llama) y responden por el mensajero:
  - `Task ElegirAgregarAsync(MensajeEntranteWhatsApp m, ConversacionWhatsApp c, Guid platilloId, VistaMenuWhatsApp menu,
    CancellationToken ct)` — 2+ variantes pedibles → lista de tamaños (máximo 10); 1 → pregunta de cantidad y
    `c.EsperarCantidad`; no pedible o no a la venta → `Eso ya no está disponible.` + categorías.
  - `Task ElegirVarianteAsync(m, c, Guid varianteId, menu, ct)` — pregunta de cantidad + espera, o no disponible.
  - `Task AgregarAsync(m, c, Guid varianteId, int cantidad, menu, ct)` — fuera de 1–99 → inválida + botones 1/2/3 y
    sigue esperando; variante no pedible → no disponible + categorías; si no, obtiene o crea el carrito (uno caducado
    se vacía antes), `Agregar(…, m.IdWhatsApp, ahora)`, borra la espera y responde según el resultado (confirmación,
    tope por línea, tope de líneas; `YaAplicado` → confirmación con el carrito actual).
  - `Task CantidadInvalidaAsync(m, ct)`.
  - `Task EnviarCategoriasAsync(…)` reutiliza el armado de la lista de categorías de `BotMenuWhatsApp` (extraer a un
    componente compartido si hace falta, sin cambiar la salida).

- [ ] **Paso 1: pruebas rojas** (dobles: carritos, conversaciones, menú en memoria, mensajero espía, reloj fijo):
  - `024/RF-03: Agregar en un platillo con Regular y Grande responde la lista de tamaños con precio; una variante que
    exige modificadores no aparece`.
  - `024/RF-04: Agregar en un platillo de una sola variante pedible pregunta la cantidad con botones 1, 2, 3 y deja la
    espera`; `024/RF-04: elegir una variante pregunta la cantidad`.
  - `024/RF-05: cant:{id}:2 agrega 2 y responde la confirmación con Agregar más, Ver carrito y Terminar pedido`.
  - `024/RF-06: cantidad 0 o 100 responde «Escribe un número del 1 al 99.» con botones y conserva la espera`.
  - `024/RF-07: agregar dos veces la misma variante deja una sola línea con la suma`.
  - `024/RF-08: con 98 en la línea, agregar 2 responde el tope con «Ya tienes 98» y no cambia el carrito`.
  - `024/RF-09: con 20 líneas (una agotada), una variante nueva responde el tope de líneas`.
  - `024/RF-10: la confirmación dice «4x Pozole (Grande) agregado. Tu carrito: 5 artículos · $520.00»`.
  - `024/RF-11: una variante agotada entre la lista y la cantidad responde «Eso ya no está disponible.» y categorías,
    sin cambiar el carrito`; igual para `agr:` de un platillo que dejó de venderse.
  - `024/RF-17: agregar a un carrito caducado empieza vacío`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; Application en verde.
- [ ] **Paso 5: Commit** `feat(024): agregar platillos al carrito desde el bot`.

### T-07 [RF-12, RF-13, RF-15, RF-16, RF-18, RF-19, RF-20, RF-21]: Comandos del carrito en el bot

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotMenuWhatsApp.cs` (orden de decisión,
  bienvenida con recordatorio, ayuda), `BotCarritoWhatsApp.cs` (`VerCarritoAsync`, `TerminarAsync`,
  `CancelarAsync`, `VaciarPorBajaAsync`), `TextosBotWhatsApp.cs`, `AtenderMensajeWhatsAppCommand.cs` (guardar también
  el carrito)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/WhatsApp/BotMenuWhatsAppTests.cs`,
  `BotCarritoWhatsAppTests.cs`, `AtenderMensajeWhatsAppTests.cs`

**Interfaces:**
- Consume: T-03..T-06.
- Produce: el orden de decisión de las Restricciones globales en `BotMenuWhatsApp.AtenderAsync`; reintento detectado
  con `carrito.UltimoMensajeAplicado == mensaje.IdWhatsApp` (→ `AgregarAsync` devuelve la confirmación sin sumar).

- [ ] **Paso 1: pruebas rojas:**
  - `024/RF-13: «Ver carrito» y «CARRITO» responden el resumen y los botones Agregar más y Terminar pedido`;
    `024/RF-13: «CARRITO» con la conversación caducada y el carrito vigente responde el resumen`.
  - `024/RF-15: «Terminar pedido» con carrito responde el resumen, el aviso de cierre próximo y los botones Agregar
    más y Ver carrito, y conserva el carrito`.
  - `024/RF-16: ver o terminar con carrito vacío o caducado responde «Tu carrito está vacío.» y las categorías`.
  - `024/RF-12: fuera de horario, Agregar, una cantidad escrita, CARRITO y Terminar responden el cerrado, sin cambiar
    el carrito y borrando la espera; CANCELAR sí vacía`.
  - `024/RF-18: la bienvenida con carrito vigente envía la lista y después el recordatorio con Ver carrito y Terminar
    pedido; sin carrito, sólo la lista`.
  - `024/RF-19: CANCELAR vacía el carrito, borra la espera y responde «Listo, vacié tu carrito.» y las categorías,
    también con carrito vacío`.
  - `024/RF-20: BAJA vacía el carrito y responde el texto de la 023`.
  - `024/RF-21: la ayuda lista MENÚ, CARRITO, CANCELAR y BAJA`.
  - `024/RF-05: un «4» con la conversación caducada recibe la bienvenida y no agrega`.
  - `024/RNF-03: atender dos veces el mismo mensaje (cant: y «3» escrito) suma una sola vez y reenvía la confirmación`.
  - `024/RNF-01: el log de atender un mensaje con carrito no contiene el teléfono ni el nombre del platillo`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; Application y WebApi en verde (las pruebas `023/` de ayuda se actualizan al nuevo texto de
  RF-21: es el cambio pedido por la spec).
- [ ] **Paso 5: Commit** `feat(024): ver, terminar y cancelar el carrito en el bot`.

### T-08 [RF-17]: Purga de carritos caducados y flujo por la bandeja

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Carrito/PurgarCarritosWhatsAppCommand.cs`
- Modificar: `apps/api/src/Restaurante.WebApi/Servicios/ProcesadorBandejaWhatsApp.cs` (lanza la purga de carritos en
  el mismo paso que la del buzón, como máximo una vez por minuto)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/WhatsApp/PurgarCarritosWhatsAppTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/ProcesadorBandejaWhatsAppTests.cs`

**Interfaces:**
- Produce `record PurgarCarritosWhatsAppCommand : IRequest<int>` → `BorrarCaducadosAsync(reloj.Ahora -
  CarritoWhatsApp.Vigencia)`.

- [ ] **Paso 1: pruebas rojas:**
  - `024/RF-17: la purga borra los carritos con más de 2 horas sin cambios y conserva los demás`.
  - `024/RF-17: el procesador lanza la purga de carritos junto con la del buzón y no más de una vez por minuto`.
  - `024/RF-10: por la bandeja, Agregar → cant:…:2 deja en el buzón la pregunta de cantidad y la confirmación` (dobles
    de `FabricaApi`).
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; suite no-integración en verde.
- [ ] **Paso 5: Commit** `feat(024): purga de carritos de WhatsApp caducados`.

### T-09 [RF-03, RF-04, RF-07, RF-10, RF-13, RF-15]: Flujo con el sistema real y documentación

**Archivos:**
- Crear: `apps/web/e2e-stack/whatsappCarrito.spec.ts` (reutiliza el arranque, la firma y la lectura del buzón de
  `whatsappMenu.spec.ts`; extrae helpers comunes a un módulo si conviene, sin cambiar esa prueba)
- Modificar: `docs/GLOSSARY.md`, `docs/context/glossary.md`, `docs/context/architecture-map.md`,
  `docs/context/http/whatsapp.http`, `docs/ONBOARDING.md` (lista de specs e2e-stack)

**Interfaces:**
- Consume: el sistema levantado con `WHATSAPP_MODO_PRUEBAS=true`, `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN`
  (si faltan, la prueba falla con un mensaje claro, igual que `whatsappMenu.spec.ts`).

- [ ] **Paso 1: prueba** `test("024/RF-13: el cliente agrega platillos por WhatsApp y ve su carrito")`, con
  `test.setTimeout(90_000)` y sondeo acotado del buzón: menú con un platillo de dos variantes ($95.00/$120.00) y otro
  de una; `Agregar` → lista de tamaños (RF-03) → `Grande` → pregunta de cantidad (RF-04) → «2» escrito →
  confirmación «2x … (Grande) agregado» (RF-10) → `Agregar` del otro y botón `1` → repetir `Grande` con `1` (suma,
  RF-07) → `Ver carrito` muestra «3x … (Grande) · $360.00» y el total (RF-13) → `Terminar pedido` muestra el aviso de
  cierre próximo (RF-15). Ids de filas y botones leídos del buzón, no construidos.
- [ ] **Paso 2:** `npx playwright test -c playwright.stack.config.ts --list` (desde `apps/web`) lista la prueba y `tsc`
  del spec limpio; si el stack se puede levantar, ejecutarla.
- [ ] **Paso 3:** documentación de Art. 5.
- [ ] **Paso 4: Commit** `test(024): carrito por WhatsApp con el sistema real y documentación`.
