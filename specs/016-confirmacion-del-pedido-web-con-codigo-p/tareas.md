---
feature: 016-confirmacion-del-pedido-web-con-codigo-p
estado: borrador
---
# Tareas: Confirmación del pedido web con código por WhatsApp (WEB-03)

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** al registrar un pedido web se envía un código de 4 dígitos al WhatsApp del cliente (hoy, con un enviador
que lo registra en el log); el cliente lo captura en `/r/{slug}/s/{sucursal}/pedido/{id}/confirmar` y el pedido pasa a
`Confirmada`; los pedidos sin confirmar expiran a los 15 minutos.

**Arquitectura:**
- Domain `Pedidos/`: `CodigoVerificacion`, `VerificacionPedido`, `EnvioCodigo`, transiciones de `Pedido`.
- Application:
  - `Abstracciones/IEnviadorWhatsApp`, `IVerificacionPedidoRepository`;
  - `Features/Pedidos/`: `ServicioCodigoPedido` (enviar y anotar), `RegistrarPedidoWeb` ampliado, `ConfirmarPedidoWeb`,
    `ReenviarCodigoPedido`, `ObtenerPedidoPublico`, `ExpirarPedidosPendientes`.
- Infrastructure: tablas `verificaciones_pedido` y `envios_codigo`, `xmin` en `pedidos` y `verificaciones_pedido`,
  migración `VerificacionPedidos`, `EnviadorWhatsAppRegistro`.
- WebApi: tres rutas nuevas en `PedidosPublicosController`, `ServicioExpiracionPedidos` (`BackgroundService`),
  variable `WHATSAPP_MODO_PRUEBAS`.
- Frontend: `apiPedidos.ts` ampliado, `ConfirmarPedidoPagina`, `PedidoPagina` navega a ella.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, xUnit, Testcontainers;
React + TypeScript + Vite, TanStack Query, Vitest + Testing Library, Playwright.

**Spec:** `specs/016-confirmacion-del-pedido-web-con-codigo-p/requerimiento.md` y `diseno.md` (incluidas las
"Decisiones de detalle del agente"); constitución en `specs/000-constitucion/`. Base de patrones:
- 015: `RegistrarPedidoWebHandler`, `IPedidoRepository.EnTransaccionAsync`, `PedidoRepository`, `PedidosPublicosController`, `FiltroExcepciones`, `FabricaApi.Pedidos`, `publico/apiPedidos.ts`, `PedidoPagina`, `e2e/apiSimuladaPedidos.ts`, `e2e/registroPedido.spec.ts`, `e2e-stack/registroPedido.spec.ts`.
- 001: `IReloj`, `ConfiguracionEntorno`, `RespuestasProblema`.

## Restricciones globales

- **Nombres de las pruebas:** `016/RF-NN: …` (o `016/RNF-NN: …`) en xUnit (`DisplayName`), Vitest y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`. Migración desde `apps/api`: `dotnet tool run dotnet-ef -- migrations add VerificacionPedidos --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Código:** `RandomNumberGenerator.GetInt32(0, 10000).ToString("D4")`; hash `SHA256(sal ‖ UTF8(codigo))` con sal de 16 bytes de `RandomNumberGenerator`; comparación con `CryptographicOperations.FixedTimeEquals`.
- **Plazos:** el código vence a `min(GeneradoEn + 10 min, Pedido.CreadoEn + 15 min)`; el pedido vence a `CreadoEn + 15 min` (estrictamente mayor → vencido); 3 intentos por código; 3 reenvíos por pedido; límite de 5 envíos con éxito por teléfono y restaurante en los últimos 60 min.
- **Mensaje (exacto):** `Tu código para confirmar el pedido #{numero} en {Restaurante.Nombre} es {codigo}. Vence en 10 minutos.`
- **Rutas:** `GET api/r/{slug}/s/{sucursal}/pedidos/{id}`, `POST …/pedidos/{id}/confirmacion` (`{ "codigo": "4821" }`), `POST …/pedidos/{id}/codigo`; todas `[EndpointAnonimo]`.
- **Respuestas:**
  - registro (015) → `{ id, numero, estado, total, codigoEnviado, codigoPrueba? }` (`codigoPrueba` se omite del JSON si es null);
  - confirmación → 200 `{ numero, estado }`;
  - reenvío → 200 `{ reenviosRestantes, venceEn, codigoEnviado, codigoPrueba? }`;
  - consulta → `{ numero, estado, total, telefonoTerminacion, verificacion: { venceEn, intentosRestantes, reenviosRestantes, ultimoEnvioFallido } | null }`.
- **Mensajes (exactos):**
  - 400 `codigo`: `El código debe tener 4 dígitos`, `Código incorrecto. Te quedan {n} intentos`, `Código incorrecto. Pide un código nuevo` (extensión `intentosRestantes`);
  - 404 `Pedido no encontrado`;
  - 409 (`title` `Conflicto`): `Tu código venció. Pide uno nuevo`, `Pide un código nuevo`, `Ya no puedes pedir más códigos para este pedido`, `Tu pedido expiró. Vuelve a hacerlo`, `Este pedido ya no se puede confirmar`, `Inténtalo de nuevo`;
  - 429 (`title` `Demasiadas solicitudes`): `Demasiados códigos para este número. Inténtalo más tarde`.
- **Orden del registro:** sucursal (404) → idempotencia (200, sin enviar) → margen (409) → aviso (409) → límite por teléfono (429) → `ValidadorPedido` (409) → transacción (número, pedido, consentimiento, verificación) → envío → anotar envío.
- **Modo de pruebas:** variable `WHATSAPP_MODO_PRUEBAS` (`true` lo activa; cualquier otro valor o ausente, apagado) → `OpcionesVerificacion.ModoPruebas`.
- **Textos de pantalla (exactos):** `Pedido #{numero} registrado`; `Te enviamos un código de 4 dígitos al WhatsApp terminado en {4 dígitos}`; campo `Código`; botón `Confirmar pedido`; enlace-botón `Reenviar código (te quedan {n})`; `¿Tienes prisa? Escríbenos`; `No pudimos enviarte el código. Pide otro`; `Modo de pruebas: tu código es {codigo}`; `¡Pedido #{numero} confirmado!`; `Te avisaremos por WhatsApp cuando esté listo para recoger`; `Tu pedido expiró. Vuelve a hacerlo` + enlace `Ver el menú`; red: `No se pudo confirmar el pedido. Inténtalo de nuevo.`.
- **Art. 5:** `docs/context/http/pedidos.http`, glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`), `docs/context/architecture-map.md` y `docs/ONBOARDING.md` (variable nueva) en la tarea que cambia cada cosa; `.env.example` y `docker-compose.yml` con `WHATSAPP_MODO_PRUEBAS=false`.
- **Frontend:** sólo variables de tema; 1440 y 390 px; sin token; `encodeURIComponent` en los segmentos.

## Foco de revisión

1. **Dos códigos incorrectos simultáneos** sobre el mismo pedido: los intentos bajan de 3 a 1, nunca a 2 (T-03, T-05).
2. **Confirmar a los 14:59 mientras corre la expiración:** el pedido termina en un solo estado coherente con la respuesta; si gana la expiración, 409 `Tu pedido expiró…` (T-03, T-05, T-08).
3. **Reintento del registro tras perder la respuesta:** no genera ni envía otro código, no suma al límite por teléfono y no recibe 429 (T-04).
4. **Modo de pruebas apagado:** ninguna respuesta (registro, reenvío, consulta) ni log de error contiene el código (T-04, T-06, T-07).
5. **Id de un pedido de otra sucursal u otro restaurante** en confirmar, reenviar o consultar: 404 `Pedido no encontrado`, nunca 409 ni datos ajenos (T-05, T-06, T-07).

---

### T-01 [RF-01, RF-07, RF-08, RF-09, RF-10]: Código y verificación en el dominio

**Archivos:**
- Crear: `apps/api/src/Restaurante.Domain/Pedidos/CodigoVerificacion.cs`, `VerificacionPedido.cs`, `ResultadoVerificacion.cs`, `EnvioCodigo.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/CodigoVerificacionTests.cs`, `VerificacionPedidoTests.cs`

**Interfaces:**
- Produce `CodigoVerificacion`: `static string Generar()`, `static byte[] NuevaSal()`, `static byte[] Hash(string codigo, byte[] sal)`, `static bool Coincide(string codigo, byte[] sal, byte[] hash)`, `const int Longitud = 4`.
- Produce `VerificacionPedido : IEntidadDeSucursal` con `Id`, `RestauranteId`, `SucursalId`, `PedidoId`, `HashCodigo`, `Sal`, `GeneradoEn`, `VenceEn`, `IntentosRestantes`, `ReenviosRestantes`, `UltimoEnvioFallido`; `static VerificacionPedido Crear(Guid restauranteId, Guid sucursalId, Guid pedidoId, string codigo, DateTimeOffset ahora, DateTimeOffset limitePedido)`; `ResultadoVerificacion Verificar(string codigo, DateTimeOffset ahora)`; `void Renovar(string codigo, DateTimeOffset ahora, DateTimeOffset limitePedido)` (lanza `ReenviosAgotadosException` sin reenvíos); `void RegistrarEnvio(bool exito)`; `bool Agotado`; constantes `Intentos = 3`, `Reenvios = 3`, `Vigencia = 10 min`.
- Produce `ResultadoVerificacion` (`Correcto`, `Incorrecto` con `IntentosRestantes`, `Agotado`, `Vencido`).
- Produce `EnvioCodigo : IEntidadDeSucursal` (`Crear(restauranteId, sucursalId, pedidoId, telefono, enviadoEn, exito)`).

- [ ] **Paso 1: Pruebas que fallan** (xUnit):
  - `"016/RF-01: el código tiene 4 dígitos con ceros a la izquierda"` (1 000 generaciones: longitud 4, sólo dígitos);
  - `"016/RF-01: el hash depende de la sal y coincide sólo con el mismo código"`;
  - `"016/RF-01: el código vence a los 10 minutos sin pasar del límite del pedido"` (generado a los 12 min del pedido → vence a los 15);
  - `"016/RF-07: un código incorrecto descuenta un intento y el tercero lo agota"` (Incorrecto 2, Incorrecto 1, Agotado; después, el correcto da `Agotado`);
  - `"016/RF-08: un código vencido no descuenta intentos"` (a los 10 min y 1 s → `Vencido`, intentos siguen en 3);
  - `"016/RF-09: renovar invalida el código anterior y reinicia intentos y vencimiento"`;
  - `"016/RF-10: hay 3 reenvíos y uno tras un envío fallido no se descuenta"` (`RegistrarEnvio(false)` → el siguiente `Renovar` deja `ReenviosRestantes` igual; al agotar, `ReenviosAgotadosException`).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~016/"` → no compila.
- [ ] **Paso 3:** implementar; `Renovar` descuenta un reenvío salvo `UltimoEnvioFallido`, que se limpia en cada `RegistrarEnvio(true)`.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): código y verificación del pedido en el dominio (T-01)"`.

### T-02 [RF-05, RF-12, RF-13]: Transiciones del pedido

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/Pedidos/Pedido.cs`
- Crear: `apps/api/src/Restaurante.Domain/Pedidos/TransicionInvalidaException.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/PedidoTransicionesTests.cs`

**Interfaces:**
- Produce en `Pedido`: `static readonly TimeSpan PlazoConfirmacion = 15 min`; `DateTimeOffset LimiteConfirmacion => CreadoEn + PlazoConfirmacion`; `bool VencioConfirmacion(DateTimeOffset ahora)` (`ahora > LimiteConfirmacion`); `void Confirmar()` (`PendienteConfirmacion` → `Confirmada`; en `Confirmada` no hace nada; otro estado → `TransicionInvalidaException`); `void Expirar()` (sólo desde `PendienteConfirmacion`); `EstadoPedido EstadoEfectivo(DateTimeOffset ahora)` (`Expirada` si sigue pendiente y venció).

- [ ] **Paso 1: Pruebas que fallan:** `"016/RF-05: confirmar un pedido pendiente lo deja Confirmada y repetirlo no cambia nada"`; `"016/RF-12: expirar sólo desde PendienteConfirmacion"` (Theory sobre los 7 estados); `"016/RF-13: el pedido vence estrictamente después de 15 minutos"` (15:00 → no; 15:00.001 → sí) y `"016/RF-13: el estado efectivo de un pendiente vencido es Expirada"`.
- [ ] **Paso 2:** filtro `016/` → no compila.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS (Domain completo, incluidas las pruebas de la 015).
- [ ] **Paso 5:** `git commit -m "feat(016): transiciones de confirmación y expiración del pedido (T-02)"`.

### T-03 [RF-11, RF-12]: Persistencia de la verificación, envíos y expiración

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IVerificacionPedidoRepository.cs`; `apps/api/src/Restaurante.Infrastructure/Persistencia/VerificacionPedidoConfiguration.cs`, `EnvioCodigoConfiguration.cs`, `VerificacionPedidoRepository.cs`; migración `VerificacionPedidos`
- Modificar: `PedidoConfiguration.cs` (`xmin`), `PedidoRepository.cs`, `IPedidoRepository.cs`, `RestauranteDbContext` (DbSets y filtros), registro de DI de Infrastructure
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Persistencia/VerificacionPedidoRepositoryTests.cs`, `PedidoRepositoryExpiracionTests.cs`

**Interfaces:**
- Produce `IVerificacionPedidoRepository`: `Task<VerificacionPedido?> ObtenerPorPedidoAsync(Guid pedidoId, CancellationToken ct)` (con seguimiento); `void Agregar(VerificacionPedido v)`; `void RegistrarEnvio(EnvioCodigo envio)`; `Task<int> ContarEnviosRecientesAsync(string telefono, DateTimeOffset desde, CancellationToken ct)` (sólo `exito = true`, del restaurante del contexto); `Task GuardarCambiosAsync(CancellationToken ct)` (lanza `ConflictoConcurrenciaException`, nueva en `Application/Comun/Excepciones`, ante `DbUpdateConcurrencyException`); `void Recargar()` (descarta el seguimiento para volver a leer).
- Produce en `IPedidoRepository`: `Task<Pedido?> ObtenerPorIdAsync(Guid id, CancellationToken ct)` (con seguimiento, filtrado por restaurante y sucursal del contexto); `Task<int> ExpirarPendientesAsync(DateTimeOffset limite, CancellationToken ct)` (`ExecuteUpdate` con `IgnoreQueryFilters()`, `estado = PendienteConfirmacion`, `canal = Web`, `creado_en < limite`).

- [ ] **Paso 1: Pruebas que fallan** (integración):
  - `"016/RNF-02: dos intentos simultáneos descuentan dos"` (dos `DbContext`, el segundo guardado lanza `ConflictoConcurrenciaException`; tras recargar y repetir, `IntentosRestantes = 1`);
  - `"016/RF-11: cuenta sólo los envíos con éxito de la última hora del restaurante"` (envíos de hace 59 y 61 min, uno fallido, uno de otro restaurante → 1);
  - `"016/RF-12: expira sólo los pedidos web pendientes de más de 15 minutos de todos los restaurantes"` (dos restaurantes; uno confirmado y uno de 14 min quedan igual);
  - `"016/RNF-03: la verificación de otro restaurante no se encuentra"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~016/"` → no compila.
- [ ] **Paso 3:** implementar; migración con `verificaciones_pedido` (FK única a `pedidos`, cascade) y `envios_codigo` (índice `(restaurante_id, telefono, enviado_en)`); `xmin` con `UseXminAsConcurrencyToken()` o `IsRowVersion()` de Npgsql.
- [ ] **Paso 4:** PASS (Infrastructure completo, incluidas las pruebas de la 015).
- [ ] **Paso 5:** `git commit -m "feat(016): persistencia de la verificación y expiración de pedidos (T-03)"`.

### T-04 [RF-01, RF-02, RF-03, RF-04, RF-11]: Envío del código al registrar

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Abstracciones/IEnviadorWhatsApp.cs`; `Application/Features/Pedidos/Verificacion/OpcionesVerificacion.cs`, `MensajeCodigo.cs`, `ServicioCodigoPedido.cs`, `MensajesVerificacion.cs`; `Application/Comun/Excepciones/DemasiadasSolicitudesException.cs`; `Infrastructure/WhatsApp/EnviadorWhatsAppRegistro.cs`
- Modificar: `RegistrarPedidoWebHandler.cs`, `PedidoRegistradoDto.cs`, `FiltroExcepciones.cs` (429), `ConfiguracionEntorno.cs` y `Program.cs`/DI (`WHATSAPP_MODO_PRUEBAS`), `FabricaApi` (doble `EnviadorWhatsAppPrueba` que guarda los mensajes y puede fallar o lanzar; `AjustarModoPruebas`), `.env.example`, `docker-compose.yml`, `docs/context/http/pedidos.http`, `docs/ONBOARDING.md`, glosarios
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/RegistrarPedidoWebCodigoTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/RegistroPedidoCodigoTests.cs`

**Interfaces:**
- Produce `IEnviadorWhatsApp.EnviarAsync(string numeroSucursal, string telefonoCliente, string texto, CancellationToken ct) → Task<bool>`.
- Produce `ServicioCodigoPedido`: `Task<bool> EnviarAsync(Pedido pedido, string codigo, VerificacionPedido verificacion, CancellationToken ct)`: compone el mensaje, envía desde `Sucursal.WhatsApp`, convierte una excepción en `false` y la registra en el log (sin el código), añade `EnvioCodigo`, llama a `verificacion.RegistrarEnvio(exito)` y guarda (un `ConflictoConcurrenciaException` aquí se registra y se ignora). También `Task ComprobarLimiteAsync(string telefono, DateTimeOffset ahora, CancellationToken ct)`, que lanza `DemasiadasSolicitudesException` con ≥ 5.
- Produce `PedidoRegistradoDto(Guid Id, int Numero, string Estado, decimal Total, bool CodigoEnviado, string? CodigoPrueba)`.

- [ ] **Paso 1: Pruebas que fallan:**
  - Application: `"016/RF-01: el registro envía el código desde el WhatsApp de la sucursal con el texto exacto"`; `"016/RF-02: una clave repetida no genera ni envía otro código"`; `"016/RF-03: si el envío falla o lanza, el pedido queda registrado con codigoEnviado false"`; `"016/RF-04: codigoPrueba sólo con el modo de pruebas"`; `"016/RF-11: con 5 envíos en la última hora el registro responde 429 sin registrar"` y `"016/RF-11: un reintento idempotente no recibe 429"` (Foco 3).
  - WebApi: `"016/RF-01: el 201 trae codigoEnviado y el enviador recibió el código"`; `"016/RF-04: con el modo apagado el JSON no tiene codigoPrueba"` (Foco 4); `"016/RF-11: 429 con el mensaje exacto"`.
- [ ] **Paso 2:** `dotnet test apps/api --filter "DisplayName~016/&Category!=Integracion"` → FAIL.
- [ ] **Paso 3:** implementar con el orden de "Restricciones globales"; la verificación se crea dentro de la transacción del registro; el envío, después; la respuesta idempotente lleva `CodigoEnviado = !verificacion.UltimoEnvioFallido` (o `false` si no hay verificación) y `CodigoPrueba = null`. `EnviadorWhatsAppRegistro` escribe un log `Information` con sucursal, teléfono y texto, y devuelve `true`.
- [ ] **Paso 4:** PASS; pruebas de la 015 en verde.
- [ ] **Paso 5:** `git commit -m "feat(016): envío del código al registrar el pedido (T-04)"`.

### T-05 [RF-05, RF-06, RF-07, RF-08, RF-13, RF-14]: Confirmar con el código

**Archivos:**
- Crear: `Application/Features/Pedidos/ConfirmarPedidoWeb/ConfirmarPedidoWebCommand.cs`, `ValidadorConfirmarPedidoWeb.cs`, `ConfirmarPedidoWebHandler.cs`, `PedidoConfirmadoDto.cs`; `Application/Comun/Excepciones/CodigoIncorrectoException.cs` (→ 400 en `codigo` con extensión `intentosRestantes`)
- Modificar: `PedidosPublicosController.cs` (`POST pedidos/{id}/confirmacion`), `FiltroExcepciones.cs`, `docs/context/http/pedidos.http`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/ConfirmarPedidoWebTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/ConfirmarPedidoTests.cs`

**Interfaces:**
- Consume T-01 a T-04.
- Produce `ConfirmarPedidoWebCommand(Guid PedidoId, string? Codigo) → PedidoConfirmadoDto(int Numero, string Estado)`.
- Orden del handler: pedido (404) → `Confirmada` → 200 → otro estado que no sea pendiente → 409 → `VencioConfirmacion` → `Expirar()`, guardar, 409 → sin verificación → 409 `Pide un código nuevo` → `Verificar` → `Correcto`: `Confirmar()` y guardar pedido y verificación juntos; `Incorrecto`/`Agotado`: guardar y 400; `Vencido`: 409. Ante `ConflictoConcurrenciaException`: `Recargar()` y repetir, hasta 3 veces; luego 409 `Inténtalo de nuevo`.

- [ ] **Paso 1: Pruebas que fallan:**
  - Application: `"016/RF-05: el código correcto confirma y repetirlo devuelve 200"`; `"016/RF-07: tres incorrectos agotan el código y después responde Pide un código nuevo"`; `"016/RF-08: código vencido no descuenta"`; `"016/RF-13: confirmar un pedido vencido lo expira y responde 409"`; `"016/RF-13: si la expiración gana la carrera responde Tu pedido expiró"` (doble del repositorio que lanza un conflicto y al recargar ve `Expirada`) (Foco 2).
  - WebApi: `"016/RF-06: un código que no es de 4 dígitos responde 400 sin contar intento"` (`"12a4"`, `"123"`, `null`); `"016/RF-07: 400 con intentosRestantes"`; `"016/RF-14: un pedido de otra sucursal o restaurante responde 404"` (Foco 5).
- [ ] **Paso 2:** filtro `016/&Category!=Integracion` → FAIL.
- [ ] **Paso 3:** implementar; `.http` con el ejemplo.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): confirmación del pedido con el código (T-05)"`.

### T-06 [RF-04, RF-09, RF-10, RF-11, RF-13, RF-14]: Pedir otro código

**Archivos:**
- Crear: `Application/Features/Pedidos/ReenviarCodigoPedido/ReenviarCodigoPedidoCommand.cs`, `ReenviarCodigoPedidoHandler.cs`, `CodigoReenviadoDto.cs`
- Modificar: `PedidosPublicosController.cs` (`POST pedidos/{id}/codigo`), `FiltroExcepciones.cs` (`ReenviosAgotadosException` → 409), `docs/context/http/pedidos.http`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/ReenviarCodigoPedidoTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/ReenviarCodigoTests.cs`

**Interfaces:**
- Produce `ReenviarCodigoPedidoCommand(Guid PedidoId) → CodigoReenviadoDto(int ReenviosRestantes, DateTimeOffset VenceEn, bool CodigoEnviado, string? CodigoPrueba)`.
- Orden: pedido (404) → estado/vencimiento (409, como T-05) → límite por teléfono (429) → sin verificación: `Crear` (sin descontar) / con verificación: `Renovar` (409 si `ReenviosAgotadosException`) → guardar → `ServicioCodigoPedido.EnviarAsync`.

- [ ] **Paso 1: Pruebas que fallan:** `"016/RF-09: reenviar invalida el código anterior y el nuevo confirma"`; `"016/RF-10: el cuarto reenvío responde 409"` y `"016/RF-10: un reenvío cuyo envío falla no se descuenta"`; `"016/RF-11: el reenvío respeta el límite por teléfono"`; `"016/RF-13: reenviar en un pedido expirado responde 409"`; `"016/RF-04: el reenvío trae codigoPrueba sólo con el modo de pruebas"` (Foco 4); `"016/RF-14: reenviar un pedido ajeno responde 404"`; `"016/RF-09: un pedido de la 015 sin verificación recibe su primer código sin descontar"`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): reenvío del código del pedido (T-06)"`.

### T-07 [RF-14, RF-15]: Consulta pública del pedido

**Archivos:**
- Crear: `Application/Features/Pedidos/ObtenerPedidoPublico/ObtenerPedidoPublicoQuery.cs`, `ObtenerPedidoPublicoHandler.cs`, `PedidoPublicoDto.cs`
- Modificar: `PedidosPublicosController.cs` (`GET pedidos/{id}`; el 201 del registro gana `Location` a esta ruta), `docs/context/http/pedidos.http`
- Test: `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/ConsultaPedidoTests.cs`

**Interfaces:**
- Produce `PedidoPublicoDto(int Numero, string Estado, decimal Total, string TelefonoTerminacion, VerificacionPublicaDto? Verificacion)` y `VerificacionPublicaDto(DateTimeOffset VenceEn, int IntentosRestantes, int ReenviosRestantes, bool UltimoEnvioFallido)`; `Estado` = `EstadoEfectivo(ahora)` sin escribir; `Verificacion` sólo si el estado efectivo es `PendienteConfirmacion`.

- [ ] **Paso 1: Pruebas que fallan:** `"016/RF-15: la consulta devuelve número, estado, total y los 4 últimos dígitos"` (el JSON no contiene el nombre, el teléfono completo, el hash ni la sal); `"016/RF-15: un pendiente de más de 15 minutos se ve Expirada sin verificación"`; `"016/RF-14: consultar un pedido ajeno responde 404"`.
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): consulta pública del pedido (T-07)"`.

### T-08 [RF-12]: Expiración en segundo plano

**Archivos:**
- Crear: `Application/Features/Pedidos/ExpirarPedidosPendientes/ExpirarPedidosPendientesCommand.cs`, `ExpirarPedidosPendientesHandler.cs`; `apps/api/src/Restaurante.WebApi/Servicios/ServicioExpiracionPedidos.cs`
- Modificar: registro en `Program.cs`/DI (desactivable en `FabricaApi` para que las pruebas lo invoquen a mano), `docs/context/architecture-map.md`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/ExpirarPedidosPendientesTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/ExpiracionPedidosTests.cs`

**Interfaces:**
- Produce `ExpirarPedidosPendientesCommand → int` (`limite = reloj.Ahora − Pedido.PlazoConfirmacion`).
- `ServicioExpiracionPedidos`: `PeriodicTimer` de 60 s; en cada vuelta crea un ámbito, envía el comando y registra cuántos expiró; una excepción se registra y no detiene el servicio.

- [ ] **Paso 1: Pruebas que fallan:** `"016/RF-12: el comando expira los pendientes vencidos y no los confirmados"`; `"016/RF-12: una vuelta del servicio que falla no lo detiene"`; `"016/RF-12: tras expirar, confirmar responde Tu pedido expiró"` (WebApi, reloj de prueba).
- [ ] **Paso 2:** FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS; `dotnet test apps/api` completo, con la integración, en verde.
- [ ] **Paso 5:** `git commit -m "feat(016): expiración de pedidos sin confirmar (T-08)"`.

### T-09 [RF-15, RF-17]: Cliente de confirmación en el navegador

**Archivos:**
- Modificar: `apps/web/src/publico/apiPedidos.ts` (+ `.test.ts`)

**Interfaces:**
- Produce `obtenerPedido(slug, sucursal, id) → Promise<PedidoPublico>`; `confirmarPedido(slug, sucursal, id, codigo) → Promise<{ numero, estado }>`; `reenviarCodigo(slug, sucursal, id) → Promise<CodigoReenviado>`; `PedidoRegistrado` gana `codigoEnviado: boolean` y `codigoPrueba?: string`; `intentosRestantes(error: ErrorApi) → number | null` (de `extensiones`).

- [ ] **Paso 1: Pruebas que fallan** (Vitest): `"016/RF-15: obtenerPedido usa la ruta del pedido y no envía token"`; `"016/RF-17: confirmarPedido expone intentosRestantes del 400"`; `"016/RF-17: reenviarCodigo devuelve codigoPrueba si viene"`.
- [ ] **Paso 2:** `(cd apps/web && npx vitest run src/publico)` → FAIL.
- [ ] **Paso 3:** implementar.
- [ ] **Paso 4:** PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): cliente de confirmación del pedido (T-09)"`.

### T-10 [RF-16, RF-18]: Pantalla de confirmación
UI: sí

**Archivos:**
- Crear: `apps/web/src/publico/ConfirmarPedidoPagina.tsx` (+ `.module.css`, `.test.tsx`), `apps/web/e2e/apiSimuladaConfirmacion.ts`, `apps/web/e2e/confirmacionPedido.spec.ts`
- Modificar: `apps/web/src/App.tsx` (ruta `s/:sucursal/pedido/:pedido/confirmar`), `PedidoPagina.tsx` (al registrar: vaciar el carrito y `navigate(…/confirmar, { state: { codigoEnviado, codigoPrueba } })`), `apps/web/e2e/registroPedido.spec.ts` (las pruebas de éxito de la 015 pasan a esperar la nueva pantalla, en el commit de las pruebas)

**Interfaces:**
- Consume T-09; directorio (008) para el WhatsApp de la sucursal.
- Produce `simularConfirmacion(page, slug, sucursal, id, { consulta, confirmaciones, reenvios })` (colas de respuestas; registra cuerpos).

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas):**
  - `test("016/RF-16: tras registrar va a la confirmación con número, total y terminación del teléfono")`;
  - `test("016/RF-16: recargar la página conserva el estado del pedido")`;
  - `test("016/RF-18: el código correcto muestra Pedido confirmado sin campo de código")`;
  - `test("016/RF-18: un pedido expirado lo explica y ofrece Ver el menú")`.
  - Vitest `ConfirmarPedidoPagina.test.tsx`: `"016/RF-16: el campo Código es numérico con autocompletado de un solo uso"`.
- [ ] **Paso 2:** `(cd apps/web && npx playwright test e2e/confirmacionPedido.spec.ts e2e/registroPedido.spec.ts)` → FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop (`/implementar`).
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): pantalla de confirmación del pedido (T-10)"`.

### T-11 [RF-17]: Errores, reenvío y modo de pruebas en la pantalla
UI: sí

**Archivos:**
- Modificar: `ConfirmarPedidoPagina.tsx`, `apps/web/e2e/confirmacionPedido.spec.ts`; `docs/context/architecture-map.md`

**Interfaces:**
- Consume T-09, T-10.

- [ ] **Paso 1: Pruebas Playwright que fallan (commit solas):**
  - `test("016/RF-17: un código incorrecto muestra los intentos restantes junto al campo")`;
  - `test("016/RF-17: vencido o agotado pide un código nuevo y Reenviar lo renueva")`;
  - `test("016/RF-17: sin reenvíos o con 429 se muestra el mensaje del servidor")`;
  - `test("016/RF-17: si el envío falló se ofrece pedir otro")`;
  - `test("016/RF-17: en modo de pruebas se muestra el código")`;
  - `test("016/RF-17: un error de red no pierde lo escrito")`.
- [ ] **Paso 2:** FAIL; commit de las pruebas solas.
- [ ] **Paso 3:** Ralph Loop.
- [ ] **Paso 4:** PASS en `escritorio` y `movil`; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "feat(016): errores, reenvío y modo de pruebas en la confirmación (T-11)"`.

### T-12 [RF-01, RF-05, RF-16]: Prueba de punta a punta de la confirmación

**Archivos:**
- Crear: `apps/web/e2e-stack/confirmacionPedido.spec.ts`
- Modificar: `apps/web/e2e-stack/registroPedido.spec.ts` (si su aserción final cambia con la nueva pantalla); `docs/ONBOARDING.md` (la aceptación final necesita `WHATSAPP_MODO_PRUEBAS=true` en el servidor)

**Interfaces:**
- Consume el arranque de `e2e-stack/registroPedido.spec.ts` (015); restaurante `e2e-conf-<marca de tiempo>`; `ADMIN_USERNAME`/`ADMIN_PASSWORD` con `"Exporta ADMIN_USERNAME y ADMIN_PASSWORD (.env)"`.

- [ ] **Paso 1: Prueba que falla:** `test("016/RF-05: el cliente confirma su pedido con el código de WhatsApp")`. El cliente registra un pedido y lee el código del aviso `Modo de pruebas: tu código es ….`. Escribe un código distinto y ve `Te quedan 2 intentos`. Escribe el correcto y ve `¡Pedido #1 confirmado!`. Si el aviso de modo de pruebas no aparece, la prueba falla con `"Activa WHATSAPP_MODO_PRUEBAS=true en la API"`.
- [ ] **Paso 2:** validarla contra un sistema real local con `WHATSAPP_MODO_PRUEBAS=true` (postgres en contenedor, API con `dotnet run`, Vite) → FAIL antes de implementar todo.
- [ ] **Paso 3:** ajustar sólo si revela un fallo real.
- [ ] **Paso 4:** PASS; suite `e2e-stack` completa → PASS; `comando_test` → PASS.
- [ ] **Paso 5:** `git commit -m "test(016): prueba de punta a punta de la confirmación (T-12)"`.
