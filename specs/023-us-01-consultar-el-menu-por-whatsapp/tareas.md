---
feature: 023-us-01-consultar-el-menu-por-whatsapp
estado: borrador
---
# Tareas: US-01: Consultar el menú por WhatsApp

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** el sistema recibe por un webhook firmado los mensajes que los clientes escriben a los números de
WhatsApp de las sucursales, los atiende en segundo plano y responde con la bienvenida, las categorías, los platillos y
su detalle (o la baja de avisos) en un buzón simulado con el formato de la Cloud API.

**Arquitectura:**
- Domain (`WhatsApp/`, nuevo): `TelefonoWhatsApp`, `MensajeEntranteWhatsApp`, `ConversacionWhatsApp`,
  `BajaAvisosWhatsApp`, `MensajeBuzonWhatsApp`.
- Application (`Features/WhatsApp/`, nuevo): `Recepcion/` (lector de la notificación de Meta, `RecibirMensajes…`),
  `Mensajes/` (mensajes salientes, recortes, paginación), `Bot/` (intérprete, menú, textos, bot, `AtenderMensaje…`),
  `Buzon/` (consulta y purga). Se modifican `MarcarListaHandler`, `CancelarPedidoCajaHandler` y
  `RegistrarPedidoWebHandler`.
- Infrastructure: 4 tablas nuevas + migración `WhatsAppEntrante`, repositorios, `MensajeroWhatsAppBuzon`
  (serializa al JSON de la Cloud API), `VerificadorFirmaWhatsApp`.
- WebApi: `WebhookWhatsAppController`, `PruebasWhatsAppController`, `ProcesadorBandejaWhatsApp` +
  `ServicioBandejaWhatsApp` (cada 2 s), variables de entorno nuevas.

**Stack:** .NET 10, MediatR, EF Core + Npgsql (`xmin`), xUnit, Testcontainers; Playwright para e2e-stack. Sin
paquetes nuevos (`System.Security.Cryptography.HMACSHA256`, `System.Text.Json`, `System.Globalization.StringInfo`).

**Spec:** `specs/023-us-01-consultar-el-menu-por-whatsapp/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Código de referencia: `ObtenerMenuPublicoHandler` (reglas del menú a la venta),
`ServicioExpiracionPedidos` (patrón de proceso en segundo plano), `TituloWhatsApp`, `TelefonoMexico`,
`CalculadoraEstadoAtencion`, `FormatoMonto` (022), `EnviadorWhatsAppRegistro.EnmascararTelefono` (019),
`FabricaApi` (pruebas de la API con repositorios en memoria).

## Restricciones globales

- **Nombres de las pruebas:** `023/RF-NN: …` (o `023/RNF-NN: …`) en xUnit (`DisplayName`) y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`. Migraciones: `dotnet tool run dotnet-ef -- migrations add
  WhatsAppEntrante --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure
  --output-dir Persistencia/Migraciones` (desde `apps/api`). Un hook bloquea combinar `cd` con escrituras y escribir
  archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Teléfono:** E.164 mexicano `+52` + 10 dígitos en todas las tablas y comparaciones.
- **Límites de WhatsApp:** 10 filas por lista; título de fila 24; descripción de fila 72; texto del botón de la lista
  20; título de botón de respuesta 20; máximo 3 botones; id de fila o botón ≤ 200. Recorte con `…` sin partir grafemas.
- **Filas de navegación:** `Ver más ▸`, `⬅ Volver al inicio`, `⬅ Volver a categorías`. Botones del detalle:
  `Ver platillos`, `Ver categorías`. Ids: `cat:{id}`, `cats:{pagina}`, `pla:{id}`, `plas:{categoriaId}:{pagina}`,
  `volver:cats` (páginas desde 1; ids `Guid` en formato `N`).
- **Textos exactos:**
  - Bienvenida: `¡Hola! Bienvenido a {restaurante} · {sucursal}.` + salto + `Consulta nuestro Aviso de Privacidad:
    {url}` + salto + `Elige una categoría para ver sus platillos.`; botón de lista `Ver categorías`.
  - Lista de platillos: cuerpo `{categoría}: elige un platillo.`; botón `Ver platillos`.
  - Detalle: `*{nombre}*`, descripción, `Incluye: a, b, c`, precio `$85.00` o una línea por variante `Chico: $95.00`;
    luego botones con cuerpo `¿Qué quieres hacer?`.
  - Ayuda: `No entendí tu mensaje. Escribe MENÚ para ver el menú o BAJA para dejar de recibir avisos.`
  - Cerrado: mensaje de `CalculadoraEstadoAtencion.Calcular` + `.` (`Estamos cerrados, abrimos {día} a las {hora}.` /
    `Estamos cerrados por el momento.`).
  - Inactiva: `Esta sucursal no está recibiendo pedidos por ahora.`
  - No disponible: `Eso ya no está disponible.`
  - Baja: `Listo, ya no te enviaremos avisos de esta sucursal. Si vuelves a escribirnos para hacer un pedido, los
    reactivaremos.`
  - URL del aviso: `{WEB_PUBLIC_URL}/r/{slugRestaurante}/aviso-de-privacidad` (sin `/` doble).
- **Montos:** `FormatoMonto.Formatear` (`$1,234.50`). Descripción de fila: `$85.00 · {descripción}` o
  `Desde $85.00 · {descripción}`; sin descripción, sólo el precio.
- **Tiempos:** conversación vigente < 30 min desde `UltimaActividad`; proceso cada 2 s, lotes de 50, 3 intentos;
  purga del buzón > 24 h, como máximo una vez por minuto.
- **Variables de entorno:** `WHATSAPP_VERIFY_TOKEN`, `WHATSAPP_APP_SECRET` (opcionales; sin ellas el webhook da 404),
  `WEB_PUBLIC_URL` (opcional; si falta, primer origen de `CORS_ALLOWED_ORIGINS`), `WHATSAPP_MODO_PRUEBAS` (existente).
- **Registros (Art. 1.5):** nunca el teléfono completo ni el texto de mensajes o respuestas; teléfono sólo con
  `EnmascararTelefono`; de las excepciones, sólo el tipo.
- **Art. 5:** OpenAPI de los endpoints nuevos, `docs/context/http/whatsapp.http`, `docs/ONBOARDING.md`, glosarios
  (`docs/GLOSSARY.md`, `docs/context/glossary.md`: "webhook de WhatsApp", "bandeja de entrada", "buzón simulado",
  "conversación", "baja de avisos") y `docs/context/architecture-map.md` en la tarea que cambia cada cosa.

## Foco de revisión

1. Meta reenvía el mismo lote completo tras un 500: los mensajes ya guardados no se duplican y los nuevos sí se
   guardan (prueba en T-03).
2. Dos mensajes del mismo cliente en el mismo lote (texto «hola» y enseguida una selección) se atienden en el orden de
   su `timestamp`, aunque lleguen invertidos en el JSON (prueba en T-08).
3. Un nombre de platillo con emoji o acento descompuesto en la posición 24 no rompe el título ni excede el límite
   (prueba en T-04).
4. Un platillo agotado entre que se mandó la lista y que el cliente lo eligió responde «Eso ya no está disponible.»
   y la lista de categorías, sin excepción (prueba en T-06).
5. La firma se compara sobre los bytes exactos del cuerpo: un JSON reformateado (mismo contenido, otros espacios) con
   la firma original da 401 (prueba en T-09).

---

### T-01 [RF-06, RF-07, RF-14, RF-20, RF-24]: Entidades de WhatsApp en el dominio

**Archivos:**
- Crear en `apps/api/src/Restaurante.Domain/WhatsApp/`: `TelefonoWhatsApp.cs`, `MensajeEntranteWhatsApp.cs`
  (+ `TipoMensajeEntrante`, `EstadoMensajeEntrante`), `ConversacionWhatsApp.cs`, `BajaAvisosWhatsApp.cs`,
  `MensajeBuzonWhatsApp.cs`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/WhatsApp/` (`TelefonoWhatsAppTests`, `MensajeEntranteWhatsAppTests`,
  `ConversacionWhatsAppTests`)

**Interfaces:**
- Produce:
  - `static string? TelefonoWhatsApp.Normalizar(string? waId)`.
  - `enum TipoMensajeEntrante { Texto, RespuestaLista, RespuestaBoton, Otro }`;
    `enum EstadoMensajeEntrante { Pendiente, Procesado, Fallido }`.
  - `MensajeEntranteWhatsApp : IEntidadDeSucursal` con `Crear(Guid restauranteId, Guid sucursalId, string idWhatsApp,
    string telefono, DateTimeOffset fechaEnvio, TipoMensajeEntrante tipo, string? texto, string? idRespuesta,
    DateTimeOffset recibidoEn)`, propiedades de la tabla del diseño, `MarcarProcesado(DateTimeOffset)`,
    `RegistrarFallo(DateTimeOffset)` (incrementa `Intentos`; con 3 pasa a `Fallido`), `const int MaxIntentos = 3`.
  - `ConversacionWhatsApp : IEntidadDeSucursal` con `Iniciar(Guid restauranteId, Guid sucursalId, string telefono,
    DateTimeOffset ahora)`, `bool EstaVigente(DateTimeOffset ahora)`, `Registrar(DateTimeOffset ahora, Guid?
    categoriaId)` (actualiza actividad y deja `Terminada = false`), `Terminar()`, `static readonly TimeSpan Vigencia =
    30 min`.
  - `BajaAvisosWhatsApp : IEntidadDeSucursal` con `Crear(Guid restauranteId, Guid sucursalId, string telefono,
    DateTimeOffset ahora)`.
  - `MensajeBuzonWhatsApp : IEntidadDeSucursal` con `Crear(Guid restauranteId, Guid sucursalId, string telefono,
    string tipo, string contenidoJson, DateTimeOffset ahora)`; `tipo` ∈ `text`, `list`, `button`.
  - Las fábricas lanzan `ArgumentException` si el teléfono no es E.164 mexicano (reutiliza `TelefonoMexico`).

- [ ] **Paso 1: pruebas rojas:**
  - `023/RF-06: 5215512345678 se normaliza a +525512345678`; `023/RF-06: 525512345678 se normaliza a
    +525512345678`; `023/RF-06: un número de otro país, con letras o con 11 dígitos tras 52 da null`.
  - `023/RF-14: la conversación sigue vigente a los 29:59 y deja de estarlo a los 30:00`;
    `023/RF-14: Terminar la deja no vigente y Registrar la reactiva`.
  - `023/RF-07: el tercer RegistrarFallo deja el mensaje Fallido; los dos primeros lo dejan Pendiente`.
  - `023/RF-24: crear un mensaje del buzón con un teléfono no E.164 lanza ArgumentException`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~023/"` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** mismas pruebas → PASS; proyecto Domain completo en verde.
- [ ] **Paso 5: Commit** `feat(023): entidades de WhatsApp en el dominio`.

### T-02 [RF-03, RF-04, RF-05, RF-20, RF-24, RF-26]: Persistencia de bandeja, conversaciones, bajas y buzón

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Abstracciones/`: `IBandejaWhatsAppRepository.cs`,
  `IConversacionWhatsAppRepository.cs`, `IBajaAvisosRepository.cs`, `IBuzonWhatsAppRepository.cs`
- Modificar: `ISucursalRepository.cs` (+ `ObtenerPorPhoneNumberIdAsync`) y sus dobles en memoria
  (`tests/Restaurante.Application.Tests/Dobles/SucursalRepositoryEnMemoria.cs`,
  `tests/Restaurante.WebApi.Tests/Infraestructura/SucursalRepositoryEnMemoria.cs`)
- Crear en `apps/api/src/Restaurante.Infrastructure/Persistencia/`: configuraciones y repositorios de las 4 tablas;
  migración `WhatsAppEntrante`; registrar en `RestauranteDbContext` y `DependencyInjection`
- Prueba: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/RepositoriosWhatsAppTests.cs` (integración)

**Interfaces:**
- Produce:
  - `record SucursalDeWhatsApp(Guid RestauranteId, Guid SucursalId)`;
    `Task<SucursalDeWhatsApp?> ISucursalRepository.ObtenerPorPhoneNumberIdAsync(string phoneNumberId,
    CancellationToken ct)` (sin filtros de restaurante; incluye sucursales inactivas).
  - `IBandejaWhatsAppRepository`: `Task<bool> ExisteAsync(string idWhatsApp, CancellationToken)`;
    `void Agregar(MensajeEntranteWhatsApp)`; `Task<bool> GuardarCambiosAsync(CancellationToken)` (devuelve `false`
    si violó el índice único de `id_whatsapp`, y deja el contexto limpio); `Task<IReadOnlyList<MensajeEntranteWhatsApp>>
    ListarPendientesAsync(int maximo, CancellationToken)` (sin filtros, orden `SucursalId`, `Telefono`, `FechaEnvio`,
    `RecibidoEn`); `Task<MensajeEntranteWhatsApp?> ObtenerAsync(Guid id, CancellationToken)` (con filtros);
    `Task RegistrarFalloAsync(Guid id, DateTimeOffset ahora, CancellationToken)` (sin filtros, guarda).
    Las escrituras sin filtros usan `IgnoreQueryFilters` sólo en estos métodos.
  - `IConversacionWhatsAppRepository`: `Task<ConversacionWhatsApp?> ObtenerAsync(string telefono, CancellationToken)`
    (en la sucursal del contexto); `void Agregar(ConversacionWhatsApp)`; `Task GuardarCambiosAsync(CancellationToken)`.
  - `IBajaAvisosRepository`: `Task<bool> EstaDadoDeBajaAsync(Guid sucursalId, string telefono, CancellationToken)`;
    `Task DarDeBajaAsync(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora, CancellationToken)`
    (idempotente, no guarda); `Task QuitarAsync(Guid sucursalId, string telefono, CancellationToken)` (marca para
    borrar si existe, no guarda). Las consultas respetan el filtro de restaurante.
  - `IBuzonWhatsAppRepository`: `void Agregar(MensajeBuzonWhatsApp)`; `Task GuardarCambiosAsync(CancellationToken)`;
    `Task<IReadOnlyList<MensajeBuzonWhatsApp>> ListarPorTelefonoAsync(string telefono, CancellationToken)` (sin
    filtros, por `CreadoEn` ascendente); `Task<int> PurgarAnterioresAsync(DateTimeOffset limite, CancellationToken)`
    (`ExecuteDelete`, sin filtros).
  - Tablas, columnas e índices como en `diseno.md` (Datos); `contenido` como `jsonb`.

- [ ] **Paso 1: pruebas rojas (integración):**
  - `023/RF-04: guardar dos mensajes con el mismo id_whatsapp: el segundo GuardarCambiosAsync devuelve false y queda
    uno`; `023/RF-04: ExisteAsync encuentra un id ya guardado de otro restaurante`.
  - `023/RF-05: ObtenerPorPhoneNumberIdAsync encuentra la sucursal sin contexto de restaurante y devuelve null para un
    id desconocido`.
  - `023/RF-07: ListarPendientesAsync devuelve sólo Pendiente, de todos los restaurantes, en el orden indicado`.
  - `023/RF-20: DarDeBajaAsync dos veces deja una fila; QuitarAsync + guardar la borra; otra sucursal no se ve afectada`.
  - `023/RF-20: EstaDadoDeBajaAsync no ve las bajas de otro restaurante`.
  - `023/RF-26: PurgarAnterioresAsync borra sólo los mensajes del buzón anteriores al límite`.
  - `023/RF-24: ListarPorTelefonoAsync devuelve sólo los del teléfono, del más antiguo al más reciente`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~023/"` → FAIL.
- [ ] **Paso 3:** implementar configuraciones, repositorios, migración y registro en DI; actualizar los dobles de
  `ISucursalRepository` (buscan en su lista sin filtrar).
- [ ] **Paso 4:** mismas pruebas → PASS; `dotnet build apps/api` sin advertencias.
- [ ] **Paso 5: Commit** `feat(023): persistencia de WhatsApp`.

### T-03 [RF-03, RF-04, RF-05, RF-06]: Recepción de la notificación de Meta

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Features/WhatsApp/Recepcion/`: `MensajeRecibidoWhatsApp.cs`,
  `LectorNotificacionWhatsApp.cs`, `RecibirMensajesWhatsAppCommand.cs` (+ handler)
- Crear dobles: `tests/Restaurante.Application.Tests/Dobles/BandejaWhatsAppEnMemoria.cs`
- Prueba: `tests/Restaurante.Application.Tests/Features/WhatsApp/` (`LectorNotificacionWhatsAppTests`,
  `RecibirMensajesWhatsAppHandlerTests`)

**Interfaces:**
- Consume: T-01 (`MensajeEntranteWhatsApp`, `TelefonoWhatsApp`), T-02 (`IBandejaWhatsAppRepository`,
  `ObtenerPorPhoneNumberIdAsync`).
- Produce: `record MensajeRecibidoWhatsApp(string IdWhatsApp, string PhoneNumberId, string WaId, DateTimeOffset
  FechaEnvio, TipoMensajeEntrante Tipo, string? Texto, string? IdRespuesta)`;
  `static IReadOnlyList<MensajeRecibidoWhatsApp> LectorNotificacionWhatsApp.Leer(string json)` (JSON inválido →
  lista vacía; `timestamp` de Meta en segundos Unix); `record RecibirMensajesWhatsAppCommand(string CuerpoJson) :
  IRequest<int>` (devuelve cuántos guardó).

- [ ] **Paso 1: pruebas rojas** con cargas reales de Meta (`object: whatsapp_business_account`, `entry[].changes[]
  .value.metadata.phone_number_id`, `contacts`, `messages`):
  - `023/RF-03: lee un mensaje de texto, una respuesta de lista y una de botón con su id, wa_id, phone_number_id y
    fecha`; `023/RF-03: una imagen se lee como Otro`; `023/RF-03: una notificación sólo con statuses da lista vacía`;
    `023/RF-03: varios entries y changes dan todos los mensajes`; `023/RF-03: JSON roto da lista vacía`.
  - `023/RF-03: el handler guarda cada mensaje Pendiente con el RestauranteId y SucursalId de su número`.
  - `023/RF-04: un id ya guardado no se agrega otra vez; reenviar el mismo lote con un mensaje nuevo guarda sólo el
    nuevo` (Foco 1).
  - `023/RF-05: un phone_number_id desconocido no se guarda y el log no contiene el wa_id`.
  - `023/RF-06: un remitente 5215512345678 se guarda como +525512345678; uno de otro país no se guarda`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~023/"` → FAIL.
- [ ] **Paso 3:** implementar con `System.Text.Json` (`JsonDocument`), tolerante a campos ausentes.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(023): recepción de mensajes de WhatsApp`.

### T-04 [RF-10, RF-15, RF-16, RF-19]: Mensajes salientes, recortes y paginación

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Features/WhatsApp/Mensajes/`: `MensajeSalienteWhatsApp.cs`,
  `TextoWhatsApp.cs`, `PaginadorListasWhatsApp.cs`
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IMensajeroWhatsApp.cs`
- Prueba: `tests/Restaurante.Application.Tests/Features/WhatsApp/` (`TextoWhatsAppTests`,
  `PaginadorListasWhatsAppTests`)

**Interfaces:**
- Produce:
  - `abstract record MensajeSalienteWhatsApp` con `sealed record Texto(string Cuerpo)`, `Lista(string Cuerpo, string
    TextoBoton, IReadOnlyList<FilaLista> Filas)`, `Botones(string Cuerpo, IReadOnlyList<BotonRespuesta> Botones)`;
    `record FilaLista(string Id, string Titulo, string? Descripcion)`; `record BotonRespuesta(string Id, string
    Titulo)`.
  - `interface IMensajeroWhatsApp { Task EnviarAsync(Guid restauranteId, Guid sucursalId, string telefono,
    MensajeSalienteWhatsApp mensaje, CancellationToken ct); }`.
  - `static string TextoWhatsApp.Recortar(string texto, int limite)` (por grafemas con `StringInfo`, `…` cuenta como
    1 y el resultado cabe en `limite` unidades UTF-16); `TituloFila(string nombre, string? nombreCorto)` (nombre corto
    si existe, si no `Recortar(nombre, 24)`); `DescripcionPlatillo(decimal precio, bool desde, string? descripcion)`
    (≤ 72).
  - `PaginadorListasWhatsApp.Categorias(IReadOnlyList<(Guid Id, string Titulo, string? Descripcion)> categorias, int
    pagina) → IReadOnlyList<FilaLista>` y `Platillos(Guid categoriaId, IReadOnlyList<(…)> platillos, int pagina) →
    IReadOnlyList<FilaLista>`; página fuera de rango → la última. `static bool TryLeerId(string id, out
    SeleccionLista seleccion)` con `SeleccionLista` = `Categoria(Guid)`, `PaginaCategorias(int)`, `Platillo(Guid)`,
    `PaginaPlatillos(Guid, int)`, `VolverCategorias`.

- [ ] **Paso 1: pruebas rojas:**
  - `023/RF-19: un título de 30 caracteres se recorta a 24 con …`; `023/RF-19: un emoji o una letra con acento
    descompuesto en el corte no se parte` (Foco 3); `023/RF-19: un nombre corto se usa tal cual`.
  - `023/RF-15: la descripción es "$85.00 · Pozole rojo…" recortada a 72; con variantes "Desde $85.00 · …"; sin
    descripción "$85.00"`.
  - `023/RF-10: 10 categorías caben sin filas de navegación`; `023/RF-10: 11 → página 1 con 9 + Ver más ▸ y página 2
    con 2 + ⬅ Volver al inicio`; `023/RF-10: 18 → 9+Ver más / 9+Volver`; `023/RF-10: 19 → 9+Ver más / 8+Ver
    más+Volver / 2+Volver`; `023/RF-10: 25 categorías`.
  - `023/RF-16: 9 platillos → 9 + ⬅ Volver a categorías`; `023/RF-16: 10 → 8 + Ver más ▸ + Volver / 2 + Volver`;
    `023/RF-16: 17 y 18 platillos`; `023/RF-19: ninguna página pasa de 10 filas`.
  - `023/RF-16: los ids generados se leen de vuelta con TryLeerId; un id mal formado da false`.
- [ ] **Paso 2:** filtro `DisplayName~023/` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(023): mensajes, recortes y paginación de WhatsApp`.

### T-05 [RF-09, RF-13, RF-15, RF-17, RF-18, RF-20]: Intérprete, menú de la sucursal y textos

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/`: `InterpreteMensajeCliente.cs`
  (+ `IntencionCliente`), `MenuWhatsApp.cs`, `DetallePlatilloWhatsApp.cs`, `TextosBotWhatsApp.cs`
- Prueba: `tests/Restaurante.Application.Tests/Features/WhatsApp/` (`InterpreteMensajeClienteTests`,
  `MenuWhatsAppTests`, `DetallePlatilloWhatsAppTests`)

**Interfaces:**
- Consume: T-04 (`SeleccionLista`, `TextoWhatsApp`); `IDisponibilidadRepository`, `VariantesOfrecidas`.
- Produce:
  - `IntencionCliente` = `Baja`, `Menu`, `Saludo`, `Seleccion(SeleccionLista)`, `NoReconocido`;
    `static IntencionCliente InterpreteMensajeCliente.Interpretar(TipoMensajeEntrante tipo, string? texto, string?
    idRespuesta)`. Palabras clave del diseño; `Otro` o id ilegible → `NoReconocido`.
  - `MenuWhatsApp(IDisponibilidadRepository)` con `Task<VistaMenuWhatsApp> CargarAsync(CancellationToken)`;
    `record VistaMenuWhatsApp(IReadOnlyList<CategoriaWhatsApp> Categorias)`; `record CategoriaWhatsApp(Guid Id, string
    Nombre, string? NombreCorto, IReadOnlyList<PlatilloWhatsApp> Platillos)`; `record PlatilloWhatsApp(Guid Id, Guid
    CategoriaId, string Nombre, string? NombreCorto, string? Descripcion, IReadOnlyList<string> Ingredientes,
    IReadOnlyList<(string Nombre, decimal Precio)> Variantes)` (una sola variante = precio único). Mismas reglas de
    disponibilidad y orden que `ObtenerMenuPublicoHandler`; registrar como scoped.
  - `static string DetallePlatilloWhatsApp.Texto(PlatilloWhatsApp p)`.
  - `static class TextosBotWhatsApp` con los textos exactos de Restricciones globales y `Bienvenida(string restaurante,
    string sucursal, string urlAviso)`, `CuerpoPlatillos(string categoria)`.

- [ ] **Paso 1: pruebas rojas:**
  - `023/RF-09: "Hola", "buenas tardes", "¡Buenos días!" son Saludo`; `023/RF-09: "Menú", "MENU!", "inicio" son
    Menu`; `023/RF-20: "BAJA", "Bája", " baja. " son Baja`; `023/RF-13: "quiero tacos" es NoReconocido`;
    `023/RF-13: una imagen (Otro) es NoReconocido`; `023/RF-15: una respuesta de lista "cat:{id}" es Seleccion`.
  - `023/RF-09: el menú omite categorías sin platillos a la venta en la sucursal y respeta el orden`;
    `023/RF-18: un platillo agotado en la sucursal no aparece`; `023/RF-15: un platillo con dos variantes a la venta
    lleva ambas con su precio`.
  - `023/RF-17: el detalle lleva *nombre*, descripción, "Incluye: …" y el precio; con variantes una línea por
    variante; sin ingredientes ni descripción omite esas líneas`.
- [ ] **Paso 2:** filtro `DisplayName~023/` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(023): intérprete y menú del bot de WhatsApp`.

### T-06 [RF-07, RF-09, RF-10, RF-11, RF-12, RF-13, RF-14, RF-15, RF-17, RF-18, RF-20]: Bot que atiende un mensaje

**Archivos:**
- Crear en `apps/api/src/Restaurante.Application/Features/WhatsApp/Bot/`: `BotMenuWhatsApp.cs`,
  `AtenderMensajeWhatsAppCommand.cs` (+ handler), `OpcionesWhatsApp.cs`
- Crear dobles: `tests/Restaurante.Application.Tests/Dobles/` `ConversacionesWhatsAppEnMemoria.cs`,
  `BajasAvisosEnMemoria.cs`, `MensajeroWhatsAppEspia.cs`
- Modificar: `apps/api/src/Restaurante.Application/DependencyInjection.cs`
- Prueba: `tests/Restaurante.Application.Tests/Features/WhatsApp/BotMenuWhatsAppTests.cs`

**Interfaces:**
- Consume: T-01..T-05; `ISucursalRepository`, `ICierreTemporalRepository`, `IRestauranteRepository`, `IReloj`.
- Produce: `record AtenderMensajeWhatsAppCommand(Guid MensajeId) : IRequest` — se envía dentro de un ámbito con el
  restaurante y la sucursal del mensaje ya fijados; carga el mensaje (`IBandejaWhatsAppRepository.ObtenerAsync`), lo
  atiende con `BotMenuWhatsApp`, lo marca `Procesado` y guarda la conversación y el mensaje. Una excepción se propaga
  (el procesador registra el fallo). `record OpcionesWhatsApp(string UrlWebPublica)` (singleton, la llena WebApi).

- [ ] **Paso 1: pruebas rojas** (reloj fijo, sucursal abierta salvo que se diga):
  - `023/RF-09: un primer mensaje cualquiera recibe la bienvenida con restaurante, sucursal y URL del aviso y la lista
    de categorías`; `023/RF-09: "hola" en una conversación vigente también`.
  - `023/RF-11: fuera de horario responde "Estamos cerrados, abrimos … a las …." y no envía lista`; `023/RF-11: sin
    próxima apertura "Estamos cerrados por el momento."`; `023/RF-11: elegir una categoría fuera de horario también`.
  - `023/RF-12: con la sucursal inactiva responde el texto de inactiva; "BAJA" sí se atiende`.
  - `023/RF-13: texto no reconocido en conversación vigente → ayuda`; `023/RF-13: una imagen → ayuda`.
  - `023/RF-14: a los 30 min un texto recibe la bienvenida; una selección vieja se atiende`.
  - `023/RF-15: elegir una categoría responde la lista de sus platillos con cuerpo "{categoría}: elige un platillo."`;
    `023/RF-10: "cats:2" y "plas:{id}:2" responden la página pedida`.
  - `023/RF-17: elegir un platillo responde el texto del detalle y los botones Ver platillos / Ver categorías`.
  - `023/RF-18: elegir un platillo o categoría ya no disponible → "Eso ya no está disponible." y la lista de
    categorías` (Foco 4).
  - `023/RF-20: "BAJA" registra la baja, termina la conversación y responde el texto exacto; repetirla no falla`.
  - `023/RF-07: el mensaje queda Procesado tras atenderlo`.
- [ ] **Paso 2:** filtro `DisplayName~023/` → FAIL.
- [ ] **Paso 3:** implementar el orden de decisión del diseño (`Baja` → inactiva → bienvenida/horario → selección →
  ayuda).
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(023): bot del menú de WhatsApp`.

### T-07 [RF-21, RF-22, RF-23]: La baja de avisos en los avisos existentes

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/Tablero/Acciones/MarcarListaHandler.cs`,
  `Features/Tablero/Cancelacion/CancelarPedidoCajaHandler.cs`,
  `Features/Pedidos/RegistrarPedidoWeb/RegistrarPedidoWebHandler.cs`
- Modificar dobles: `tests/Restaurante.WebApi.Tests/Infraestructura/FabricaApi.cs` (registrar
  `IBajaAvisosRepository` en memoria; crear `BajasAvisosEnMemoria.cs` ahí)
- Prueba: las clases de prueba existentes de esos tres handlers en `tests/Restaurante.Application.Tests/Features/`

**Interfaces:**
- Consume: T-02 (`IBajaAvisosRepository`), T-06 (`BajasAvisosEnMemoria` de Application.Tests).

- [ ] **Paso 1: pruebas rojas:**
  - `023/RF-21: con baja activa, marcar lista no llama al enviador y deja AvisoListaFallido`;
    `023/RF-21: la baja de otra sucursal no impide el aviso`; `023/RF-21: un error al consultar la baja cuenta como
    no enviado`.
  - `023/RF-22: con baja activa, cancelar desde Caja no envía y responde AvisoEnviado = false`.
  - `023/RF-23: registrar un pedido web quita la baja de ese teléfono en esa sucursal y envía el código`;
    `023/RF-23: con baja activa el código se envía igual`.
- [ ] **Paso 2:** filtro `DisplayName~023/` en Application.Tests → FAIL.
- [ ] **Paso 3:** implementar (la consulta de la baja va dentro del `try` del envío; la baja se quita antes del
  `GuardarCambiosAsync` de la transacción del pedido).
- [ ] **Paso 4:** mismas pruebas y las de 017, 018, 015 y 020 de esos handlers → PASS.
- [ ] **Paso 5: Commit** `feat(023): la baja de avisos detiene orden lista y cancelación`.

### T-08 [RF-07, RF-24, RF-26]: Buzón simulado y proceso en segundo plano

**Archivos:**
- Crear: `apps/api/src/Restaurante.Infrastructure/WhatsApp/MensajeroWhatsAppBuzon.cs` (+ registro en DI como
  `IMensajeroWhatsApp`)
- Crear en `apps/api/src/Restaurante.WebApi/Servicios/`: `ProcesadorBandejaWhatsApp.cs`, `ServicioBandejaWhatsApp.cs`
  (+ registro y exclusión en `FabricaApi`)
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Buzon/PurgarBuzonWhatsAppCommand.cs` (+ handler)
- Pruebas: `tests/Restaurante.Infrastructure.Tests/WhatsApp/MensajeroWhatsAppBuzonTests.cs`,
  `tests/Restaurante.WebApi.Tests/WhatsApp/ProcesadorBandejaWhatsAppTests.cs`

**Interfaces:**
- Consume: T-02, T-04 (`IMensajeroWhatsApp`), T-06 (`AtenderMensajeWhatsAppCommand`).
- Produce:
  - `MensajeroWhatsAppBuzon` guarda un `MensajeBuzonWhatsApp` por envío con el JSON de la Cloud API:
    `{"messaging_product":"whatsapp","recipient_type":"individual","to":"525512345678","type":"text","text":{"body":…}}`;
    lista: `"type":"interactive","interactive":{"type":"list","body":{"text":…},"action":{"button":…,"sections":[{"rows":[{"id","title","description"?}]}]}}`;
    botones: `"interactive":{"type":"button","body":{"text":…},"action":{"buttons":[{"type":"reply","reply":{"id","title"}}]}}`.
    `to` sin `+`. Guarda en el momento (`GuardarCambiosAsync`).
  - `ProcesadorBandejaWhatsApp(IServiceScopeFactory, TimeProvider, ILogger)` con `Task<int> ProcesarVueltaAsync(
    CancellationToken)`: lista pendientes en un ámbito sin contexto; por cada uno abre un ámbito, fija
    `ContextoRestaurante.Establecer` y `ContextoSucursal.Establecer` y envía `AtenderMensajeWhatsAppCommand`; si falla,
    registra el fallo en otro ámbito y salta los siguientes de esa conversación en esta vuelta. Al final purga el buzón
    si pasó al menos un minuto desde la última purga. `ServicioBandejaWhatsApp` lo llama cada 2 s (patrón de
    `ServicioExpiracionPedidos`).
  - `record PurgarBuzonWhatsAppCommand : IRequest<int>` (borra los anteriores a `ahora − 24 h`).

- [ ] **Paso 1: pruebas rojas:**
  - Integración: `023/RF-24: un texto, una lista y unos botones se guardan con el JSON de la Cloud API` (comparar
    contra JSON esperado completo).
  - WebApi (con la `FabricaApi` y un bot real sobre los repositorios en memoria; buzón en memoria):
    `023/RF-07: dos mensajes del mismo cliente con timestamps invertidos en el lote se atienden por fecha` (Foco 2);
    `023/RF-07: si el primero falla, el segundo de esa conversación espera a la siguiente vuelta y otro cliente sí se
    atiende`; `023/RF-07: tras 3 fallos el mensaje queda Fallido y el log tiene sólo su id y el tipo de excepción`;
    `023/RF-26: la purga borra lo de más de 24 h y no corre dos veces en el mismo minuto`.
- [ ] **Paso 2:** filtros `DisplayName~023/RF-07`, `023/RF-24`, `023/RF-26` → FAIL.
- [ ] **Paso 3:** implementar; para las pruebas, un doble en memoria de `IBuzonWhatsAppRepository`,
  `IBandejaWhatsAppRepository`, `IConversacionWhatsAppRepository` en `tests/Restaurante.WebApi.Tests/Infraestructura/`.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(023): buzón simulado y proceso de la bandeja de WhatsApp`.

### T-09 [RF-01, RF-02, RF-03, RF-04, RF-08, RF-25]: Webhook, firma, configuración y consulta del buzón

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IVerificadorFirmaWhatsApp.cs`,
  `apps/api/src/Restaurante.Infrastructure/WhatsApp/VerificadorFirmaWhatsApp.cs`
- Crear en `apps/api/src/Restaurante.WebApi/Controllers/`: `WebhookWhatsAppController.cs`,
  `PruebasWhatsAppController.cs`
- Crear: `apps/api/src/Restaurante.Application/Features/WhatsApp/Buzon/ListarBuzonWhatsAppQuery.cs` (+ handler y DTO)
- Modificar: `apps/api/src/Restaurante.WebApi/Configuracion/ConfiguracionEntorno.cs` (+ resultado),
  `DependencyInjection.cs`, `Program.cs` (aviso en el log al arrancar), `.env.example`, `docker-compose.yml`
- Crear docs: `docs/context/http/whatsapp.http`; modificar `docs/ONBOARDING.md`
- Pruebas: `tests/Restaurante.WebApi.Tests/WhatsApp/WebhookWhatsAppTests.cs`, `PruebasWhatsAppTests.cs`;
  `tests/Restaurante.WebApi.Tests/Configuracion/` (variables nuevas); `tests/Restaurante.Infrastructure.Tests/WhatsApp/
  VerificadorFirmaWhatsAppTests.cs`

**Interfaces:**
- Consume: T-03 (`RecibirMensajesWhatsAppCommand`), T-08 (procesador para probar de punta a punta en memoria).
- Produce:
  - `bool IVerificadorFirmaWhatsApp.EsValida(ReadOnlySpan<byte> cuerpo, string? encabezado)` (`sha256=` + hex
    minúsculas, `FixedTimeEquals`; encabezado nulo o mal formado → false).
  - `GET /api/whatsapp/webhook?hub.mode=&hub.verify_token=&hub.challenge=` → 200 `text/plain` con el challenge, o 403;
    `POST /api/whatsapp/webhook` → 200 vacío, 401, 413 (> 1 MB) o 500 si falla al guardar; ambos 404 sin
    configuración. Anónimos.
  - `GET /api/pruebas/whatsapp/mensajes?telefono=` → 200 `[{ fecha, tipo, contenido }]` (contenido como objeto
    JSON), 400 si el teléfono no es E.164 mexicano, 404 sin `WHATSAPP_MODO_PRUEBAS=true`.
  - `ConfiguracionEntorno`: `VariableTokenVerificacionWhatsApp = "WHATSAPP_VERIFY_TOKEN"`,
    `VariableSecretoAppWhatsApp = "WHATSAPP_APP_SECRET"`, `VariableUrlWebPublica = "WEB_PUBLIC_URL"` (si se da, debe
    ser URL absoluta http(s); si no, el primer origen de CORS). Llena `OpcionesWhatsApp`.
  - `FabricaApi.AjustarWebhookWhatsApp(entorno)` (token `token-prueba`, secreto `secreto-prueba`) para las pruebas.

- [ ] **Paso 1: pruebas rojas:**
  - `023/RF-01: con el token correcto responde el challenge como texto`; `023/RF-01: token o modo incorrectos → 403`.
  - `023/RF-02: sin encabezado o con firma de otro secreto → 401 y nada guardado`; `023/RF-02: el mismo JSON
    reformateado con la firma original → 401` (Foco 5); `023/RF-02: el verificador acepta la firma de un vector
    conocido` (Infrastructure).
  - `023/RF-03: una notificación firmada se guarda y responde 200 antes de procesarse (la bandeja queda Pendiente)`;
    `023/RF-03: statuses sólo → 200 sin guardar`.
  - `023/RF-04: el mismo POST dos veces → 200 y un solo mensaje`.
  - `023/RF-08: sin token o sin secreto, GET y POST → 404`.
  - `023/RF-25: con modo de pruebas, tras procesar la vuelta, la consulta devuelve la bienvenida y la lista`;
    `023/RF-25: sin modo de pruebas → 404`; `023/RF-25: teléfono inválido → 400`.
  - `023/RNF-01: tras recibir y procesar un mensaje, el log no contiene el teléfono completo ni el texto`.
  - `023/RNF-03: cambiar el precio de un platillo en el repositorio se refleja en la siguiente respuesta`.
  - Configuración: `023/RF-08: WEB_PUBLIC_URL inválida invalida la configuración; ausente usa el primer origen CORS`.
- [ ] **Paso 2:** filtro `DisplayName~023/` en WebApi.Tests e Infrastructure.Tests → FAIL.
- [ ] **Paso 3:** implementar; leer el cuerpo crudo con `Request.BodyReader`/`MemoryStream` con tope de 1 MB;
  OpenAPI de los tres endpoints; `whatsapp.http` con la verificación, un POST de ejemplo (y cómo firmarlo:
  `openssl dgst -sha256 -hmac "$WHATSAPP_APP_SECRET"`) y la consulta del buzón; ONBOARDING con las variables nuevas.
- [ ] **Paso 4:** mismas pruebas → PASS; suite de la API completa en verde.
- [ ] **Paso 5: Commit** `feat(023): webhook de WhatsApp y consulta del buzón`.

### T-10 [RF-09, RF-15, RF-17, RF-20, RF-21]: Flujo con el sistema real y documentación

**Archivos:**
- Crear: `apps/web/e2e-stack/whatsappMenu.spec.ts` (+ ayudante de firma en el mismo archivo con `node:crypto`)
- Modificar: `docker-compose.yml` ya lleva las variables (T-09); `docs/GLOSSARY.md`, `docs/context/glossary.md`,
  `docs/context/architecture-map.md`

**Interfaces:**
- Consume: endpoints de T-09; ayudantes de `apps/web/e2e-stack/arranquePedido.ts` (restaurante, sucursal abierta,
  categorías, platillos, envío de pedido). El secreto se lee de `process.env.WHATSAPP_APP_SECRET`; si falta, la
  prueba se salta con `test.skip` y un mensaje claro.

- [ ] **Paso 1: prueba** `023/RF-09: el cliente saluda por WhatsApp y recorre el menú` (con `test.setTimeout(90_000)`):
  arma restaurante, sucursal abierta con un `phone_number_id` (pantalla de detalle de la sucursal), una categoría y un
  platillo con dos variantes; envía «Hola» firmado; espera (reintentos con `expect.poll`, 15 s) en el buzón la
  bienvenida con la URL `/r/{slug}/aviso-de-privacidad` y la lista con la categoría; envía la selección `cat:{id}` →
  lista con el platillo y `Desde $…`; envía `pla:{id}` → detalle y botones. Segunda prueba
  `023/RF-21: tras BAJA, marcar el pedido como listo hace que Caja vea "vocea al cliente"`: registra un pedido web
  del teléfono, lo confirma con el código del modo de pruebas, envía «BAJA» firmado, comprueba el texto de la baja en
  el buzón, y desde Cocina y Caja lo lleva a lista.
- [ ] **Paso 2:** correrla contra el stack local (PostgreSQL en docker, API con `APPLY_MIGRATIONS=true`,
  `WHATSAPP_MODO_PRUEBAS=true`, `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN` de prueba, Vite) → PASS.
- [ ] **Paso 3:** glosarios y mapa de arquitectura (webhook, bandeja, procesador, buzón, baja de avisos).
- [ ] **Paso 4:** `comando_test` del harness en verde.
- [ ] **Paso 5: Commit** `test(023): menú por WhatsApp con el sistema real y documentación`.
