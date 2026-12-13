---
feature: 025-us-03-cerrar-el-pedido-por-whatsapp
estado: borrador
---
# Tareas: US-03: cerrar el pedido por WhatsApp

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** desde el carrito de la 024, el cliente toca «Terminar pedido», da su nombre (o usa el recordado), ve el
resumen final con IVA y aviso de privacidad, toca «Confirmar pedido» y recibe su número; el pedido entra confirmado al
tablero y a la impresión con canal `WhatsAppBot`.

**Arquitectura:**
- Domain (`WhatsApp/`): `CarritoWhatsApp` gana el estado del cierre (`PasoCierre`, `NombreCliente`, `VersionResumen`,
  `PrecioMostrado` por línea).
- Application: `AvisosPedidoConfirmado` (extraído de la confirmación web); `AtencionWhatsApp` (cerrado y margen de 30
  min, compartido por el bot y el comando); `ResumenFinalWhatsApp` (precios con `ConstructorMenuOfrecido` +
  `ValidadorPedido`, textos del resumen final, ticket y cambios); `CerrarPedidoWhatsAppCommand` (registro);
  `BotCierreWhatsApp` (conversación del cierre); `BotMenuWhatsApp` con el nuevo orden de decisión.
- Infrastructure: columnas del cierre, migración `WhatsAppCierre`, dos consultas nuevas de `IPedidoRepository`.
- Sin cambios en tablero, impresión, aviso de lista, bandeja ni buzón.

**Stack:** .NET 10, MediatR, EF Core + Npgsql (`xmin`), xUnit, Testcontainers; Playwright (e2e-stack). Sin paquetes
nuevos.

**Spec:** `specs/025-us-03-cerrar-el-pedido-por-whatsapp/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Código de referencia: `RegistrarPedidoWebHandler` (margen, aviso, transacción, clave,
`PedidoDuplicadoException`, consentimiento, baja), `ConfirmarPedidoWebHandler` (avisos tras confirmar),
`BotMenuWhatsApp`, `BotCarritoWhatsApp`, `ResumenCarritoWhatsApp`, `TextosBotWhatsApp`, `InterpreteMensajeCliente`,
`PaginadorListasWhatsApp`, `AtenderMensajeWhatsAppHandler`, `GeneradorTicket` (regla del nombre de variante),
`FormatoMonto`, `NombreCliente`, dobles `PedidosEnMemoria`, `CarritosWhatsAppEnMemoria`, `MensajeroWhatsAppEspia`,
`NotificadorTableroEspia`, `NotificadorImpresionEspia`, `apps/web/e2e-stack/whatsappCarrito.spec.ts` y
`whatsappComun.ts`.

## Restricciones globales

- **Nombres de las pruebas:** `025/RF-NN: …` (o `025/RNF-NN: …`) en xUnit (`DisplayName`) y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`. Migración: `dotnet tool run dotnet-ef -- migrations add
  WhatsAppCierre --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure
  --output-dir Persistencia/Migraciones` (desde `apps/api`). Un hook bloquea combinar `cd` con escrituras y escribir
  archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Ids nuevos:** `usar-nombre` (botón «Usar {nombre}») y `confirmar:{carritoId:N}:{version}` (versión entera ≥ 1).
  «Agregar más» del resumen final = `volver:cats` (023).
- **Botones** (títulos exactos): petición del nombre `Usar {nombre}` (recortado con `TextoWhatsApp.Recortar(…,
  TextoWhatsApp.LimiteTituloBoton)`); resumen final `Confirmar pedido` · `Agregar más`.
- **Textos exactos** (en `TextosBotWhatsApp`; montos con `FormatoMonto.Formatear`):
  - Petición: `Para identificar tu pedido al recogerlo, por favor escribe tu nombre.`; si se quitaron líneas, el cuerpo
    es `Quitamos de tu carrito lo que ya no está disponible: {platillos}.` + `\n\n` + la petición (`{platillos}` unidos
    con `, `). Con nombre recordado el cuerpo va en un mensaje de botones con `Usar {nombre}`; si no, en un texto.
  - Nombre inválido: `Escribe tu nombre con letras, de 3 a 80 caracteres.` (mismo formato que la petición: botones si
    hay nombre recordado).
  - Resumen final (texto, líneas separadas por `\n`, sin líneas en blanco): `🧾 Tu pedido en {sucursal}:`, una línea
    `{cantidad}x {platillo} · {subtotal}` por línea, `Total: {total}`, `IVA incluido: {iva}`, `Pago al recoger en
    caja.`, `A nombre de: {nombre}`, `Al confirmar aceptas nuestro Aviso de Privacidad: {enlace}`; luego un mensaje de
    botones con cuerpo `¿Qué quieres hacer?` y `Confirmar pedido` · `Agregar más`.
  - Ticket (texto, `\n`): `✅ Pedido #{número} confirmado`, `A nombre de: {nombre}`, las líneas del pedido `{cantidad}x
    {platillo} · {subtotal}`, `Total: {total}`, `IVA incluido: {iva}`, `Pago al recoger en caja.`, `Te avisaremos por
    aquí cuando esté listo para recoger.`
  - No vigente (texto): `Ese resumen ya no está vigente.`, luego lo mismo que CARRITO en la 024.
  - Cambios (texto): `Tu pedido cambió:` + una línea por cambio `{platillo}: ya no está disponible, lo quitamos.` o
    `{platillo}: ahora {precio nuevo} (antes {precio anterior}).` (precios unitarios); luego el nuevo resumen final;
    si el carrito quedó vacío, al texto se agrega `\n\nTu carrito quedó vacío.` y después va la lista de categorías.
  - Sin aviso: `Por ahora no podemos recibir pedidos por WhatsApp. Escríbenos más tarde.`
  - Límite: `Ya hiciste varios pedidos en la última hora. Si necesitas algo más, llama a la sucursal.`
  - Cerrado: el de la 023 (`{estado.Mensaje ?? CalculadoraEstadoAtencion.MensajeSinApertura}.`).
  - Se elimina `TextosBotWhatsApp.CierreProximo`.
- **Nombre de línea:** resumen final y cambios con `ResumenCarritoWhatsApp.NombreLineaAsync` (regla de la 024); una
  línea cuyo nombre es `null` (catálogo borrado) no se lista. Ticket con la copia del pedido: `NombrePlatillo` + `
  ({NombreVariante})` salvo que la variante esté vacía o sea `Variante.NombreRegular` (regla de `GeneradorTicket`).
- **IVA:** `FormatoMonto.IvaIncluido(total)`.
- **Precios y disponibilidad:** siempre con `ConstructorMenuOfrecido.ConstruirAsync` + `ValidadorPedido.Validar`
  (`LineaSolicitada(varianteId, [], cantidad, precioVisto)`); una línea es «no disponible» si su cambio es `quitada`.
- **Límite por hora:** se cuentan pedidos `WhatsAppBot` del teléfono en la sucursal con `CreadoEn > ahora - 1 h`; con
  3 o más → `Limite`.
- **Nombre recordado:** `carrito.NombreCliente`, o si es `null` el `NombreCliente` del pedido más reciente
  (`CreadoEn` desc) del teléfono en el restaurante, de cualquier sucursal y canal, en `Confirmada`, `EnPreparacion`,
  `ListaParaEntrega` o `Entregada`.
- **Orden de decisión del bot:** el del diseño (12 pasos). Sólo un mensaje de tipo texto se toma como nombre. Toda
  acción salvo los pasos 7 y 11 y las acciones de cierre llama `carrito.DejarDeEsperarNombre()`; la respuesta de
  cerrado (paso 5) no cambia el cierre.
- **Registros (Art. 1.5):** nunca el teléfono, el nombre, el texto de los mensajes ni el contenido del pedido; sólo ids.
- **Art. 5:** glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`: «cierre por WhatsApp», «resumen final»),
  `docs/context/architecture-map.md`, `docs/context/http/whatsapp.http` (terminar, nombre y confirmar) y
  `docs/ONBOARDING.md` (lista de specs e2e-stack) en T-11.

## Foco de revisión

1. **Contexto compartido:** `EnTransaccionAsync` desengancha todo lo pendiente del `DbContext`, que el bot comparte
   (conversación nueva, espera borrada). El comando confirma lo pendiente con `pedidos.GuardarCambiosAsync` antes de la
   transacción; si no, un «Confirmar» con la conversación caducada pierde la conversación nueva (paso en T-06,
   verificación en T-11 con el stack real).
2. **Resumen largo:** 20 líneas con nombres largos superan los 1024 caracteres de un cuerpo de botones; por eso el
   resumen va en un mensaje de texto y los botones aparte (prueba en T-05).
3. **Botón de un resumen anterior:** tras «Agregar más» y un nuevo resumen, el «Confirmar» del primero (versión 1) no
   registra nada y responde no vigente (prueba en T-06).
4. **Nombre con mayúsculas de comando:** «Menú», «Carrito» o «Hola» mientras se espera el nombre no se guardan como
   nombre; «Ana María O’Neil» sí (prueba en T-09).
5. **Reintento tras registrar:** el procesador reintenta el mismo «Confirmar» después de un fallo al enviar el ticket:
   se reenvía el ticket y hay un solo pedido (prueba en T-10).

---

### T-01 [RF-01, RF-02, RF-03, RF-05, RF-12, RF-13]: Cierre en el carrito (dominio)

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/WhatsApp/PasoCierreWhatsApp.cs`
- Modificar: `apps/api/src/Restaurante.Domain/WhatsApp/CarritoWhatsApp.cs`, `LineaCarritoWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/CarritoWhatsAppCierreTests.cs`

**Interfaces:**
- Produce:
  - `enum PasoCierreWhatsApp { Ninguno = 0, EsperandoNombre = 1, ResumenMostrado = 2 }`.
  - `CarritoWhatsApp`: `PasoCierreWhatsApp PasoCierre`, `string? NombreCliente`, `int VersionResumen` (0 al crear),
    `void EsperarNombre()` (→ `EsperandoNombre`), `void DejarDeEsperarNombre()` (sólo `EsperandoNombre` → `Ninguno`),
    `void MostrarResumen(string nombre, IReadOnlyDictionary<Guid, decimal> precios)` (guarda el nombre, fija
    `PrecioMostrado` de cada línea con `precios[varianteId]` o `null`, `VersionResumen++`, → `ResumenMostrado`),
    `void ReiniciarCierre()` (→ `Ninguno`, borra los `PrecioMostrado`, conserva `NombreCliente` y `VersionResumen`),
    `void Quitar(Guid varianteId)` (quita la línea y reordena `Orden` 0..n-1; no cambia `UltimoCambio`).
  - `LineaCarritoWhatsApp.PrecioMostrado` (`decimal?`).
  - `Agregar` (cuando cambia el carrito, no en `YaAplicado` ni en los topes) y `Vaciar` llaman `ReiniciarCierre()`.

- [ ] **Paso 1: pruebas rojas:**
  - `025/RF-01: EsperarNombre pasa a EsperandoNombre y DejarDeEsperarNombre vuelve a Ninguno; desde ResumenMostrado
    DejarDeEsperarNombre no cambia nada`.
  - `025/RF-05: MostrarResumen guarda el nombre, el precio mostrado de cada línea, pasa a ResumenMostrado e incrementa
    VersionResumen (1, luego 2)`.
  - `025/RF-12: agregar o vaciar desde ResumenMostrado deja Ninguno, borra los precios mostrados y conserva
    NombreCliente`; `025/RF-12: un Agregar YaAplicado o que excede un tope no reinicia el cierre`.
  - `025/RF-02: ReiniciarCierre conserva NombreCliente y VersionResumen`.
  - `025/RF-13: Quitar elimina la línea de la variante, reordena las demás y no cambia UltimoCambio`.
  - `025/RF-03: un carrito nuevo empieza en Ninguno, sin nombre y con VersionResumen 0`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~025/"` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** mismas pruebas → PASS; Domain completo en verde (las `024/` del carrito siguen igual).
- [ ] **Paso 5: Commit** `feat(025): estado del cierre en el carrito de WhatsApp`.

### T-02 [RF-02, RF-16, RF-19]: Persistencia del cierre y consultas de pedidos

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Infrastructure/Persistencia/CarritoWhatsAppConfiguration.cs`,
  `LineaCarritoWhatsAppConfiguration.cs`, `PedidoConfiguration.cs` (índices), `PedidoRepository.cs`; migración
  `WhatsAppCierre` en `Persistencia/Migraciones/`
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/IPedidoRepository.cs`; dobles
  `apps/api/tests/Restaurante.Application.Tests/Dobles/PedidosEnMemoria.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/PedidosEnMemoria.cs`
- Prueba: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/CarritoWhatsAppCierrePersistenciaTests.cs`,
  `apps/api/tests/Restaurante.Infrastructure.Tests/Pedidos/PedidoConsultasCierreTests.cs`

**Interfaces:**
- Produce en `IPedidoRepository`:
  - `Task<string?> ObtenerUltimoNombreAsync(Guid restauranteId, string telefono, CancellationToken ct)` — ignora el
    filtro de sucursal (`IgnoreQueryFilters` + `RestauranteId == restauranteId` explícito), estados de las
    Restricciones globales, `CreadoEn` desc.
  - `Task<int> ContarDeCanalDesdeAsync(string telefono, CanalPedido canal, DateTimeOffset desde, CancellationToken ct)`
    — sucursal del contexto, `CreadoEn > desde`, cualquier estado.
- Columnas del diseño («Datos»): `paso_cierre smallint not null default 0`, `nombre_cliente varchar(80) null`,
  `version_resumen integer not null default 0`, `precio_mostrado numeric(10,2) null`; índices
  `(sucursal_id, telefono_cliente, canal, creado_en)` y `(restaurante_id, telefono_cliente, creado_en)`.

- [ ] **Paso 1: pruebas rojas (integración):**
  - `025/RF-02: guardar y releer conserva PasoCierre, NombreCliente, VersionResumen y PrecioMostrado`.
  - `025/RF-02: ObtenerUltimoNombreAsync devuelve el nombre del pedido confirmado más reciente de otra sucursal del
    mismo restaurante`; `025/RF-02: ignora pedidos pendientes, expirados y cancelados y los de otro restaurante`;
    `025/RF-02: sin pedidos devuelve null`.
  - `025/RF-16: ContarDeCanalDesdeAsync cuenta los WhatsAppBot de la sucursal posteriores al límite en cualquier
    estado, y no los Web, los de otra sucursal ni el creado justo en el límite`.
  - `025/RF-19: dos transacciones concurrentes, una Web y una WhatsAppBot, en la misma sucursal y día obtienen números
    distintos y consecutivos`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~025/"` → FAIL.
- [ ] **Paso 3:** implementar configuraciones, consultas, migración (revisar que sólo agrega las 4 columnas y los 2
  índices) y dobles (mismas reglas que el repositorio real).
- [ ] **Paso 4:** mismas pruebas → PASS; suite no-integración en verde.
- [ ] **Paso 5: Commit** `feat(025): persistencia del cierre y consultas de pedidos por teléfono`.

### T-03 [RF-09, RF-18]: Avisos compartidos tras confirmar un pedido

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Pedidos/AvisosPedidoConfirmado.cs` (+ registro scoped en
  `apps/api/src/Restaurante.Application/DependencyInjection.cs`)
- Modificar: `apps/api/src/Restaurante.Application/Features/Pedidos/ConfirmarPedidoWeb/ConfirmarPedidoWebHandler.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/AvisosPedidoConfirmadoTests.cs`

**Interfaces:**
- Produce `AvisosPedidoConfirmado(INotificadorTablero, INotificadorImpresion, ILogger<AvisosPedidoConfirmado>)` con
  `Task AvisarAsync(Pedido pedido, bool hayTrabajos)`: `PedidoCambioAsync(…, TipoCambioTablero.Nuevo,
  CancellationToken.None)` y, si `hayTrabajos`, `NuevoPedidoGuardadoAsync(…, CancellationToken.None)`; cada fallo se
  registra con `LogWarning` y sólo el id del pedido, y nunca se propaga. `ConfirmarPedidoWebHandler` lo usa en lugar
  de sus métodos privados (mismos mensajes de log).

- [ ] **Paso 1: pruebas rojas:**
  - `025/RF-18: AvisarAsync avisa Nuevo al tablero con el restaurante, la sucursal y el pedido`.
  - `025/RF-09: con trabajos avisa a impresión y sin trabajos no`.
  - `025/RF-09: un fallo del tablero no impide el aviso a impresión ni lanza; un fallo de impresión no lanza`.
- [ ] **Paso 2:** filtro `DisplayName~025/` en Application → FAIL.
- [ ] **Paso 3:** implementar y cambiar la confirmación web.
- [ ] **Paso 4:** PASS; `ConfirmarPedidoWebNotificacionTests` y el resto de Application siguen en verde.
- [ ] **Paso 5: Commit** `refactor(025): avisos tras confirmar un pedido compartidos`.

### T-04 [RF-02, RF-07, RF-10, RF-11]: Ids del cierre en el intérprete

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Mensajes/PaginadorListasWhatsApp.cs`
  (`SeleccionLista`, `TryLeerId`)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/PaginadorListasWhatsAppTests.cs`,
  `InterpreteMensajeClienteTests.cs`

**Interfaces:**
- Produce: `SeleccionLista.UsarNombre`, `SeleccionLista.Confirmar(Guid CarritoId, int Version)`;
  `PaginadorListasWhatsApp.IdUsarNombre = "usar-nombre"`, `static string IdConfirmar(Guid carritoId, int version)` →
  `confirmar:{carritoId:N}:{version}`.

- [ ] **Paso 1: pruebas rojas:**
  - `025/RF-02: el id usar-nombre se lee como UsarNombre`.
  - `025/RF-07: IdConfirmar(id, 3) produce confirmar:{N}:3 y se lee como Confirmar(id, 3)`.
  - `025/RF-11: confirmar:{N}:0, confirmar:{N}:-1, confirmar:{N}:x, confirmar:{N}, confirmar:xyz:1 y
    confirmar:{N}:1:2 no se reconocen` (y una respuesta interactiva con esos ids da `NoReconocido` en el intérprete).
  - `025/RF-10: el mismo id leído dos veces da el mismo valor` (sin estado).
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; las pruebas `023/` y `024/` del intérprete siguen en verde.
- [ ] **Paso 5: Commit** `feat(025): ids usar-nombre y confirmar en el intérprete`.

### T-05 [RF-05, RF-06, RF-08, RF-13]: Resumen final, ticket y textos del cierre

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/ResumenFinalWhatsApp.cs` (+ registro scoped)
- Modificar: `TextosBotWhatsApp.cs` (textos de las Restricciones globales; se elimina `CierreProximo` en T-09)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/ResumenFinalWhatsAppTests.cs`

**Interfaces:**
- Consume: `ConstructorMenuOfrecido`, `ValidadorPedido`, `ResumenCarritoWhatsApp.NombreLineaAsync`.
- Produce:
  - `ResumenFinalWhatsApp(ConstructorMenuOfrecido, ResumenCarritoWhatsApp)` con `Task<CierreCalculado>
    CalcularAsync(CarritoWhatsApp carrito, CancellationToken ct)`; `record CierreCalculado(VistaCarrito Vista,
    IReadOnlyList<Guid> NoDisponibles, IReadOnlyDictionary<Guid, decimal> Precios)` — `Vista` sólo con las líneas a la
    venta (subtotal = precio actual × cantidad, `Total` y `Articulos` de ellas), `NoDisponibles` = variantes con
    cambio `quitada`, `Precios` = precio unitario actual por variante a la venta.
  - `static string TextosBotWhatsApp.ResumenFinal(string sucursal, VistaCarrito vista, string nombre, string
    urlAviso)`, `Ticket(Pedido pedido)`, `LineaPedido(LineaPedido linea)` (regla de `GeneradorTicket`),
    `Quitamos(IReadOnlyList<string> platillos)`, `CambioQuitado(string platillo)`, `CambioPrecio(string platillo,
    decimal nuevo, decimal anterior)`, `TuPedidoCambio(IReadOnlyList<string> lineas, bool vacio)`; constantes
    `PeticionNombre`, `NombreInvalido`, `BotonConfirmar = "Confirmar pedido"`, `NoVigente`, `SinAviso`, `Limite`,
    `CarritoQuedoVacio`; `static string BotonUsarNombre(string nombre)` (recortado a 20).

- [ ] **Paso 1: pruebas rojas** (catálogo en memoria con Pozole Regular $95.00 / Grande $120.00 y Agua $30.00):
  - `025/RF-05: el resumen final es exactamente «🧾 Tu pedido en Centro:\n2x Pozole (Grande) · $240.00\n1x Agua ·
    $30.00\nTotal: $270.00\nIVA incluido: $37.24\nPago al recoger en caja.\nA nombre de: Ana\nAl confirmar aceptas
    nuestro Aviso de Privacidad: https://x/r/resto-a/aviso-de-privacidad»`.
  - `025/RF-06: CalcularAsync usa el precio actual del menú ofrecido y deja fuera del total la línea agotada, que sale en
    NoDisponibles`; `025/RF-06: el IVA de $100.00 es $13.79`.
  - `025/RF-08: el ticket de un pedido con número 7 es exactamente «✅ Pedido #7 confirmado\nA nombre de: Ana\n…\nTe
    avisaremos por aquí cuando esté listo para recoger.»` y una línea con variante `Regular` sale sin paréntesis.
  - `025/RF-13: los textos de cambio dicen «Pozole (Grande): ya no está disponible, lo quitamos.» y «Agua: ahora $35.00
    (antes $30.00).»`; `TuPedidoCambio(…, vacio: true)` termina en `\n\nTu carrito quedó vacío.`.
  - `025/RF-02: BotonUsarNombre con un nombre de 30 caracteres no pasa de 20`.
  - `025/RF-05: un resumen de 20 líneas de 60 caracteres se arma completo (más de 1024 caracteres)`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5: Commit** `feat(025): resumen final y ticket del pedido por WhatsApp`.

### T-06 [RF-06, RF-07, RF-10, RF-11, RF-13, RF-14, RF-15, RF-16, RF-19]: Comando que registra el pedido

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Features/WhatsApp/Cierre/`: `CerrarPedidoWhatsAppCommand.cs`
  (comando, `ResultadoCierreWhatsApp`, handler); en `Features/WhatsApp/Bot/`: `AtencionWhatsApp.cs` (+ registros
  scoped)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/CerrarPedidoWhatsAppTests.cs`,
  `AtencionWhatsAppTests.cs`

**Interfaces:**
- Consume: T-01..T-03, `IContextoSucursal`, `ISucursalRepository`, `ICierreTemporalRepository`,
  `IProveedorAvisoPrivacidad`, `ConstructorMenuOfrecido`, `IPedidoRepository`, `IConsentimientoRepository`,
  `CreadorTrabajosImpresion`, `IBajaAvisosRepository`, `ICarritoWhatsAppRepository`, `IReloj`.
- Produce:
  - `AtencionWhatsApp(ISucursalRepository, ICierreTemporalRepository)`: `Task<string?> MensajeCerradoAsync(Sucursal,
    DateTimeOffset ahora, CancellationToken)` (texto de la 023 o `null` si está abierta; es el cálculo que hoy hace
    `BotMenuWhatsApp.MensajeDeCierreAsync`) y `Task<bool> AceptaPedidosAsync(Sucursal, DateTimeOffset ahora,
    CancellationToken)` (`CalculadoraEstadoAtencion.AceptaPedidos` con los cierres desde `ahora - MargenCierre.Margen`).
  - `record CerrarPedidoWhatsAppCommand(string Telefono, Guid CarritoId, int Version, string SlugRestaurante) :
    IRequest<ResultadoCierreWhatsApp>`.
  - `abstract record ResultadoCierreWhatsApp` con `Registrado(Pedido Pedido)`, `YaRegistrado(Pedido Pedido)`,
    `NoVigente`, `Cerrado(string Mensaje)`, `SinAviso`, `Limite`, `Cambios(IReadOnlyList<CambioCierre> Lista)`;
    `record CambioCierre(Guid VarianteId, bool Quitada, decimal? PrecioAnterior, decimal? PrecioNuevo)`.
  - Handler: el orden 1–8 del diseño. Cerrado: si `!AceptaPedidosAsync` → `Cerrado(MensajeCerradoAsync ?? texto de
    la 023 sin apertura)`. Paso 6: `Cambios` quita del carrito las líneas `quitada` y, si queda vacío, llama
    `ReiniciarCierre()`; no guarda (lo hace `AtenderMensajeWhatsAppHandler`). Paso 7: antes de
    `EnTransaccionAsync`, `pedidos.GuardarCambiosAsync(ct)` (Foco 1); dentro, todo se crea en cada intento:
    `SiguienteNumeroAsync`, `Pedido.Crear(…, CanalPedido.WhatsAppBot, carrito.NombreCliente!, telefono,
    validacion.Lineas, carritoId, ahora)`, `Confirmar()`, `pedidos.Agregar`, `Consentimiento.Crear(…, aviso.Version!,
    CanalPedido.WhatsAppBot, ahora)`, `CreadorTrabajosImpresion.AgregarAsync`, `bajas.QuitarAsync`,
    `carritos.Quitar(carrito)`, `pedidos.GuardarCambiosAsync`. Tras el commit, `AvisosPedidoConfirmado.AvisarAsync`.
    Log: sólo el id del pedido.

- [ ] **Paso 1: pruebas rojas** (dobles en memoria; reloj fijo; carrito en `ResumenMostrado`, versión 1):
  - `025/RF-07: Confirmar registra un pedido Confirmada, canal WhatsAppBot, con el nombre, el teléfono, las líneas y la
    clave carritoId; crea el consentimiento WhatsAppBot con la versión del aviso, los trabajos de impresión, quita la
    baja y borra el carrito`.
  - `025/RF-06: el total del pedido es el del servidor`; `025/RF-19: dos pedidos seguidos toman números consecutivos de
    la secuencia de la sucursal`.
  - `025/RF-10: con un pedido ya registrado con esa clave devuelve YaRegistrado sin crear otro`;
    `025/RF-10: PedidoDuplicadoException en el guardado se trata como YaRegistrado`.
  - `025/RF-11: sin carrito, caducado, de otro id, en EsperandoNombre o con versión 1 cuando el carrito va en la 2
    devuelve NoVigente y no registra nada`.
  - `025/RF-14: cerrada hace 31 min devuelve Cerrado y conserva el carrito; cerrada hace 29 min registra`.
  - `025/RF-15: sin aviso de privacidad devuelve SinAviso y conserva el carrito`.
  - `025/RF-16: con 3 pedidos WhatsAppBot del teléfono en la última hora devuelve Limite; con 2, o con el tercero de
    hace 61 min, registra`.
  - `025/RF-13: un precio distinto al mostrado devuelve Cambios con anterior y nuevo, no registra y conserva la línea`;
    `025/RF-13: una línea agotada devuelve Cambios Quitada y la quita del carrito; si era la única, el carrito queda
    vacío en Ninguno`.
  - `025/RF-09: el tablero recibe Nuevo tras registrar, y un fallo del notificador no cambia el resultado Registrado`.
  - `025/RNF-01: el log del registro no contiene el teléfono, el nombre ni el platillo`.
  - `025/RF-14: AceptaPedidosAsync y MensajeCerradoAsync dan el margen de 30 min y el texto de la 023`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; Application en verde.
- [ ] **Paso 5: Commit** `feat(025): registrar el pedido confirmado por WhatsApp`.

### T-07 [RF-01, RF-02, RF-03, RF-05, RF-15]: Pedir el nombre y mostrar el resumen final

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotCierreWhatsApp.cs` (+ registro scoped)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/BotCierreWhatsAppTests.cs`

**Interfaces:**
- Consume: T-01, T-02, T-05; `ICarritoWhatsAppRepository`, `IPedidoRepository.ObtenerUltimoNombreAsync`,
  `IProveedorAvisoPrivacidad`, `BotCarritoWhatsApp.EnviarCategoriasAsync`, `IMensajeroWhatsApp`, `IReloj`,
  `OpcionesWhatsApp` (URL del aviso como en la bienvenida).
- Produce `BotCierreWhatsApp` (no guarda; responde por el mensajero). Todos reciben `(MensajeEntranteWhatsApp mensaje,
  Restaurante restaurante, Sucursal sucursal, VistaMenuWhatsApp menu, CancellationToken ct)` más lo indicado:
  - `IniciarAsync(…)`: sin aviso → `SinAviso` (RF-15); carrito inexistente, caducado o sin línea a la venta →
    `Tu carrito está vacío.` + categorías (sin cambiar el carrito); si no, `Quitar` las `NoDisponibles`,
    `EsperarNombre()` y envía la petición (con «Quitamos…» y con `Usar {nombre}` según las Restricciones globales).
  - `RecibirNombreAsync(…, string texto)`: `NombreCliente.Errores(texto)` vacío → `MostrarResumenAsync` con
    `NombreCliente.Normalizar(texto)`; si no, el texto de nombre inválido (sigue esperando).
  - `UsarNombreAsync(…)`: en `EsperandoNombre` con nombre recordado → `MostrarResumenAsync` con ese nombre; en otro
    caso se comporta como `IniciarAsync`.
  - Privado `MostrarResumenAsync(nombre)`: recalcula (`ResumenFinalWhatsApp.CalcularAsync`); quita las nuevas no
    disponibles (texto «Quitamos…» antes del resumen); si no queda línea → vacío + categorías y `ReiniciarCierre()`;
    si no, `MostrarResumen(nombre, precios)` y envía el resumen final + botones `IdConfirmar(carrito.Id,
    carrito.VersionResumen)` · `volver:cats`.

- [ ] **Paso 1: pruebas rojas:**
  - `025/RF-01: Terminar con carrito pide el nombre en un texto y deja EsperandoNombre`;
    `025/RF-01: con una línea agotada la quita y antepone «Quitamos de tu carrito lo que ya no está disponible: Agua.»`;
    `025/RF-01: con todas las líneas agotadas responde carrito vacío y categorías sin cambiar el carrito`.
  - `025/RF-02: con un pedido confirmado anterior del teléfono la petición lleva el botón «Usar Ana López»`;
    `025/RF-02: el nombre escrito en este carrito tiene prioridad sobre el del pedido anterior`;
    `025/RF-02: usar-nombre muestra el resumen final con el nombre completo aunque el botón lo recortó`.
  - `025/RF-03: «  Ana María O’Neil  » guarda «Ana María O’Neil» y muestra el resumen`; `025/RF-03: «A1», «Jo» y
    un texto de 81 letras responden «Escribe tu nombre con letras, de 3 a 80 caracteres.» y siguen esperando`.
  - `025/RF-05: el resumen final lleva los botones Confirmar pedido (confirmar:{carritoId}:1) y Agregar más
    (volver:cats), y un segundo resumen usa la versión 2`.
  - `025/RF-15: sin aviso de privacidad, Terminar responde «Por ahora no podemos recibir pedidos por WhatsApp.
    Escríbenos más tarde.» y no cambia el carrito`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5: Commit** `feat(025): pedir el nombre y mostrar el resumen final por WhatsApp`.

### T-08 [RF-08, RF-10, RF-11, RF-13, RF-14, RF-16]: Confirmar desde el bot

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotCierreWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/BotCierreWhatsAppTests.cs`

**Interfaces:**
- Consume: T-06 (vía `ISender`), T-05, `BotCarritoWhatsApp.VerCarritoAsync`.
- Produce `ConfirmarAsync(…, Guid carritoId, int version)` que traduce el resultado:
  - `Registrado` / `YaRegistrado` → ticket (`TextosBotWhatsApp.Ticket(pedido)`).
  - `NoVigente` → `Ese resumen ya no está vigente.` + `VerCarritoAsync`.
  - `Cambios` → `Tu pedido cambió:` con los cambios (nombres con `NombreLineaAsync`); con líneas, el nuevo resumen
    final (`MostrarResumenAsync` con `carrito.NombreCliente`); vacío → `\n\nTu carrito quedó vacío.` + categorías.
  - `Cerrado(m)` → `m`; `SinAviso` y `Limite` → sus textos.

- [ ] **Paso 1: pruebas rojas** (doble de `ISender` que devuelve cada resultado):
  - `025/RF-08: Registrado responde el ticket exacto con el número del pedido`.
  - `025/RF-10: YaRegistrado responde el mismo ticket`.
  - `025/RF-11: NoVigente responde «Ese resumen ya no está vigente.» y el resumen del carrito de la 024; con carrito
    vacío, «Tu carrito está vacío.» y categorías`.
  - `025/RF-13: Cambios con un precio responde «Tu pedido cambió:» y un nuevo resumen con versión siguiente; Cambios
    que vacían el carrito responden «Tu carrito quedó vacío.» y categorías`.
  - `025/RF-14: Cerrado responde el mensaje de cerrado`; `025/RF-16: Limite responde «Ya hiciste varios pedidos en la
    última hora. Si necesitas algo más, llama a la sucursal.»`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5: Commit** `feat(025): confirmar el pedido desde el bot de WhatsApp`.

### T-09 [RF-01, RF-03, RF-04, RF-12, RF-14, RF-17]: Orden de decisión del bot con el cierre

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/BotMenuWhatsApp.cs` (usa
  `AtencionWhatsApp` y `BotCierreWhatsApp`), `BotCarritoWhatsApp.cs` (se elimina `TerminarAsync`),
  `TextosBotWhatsApp.cs` (se elimina `CierreProximo`)
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/WhatsApp/BotMenuWhatsAppTests.cs`,
  `BotCarritoWhatsAppTests.cs`

**Interfaces:**
- Consume: T-04, T-06 (`AtencionWhatsApp`), T-07, T-08.
- Produce el orden de 12 pasos del diseño en `BotMenuWhatsApp.AtenderAsync`. Acciones de cierre = TERMINAR escrito,
  `terminar`, `usar-nombre`, `confirmar:` y el texto tomado como nombre (conversación vigente, carrito vigente en
  `EsperandoNombre`, mensaje de tipo texto, intención `NoReconocido` o `Cantidad`). Fuera de horario: las acciones de
  cierre siguen si `AceptaPedidosAsync`; si no, el cerrado (sin cambiar el carrito); el resto como en la 024.

- [ ] **Paso 1: pruebas rojas:**
  - `025/RF-01: «Terminar pedido» y TERMINAR piden el nombre` (la prueba `024/RF-15` se actualiza: el aviso de cierre
    próximo es lo que la spec reemplaza).
  - `025/RF-03: con la conversación vigente y esperando nombre, «Ana» muestra el resumen final`;
    `025/RF-03: con la conversación caducada, «Ana» recibe la bienvenida y el carrito deja de esperar`.
  - `025/RF-04: esperando nombre, «hola» repite la petición; «Menú», «Carrito», una categoría y «Ver carrito» se
    atienden como en la 024 y dejan Ninguno`; `025/RF-04: un botón con id malformado recibe la ayuda y no se toma como
    nombre`.
  - `025/RF-12: «Agregar más» del resumen final muestra las categorías y deja el cierre en Ninguno; después «Terminar
    pedido» pide el nombre otra vez`; `025/RF-12: ver una categoría desde ResumenMostrado conserva el resumen vigente`.
  - `025/RF-14: cerrada hace 20 min, Terminar, el nombre y Confirmar funcionan; cerrada hace 40 min responden el
    cerrado y el carrito conserva su paso`; `025/RF-14: fuera de horario, CARRITO sigue respondiendo el cerrado`.
  - `025/RF-17: con la sucursal inactiva, Confirmar responde el texto de inactiva y no registra`.
  - `025/RNF-01: el log de atender el nombre y la confirmación no contiene el teléfono, el nombre ni el platillo`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; Application y WebApi en verde.
- [ ] **Paso 5: Commit** `feat(025): cierre del pedido en el orden de decisión del bot`.

### T-10 [RF-07, RF-09, RF-10, RF-18, RF-20]: Flujo completo por la bandeja

**Archivos:**
- Crear: `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/CierreWhatsAppTests.cs`
- Modificar (si hace falta para los dobles): `apps/api/tests/Restaurante.WebApi.Tests/Infraestructura/FabricaApi.cs`,
  `PedidosEnMemoria.cs`, `ImpresionEnMemoria.cs`

**Interfaces:**
- Consume: todo lo anterior por `ProcesadorBandejaWhatsApp` y `FabricaApi` (igual que `AtenderMensajeWhatsAppTests`).

- [ ] **Paso 1: pruebas rojas:**
  - `025/RF-07: por la bandeja, agregar → terminar → «Ana López» → confirmar deja en el buzón la petición, el resumen
    final y el ticket con el número 1, y un pedido Confirmada WhatsAppBot con su consentimiento`.
  - `025/RF-18: el pedido aparece en el tablero de Caja (GET del tablero) con canal WhatsAppBot y crea sus trabajos de
    impresión`.
  - `025/RF-09: el notificador del tablero recibe Nuevo para el pedido`.
  - `025/RF-10: el mismo «Confirmar» procesado dos veces (reintento tras un fallo del envío del ticket) deja un solo
    pedido y reenvía el ticket`.
  - `025/RF-20: marcar lista el pedido de WhatsApp desde Caja envía el aviso de la 020 al teléfono del cliente`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~025/"` → FAIL (o pasa
  si el comportamiento ya existe: entonces se verifica que cada aserción comprueba lo pedido).
- [ ] **Paso 3:** ajustar dobles o código si alguna falla.
- [ ] **Paso 4:** PASS; suite no-integración en verde.
- [ ] **Paso 5: Commit** `test(025): cierre del pedido por WhatsApp por la bandeja`.

### T-11 [RF-05, RF-07, RF-08, RF-18]: Flujo con el sistema real y documentación

**Archivos:**
- Crear: `apps/web/e2e-stack/whatsappCierre.spec.ts` (reutiliza `whatsappComun.ts`)
- Modificar: `docs/GLOSSARY.md`, `docs/context/glossary.md`, `docs/context/architecture-map.md`,
  `docs/context/http/whatsapp.http`, `docs/ONBOARDING.md`

**Interfaces:**
- Consume: el sistema levantado con `WHATSAPP_MODO_PRUEBAS=true`, `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN`
  (si faltan, la prueba falla con un mensaje claro, igual que `whatsappCarrito.spec.ts`).

- [ ] **Paso 1: prueba** `test("025/RF-07: el cliente cierra su pedido por WhatsApp y llega a Caja")`, con
  `test.setTimeout(150_000)` y sondeo acotado del buzón: carrito con un platillo → `Terminar pedido` → petición del
  nombre → «Ana López» escrito → resumen final con `Total:`, `IVA incluido:` y el enlace del aviso (RF-05) →
  `Confirmar pedido` → ticket `✅ Pedido #… confirmado` (RF-08) → el tablero de Caja (con sesión de Caja) muestra el
  número con la etiqueta «WhatsApp» (RF-18). Teléfono de cliente único por ejecución (pedidos y límite por hora
  independientes entre corridas). Ids leídos del buzón, no construidos.
- [ ] **Paso 2:** `npx playwright test -c playwright.stack.config.ts --list` (desde `apps/web`) lista la prueba y `tsc`
  del spec limpio; si el stack se puede levantar, ejecutarla.
- [ ] **Paso 3:** documentación de Art. 5.
- [ ] **Paso 4: Commit** `test(025): cierre por WhatsApp con el sistema real y documentación`.
