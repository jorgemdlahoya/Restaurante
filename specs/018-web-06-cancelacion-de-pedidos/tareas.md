---
feature: 018-web-06-cancelacion-de-pedidos
estado: borrador
---
# Tareas: WEB-06: Cancelación de Pedidos

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra
> con `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los
> pasos usan casillas (`- [ ]`).

**Objetivo:** Caja cancela pedidos `Confirmada`/`EnPreparacion` con un motivo de lista fija (aviso por WhatsApp al
cliente y salida de los tableros en tiempo real) y el cliente cancela su pedido web pendiente desde la página de
confirmación.

**Arquitectura:**
- Domain `Pedidos/`: `Pedido` gana `CanceladoEn`, `CanceladoPorUsuarioId`, `MotivoCancelacion`,
  `CancelarEnCaja(...)`, `CancelarPorCliente(...)` y la constante `MotivoCanceladoPorCliente`.
- Application:
  - `Features/Tablero/Cancelacion/`: `MotivoCancelacion` (+ textos), `CancelarPedidoCajaCommand` / validador /
    handler, `CancelacionPedidoDto`; `AccionTablero` extrae `AplicarAsync`.
  - `Features/Pedidos/CancelarPedidoCliente/`: command, validador y handler; `PedidoPorConfirmar.ExigirPendienteAsync`
    gana el mensaje opcional; `MensajesVerificacion.NoSePuedeCancelar`.
- Infrastructure: tres columnas en `pedidos`, migración `AgregarCancelacionPedido`.
- WebApi: `POST …/tablero/pedidos/{id}/cancelacion` (Caja) y `POST …/pedidos/{id}/cancelacion` (público).
- Frontend: `tablero/DialogoCancelacion.tsx`, `PedidoCaja`, `TableroCajaPagina`, `presentacion.ts`, `apiTablero.ts`;
  `publico/ConfirmarPedidoPagina.tsx`, `apiPedidos.ts`.

**Stack:** .NET 10, MediatR 12.x, FluentValidation, EF Core + Npgsql, xUnit, Testcontainers; React + TypeScript +
Vite, TanStack Query, Vitest + Testing Library, Playwright 1.49. Sin dependencias nuevas.

**Spec:** `specs/018-web-06-cancelacion-de-pedidos/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Base de patrones:
- 016: `Pedido.Confirmar()`, `PedidoPorConfirmar`, `MensajesVerificacion`, `ServicioCodigoPedido` (envío por
  WhatsApp con `sucursal.WhatsApp`), `PedidosPublicosController`, `ConfirmarPedidoPagina`,
  `e2e/apiSimuladaConfirmacion.ts`, `e2e/confirmacionPedido.spec.ts`, `e2e-stack/arranquePedido.ts`.
- 017: `AccionTablero`, `MarcarPagadoCommand` (patrón de command de tablero), `TableroController`
  (`[RequiereRol]`), `tests/…/Tablero/AccionesTableroTests.cs`, `DialogoCobro`, `PedidoCaja`, `TableroCajaPagina`,
  `e2e/apiSimuladaTablero.ts`, `e2e/hubSimulado.ts`, `e2e/tableroCaja.spec.ts`, `e2e-stack/tablero.spec.ts`.

## Restricciones globales

- **Nombres de las pruebas:** `018/RF-NN: …` (o `018/RNF-NN: …`) en xUnit (`DisplayName`), Vitest y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`. Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir archivos con python inline: Write/Edit con rutas absolutas y `git -C`. Migración desde `apps/api`: `dotnet tool run dotnet-ef -- migrations add AgregarCancelacionPedido --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **Rutas HTTP:**
  - Caja: `POST api/r/{slug}/s/{sucursal}/tablero/pedidos/{id:guid}/cancelacion`, `[RequiereRol(AdministradorGeneral, AdministradorSucursal, Cajero)]`, cuerpo `{ "motivo": "IngredienteAgotado" | "PedidoCliente" | "Duplicado" | "SucursalNoAtiende" | "Otro", "detalle": string | null }` → 200 `{ id, estado, pagado, avisoEnviado }`.
  - Cliente: `POST api/r/{slug}/s/{sucursal}/pedidos/{id:guid}/cancelacion`, anónimo, sin cuerpo → 200 con el mismo DTO que `GET pedidos/{id:guid}`.
- **Textos de motivo (exactos):** `IngredienteAgotado` → `Se agotó un ingrediente`; `PedidoCliente` → `El cliente lo pidió`; `Duplicado` → `Pedido duplicado`; `SucursalNoAtiende` → `La sucursal no puede atenderlo`; `Otro` → `Otro` en la pantalla y el `detalle` recortado (1–200) como motivo guardado. Cliente: `Cancelado por el cliente`.
- **WhatsApp (exacto):** `Tu pedido #{numero} fue cancelado. Motivo: {motivo}.`
- **Mensajes del servidor (exactos, en `detail`):**
  - 400 (`title` `Solicitud inválida`): `El pedido no se puede pasar de {estado visible} a Cancelada`; errores del validador;
  - 409 (`title` `Conflicto`): `El pedido cambió. Actualiza el tablero`, `Tu pedido expiró. Vuelve a hacerlo`, `Este pedido ya no se puede cancelar`, `Este pedido ya no se puede confirmar`, `Inténtalo de nuevo`;
  - 404: `Pedido no encontrado`.
- **Textos de pantalla (exactos):**
  - Caja: botón `Cancelar`; diálogo `Cancelar el pedido #{numero}`, campo `Escribe el motivo`, aviso `⚠ Este pedido ya se cobró: devuelve {total} al cliente.`, botones `Volver` y `Sí, cancelar pedido` (`Cancelando…` mientras envía); avisos `Pedido #{numero} cancelado. Se avisó al cliente.` y `Pedido #{numero} cancelado. No se pudo avisar al cliente: llámale al {telefono}.`, botón `✕` con `aria-label` `Cerrar aviso`.
  - Cliente: botón `Cancelar pedido`; pregunta `¿Seguro que quieres cancelar el pedido #{numero}?`, botones `Sí, cancelar` y `Volver`; encabezado `Pedido #{numero} cancelado`.
- **Total con formato de moneda:** `formatearPrecio` de `apps/web/src/menu/precio.ts`.
- **Registros (Art. 1.5, RNF-02):** ningún log ni aviso en tiempo real lleva nombre, teléfono, motivo ni texto del WhatsApp; sólo el id del pedido.
- **Art. 5:** `docs/context/http/tablero.http` y `docs/context/http/pedidos.http`, glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`: "cancelación", "motivo de cancelación") y `docs/context/architecture-map.md` en la tarea que cambia cada cosa.
- **Frontend:** sólo variables de tema; botones ≥ 44 px de alto; pruebas en los proyectos `escritorio` (1440) y `movil` (390); `encodeURIComponent` en los segmentos.

## Foco de revisión

1. **El cliente cancela mientras la expiración automática marca su pedido** (`ExecuteUpdate` sin pasar por el agregado): el pedido queda `Expirada` o `Cancelada`, nunca mezclado, y el perdedor recibe 409 (T-05).
2. **Dos cajeros cancelan el mismo pedido a la vez:** uno recibe 200 y el otro 400 `… de Cancelada a Cancelada` o 409; un solo WhatsApp sale (T-03, T-05).
3. **El cajero cancela justo cuando Cocina marca "Lista":** si gana "Lista", la cancelación da 400 y el pedido sigue en Caja (T-03).
4. **El WhatsApp lanza una excepción** (proveedor caído): el pedido queda cancelado, la respuesta es 200 con `avisoEnviado: false` y Caja ve el teléfono (T-03, T-07).
5. **Texto "Otro" con espacios a los lados o de exactamente 200 caracteres:** se recorta y se acepta; 201 se rechaza (T-03).

---

### T-01 [RF-04, RF-05, RF-15, RF-16, RF-18]: Cancelación en el dominio

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/Pedidos/Pedido.cs`
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/PedidoCancelacionTests.cs`

**Interfaces:**
- Produce en `Pedido`: `DateTimeOffset? CanceladoEn`, `Guid? CanceladoPorUsuarioId`, `string? MotivoCancelacion`, `const string MotivoCanceladoPorCliente = "Cancelado por el cliente"`, `void CancelarEnCaja(string motivo, Guid usuarioId, DateTimeOffset ahora)`, `void CancelarPorCliente(DateTimeOffset ahora)` (reglas del componente "Pedido (ampliado)" del diseño).

- [ ] **Paso 1: Pruebas que fallan** (xUnit):
  - `"018/RF-04: cancelar en caja desde Nuevo o En preparación deja Cancelada con fecha, usuario y motivo"` (Theory con los dos estados);
  - `"018/RF-04: cancelar en caja un pedido pagado conserva Pagado y PagadoEn"`;
  - `"018/RF-05: cancelar en caja desde un estado no cancelable lanza y no cambia nada"` (Theory: `ListaParaEntrega`, `Entregada`, `Cancelada`, `Expirada`, `PendienteConfirmacion`; p. ej. `El pedido no se puede pasar de Lista para entregar a Cancelada`);
  - `"018/RF-04: cancelar en caja con motivo vacío o de más de 200 caracteres lanza ArgumentException"`;
  - `"018/RF-15: el cliente cancela su pedido pendiente vigente: Cancelada, sin usuario y Cancelado por el cliente"`;
  - `"018/RF-16: el cliente no puede cancelar un pedido confirmado ni uno pendiente vencido"`;
  - `"018/RF-18: confirmar un pedido cancelado lanza y no cambia nada"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~018/"` → no compila.
- [ ] **Paso 3:** implementar siguiendo el patrón de `MarcarPagado` y `Entregar` (`TransicionInvalidaException(Estado, EstadoPedido.Cancelada)`).
- [ ] **Paso 4:** PASS (Domain completo, incluidas 015–017).
- [ ] **Paso 5:** `git commit -m "feat(018): cancelación de pedidos en el dominio (T-01)"`.

### T-02 [RF-04, RF-15]: Persistencia de la cancelación

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Infrastructure/Persistencia/Configuraciones/PedidoConfiguration.cs` (o donde esté la configuración de `Pedido`)
- Crear: migración `AgregarCancelacionPedido` (+ `Designer`, snapshot actualizado)
- Test: `apps/api/tests/Restaurante.Infrastructure.Tests/Pedidos/PedidoCancelacionPersistenciaTests.cs`

**Interfaces:**
- Consume T-01. Produce las columnas `cancelado_en` (`timestamptz` nula), `cancelado_por_usuario_id` (`uuid` nula, sin FK) y `motivo_cancelacion` (`varchar(200)` nula).

- [ ] **Paso 1: Pruebas que fallan** (integración PostgreSQL):
  - `"018/RF-04: un pedido cancelado en caja se guarda y se lee con fecha, usuario, motivo y pago"`;
  - `"018/RF-15: un pedido cancelado por el cliente se guarda con usuario nulo"`;
  - `"018/RF-04: la migración deja nulas las columnas de cancelación de los pedidos existentes"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~018/"` → FAIL.
- [ ] **Paso 3:** configurar las tres columnas y generar la migración con el comando de las restricciones globales; revisar que sólo añade columnas.
- [ ] **Paso 4:** PASS (Infrastructure completo).
- [ ] **Paso 5:** `git commit -m "feat(018): persistencia de la cancelación (T-02)"`.

### T-03 [RF-04, RF-05, RF-06, RF-08, RF-09, RF-10, RF-11]: Cancelación desde Caja en Application

Cubre también: RNF-02, RNF-03, RNF-05.

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Tablero/Cancelacion/MotivoCancelacion.cs`, `TextosMotivoCancelacion.cs`, `CancelarPedidoCajaCommand.cs`, `CancelarPedidoCajaValidator.cs`, `CancelarPedidoCajaHandler.cs`, `CancelacionPedidoDto.cs`
- Modificar: `apps/api/src/Restaurante.Application/Features/Tablero/Acciones/AccionTablero.cs`
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Tablero/CancelarPedidoCajaTests.cs`

**Interfaces:**
- Consume T-01; `IUsuarioActual.Id`, `TimeProvider`, `IEnviadorWhatsApp.EnviarAsync(numeroSucursal, telefonoCliente, texto, ct)`, el acceso a la sucursal del pedido que usa `ServicioCodigoPedido`.
- Produce `enum MotivoCancelacion { IngredienteAgotado, PedidoCliente, Duplicado, SucursalNoAtiende, Otro }`, `TextosMotivoCancelacion.Texto(MotivoCancelacion, string? detalle) → string`, `record CancelarPedidoCajaCommand(Guid PedidoId, MotivoCancelacion? Motivo, string? Detalle) : IRequest<CancelacionPedidoDto>`, `record CancelacionPedidoDto(Guid Id, string Estado, bool Pagado, bool AvisoEnviado)`.
- Produce en `AccionTablero`: `Task<(Pedido Pedido, bool Cambio)> AplicarAsync(Guid pedidoId, Action<Pedido> transicion, CancellationToken ct)`; `EjecutarAsync` delega en él sin cambiar su comportamiento.

- [ ] **Paso 1: Pruebas que fallan** (xUnit con los dobles de `AccionesTableroTests`):
  - `"018/RF-06: el validador rechaza sin motivo, motivo fuera del enum, Otro vacío, Otro sólo espacios y Otro de 201 caracteres"`;
  - `"018/RF-06: el validador acepta cada motivo de lista y Otro de 200 caracteres con espacios a los lados"`;
  - `"018/RF-04: cancelar guarda Cancelada con el usuario actual, la hora y el texto del motivo y responde el DTO"`;
  - `"018/RF-10: se envía Tu pedido #7 fue cancelado. Motivo: Se agotó un ingrediente. desde el WhatsApp de la sucursal al teléfono del cliente y AvisoEnviado es true"`;
  - `"018/RF-10: con Otro el motivo del mensaje es el detalle recortado"`;
  - `"018/RF-11: si el envío devuelve false o lanza, el pedido queda cancelado y AvisoEnviado es false"` (comprobar que el log no contiene teléfono ni texto);
  - `"018/RF-09: tras cancelar se notifica Actualizado una vez con el id del pedido"`;
  - `"018/RF-05: cancelar un pedido Lista para entregar lanza TransicionInvalidaException y no envía nada"`;
  - `"018/RF-08: pedido inexistente lanza NoEncontradoException; dos conflictos seguidos lanzan ConflictoException"`;
  - `"018/RNF-05: si tras un conflicto el pedido ya está cancelado, se responde 400 y no se envía un segundo WhatsApp"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~018/"` → no compila.
- [ ] **Paso 3:** extraer `AplicarAsync` (las pruebas de la 017 deben seguir pasando sin cambios), implementar validador y handler; el envío sólo si `Cambio`.
- [ ] **Paso 4:** PASS (Application completo, incluidas las de la 017).
- [ ] **Paso 5:** `git commit -m "feat(018): cancelación desde Caja con aviso por WhatsApp (T-03)"`.

### T-04 [RF-15, RF-16, RF-18]: Cancelación del cliente en Application

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Pedidos/CancelarPedidoCliente/CancelarPedidoClienteCommand.cs`, `CancelarPedidoClienteValidator.cs`, `CancelarPedidoClienteHandler.cs`
- Modificar: `apps/api/src/Restaurante.Application/Features/Pedidos/Verificacion/PedidoPorConfirmar.cs` (parámetro opcional `string mensajeOtroEstado = MensajesVerificacion.NoSePuedeConfirmar`), `MensajesVerificacion.cs` (`NoSePuedeCancelar = "Este pedido ya no se puede cancelar"`)
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Pedidos/CancelarPedidoClienteTests.cs`

**Interfaces:**
- Consume T-01; `PedidoPorConfirmar.ObtenerAsync`, `ExigirPendienteAsync`, `ConRecargasAsync`; el DTO y el mapeo de `ObtenerPedidoPublico`.
- Produce `record CancelarPedidoClienteCommand(Guid PedidoId) : IRequest<{DTO de ObtenerPedidoPublico}>`.

- [ ] **Paso 1: Pruebas que fallan**:
  - `"018/RF-15: el cliente cancela su pedido pendiente: queda Cancelada, sin WhatsApp ni aviso al tablero, y responde el pedido"`;
  - `"018/RF-16: un pedido confirmado responde 409 Este pedido ya no se puede cancelar"`;
  - `"018/RF-16: un pedido pendiente vencido se expira y responde 409 Tu pedido expiró. Vuelve a hacerlo"`;
  - `"018/RF-16: un pedido inexistente responde 404"`;
  - `"018/RF-18: confirmar o reenviar el código de un pedido cancelado responde 409 Este pedido ya no se puede confirmar sin enviar WhatsApp"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~018/RF-1"` → no compila.
- [ ] **Paso 3:** implementar; las pruebas de la 016 siguen pasando con el mensaje por defecto.
- [ ] **Paso 4:** PASS (Application completo).
- [ ] **Paso 5:** `git commit -m "feat(018): cancelación del pedido por el cliente (T-04)"`.

### T-05 [RF-04, RF-05, RF-06, RF-07, RF-08, RF-15, RF-16]: Endpoints de cancelación

Cubre también: RNF-05.

**Archivos:**
- Modificar: `apps/api/src/Restaurante.WebApi/Controllers/TableroController.cs`, `PedidosPublicosController.cs`, `docs/context/http/tablero.http`, `docs/context/http/pedidos.http`, `docs/GLOSSARY.md`, `docs/context/glossary.md`, `docs/context/architecture-map.md`
- Test: `apps/api/tests/Restaurante.WebApi.Tests/Tablero/CancelacionTableroTests.cs`, `apps/api/tests/Restaurante.WebApi.Tests/Pedidos/CancelacionClienteTests.cs`

**Interfaces:**
- Consume T-03 y T-04. Produce las rutas de las restricciones globales; `motivo` se deserializa como texto del enum (uno desconocido → 400).

- [ ] **Paso 1: Pruebas que fallan** (integración, `FabricaApi` con PostgreSQL y el doble de WhatsApp):
  - `"018/RF-04: el cajero cancela un pedido En preparación: 200, columnas guardadas y pagado intacto"`;
  - `"018/RF-05: cancelar un pedido Lista para entregar responde 400 con el estado visible"`;
  - `"018/RF-06: Otro sin detalle o un motivo desconocido responde 400 Solicitud inválida"`;
  - `"018/RF-07: el cocinero recibe 403 y sin sesión 401"`;
  - `"018/RF-08: pedido de otra sucursal o sucursal sin acceso responde 404"`;
  - `"018/RF-15: el cliente cancela su pedido pendiente sin sesión: 200 Cancelada"`;
  - `"018/RF-16: el cliente no puede cancelar un pedido confirmado: 409"`;
  - `"018/RNF-05: la expiración masiva y la cancelación del cliente sobre el mismo pedido no dejan un estado mezclado ni dan 500"`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~018/"` → FAIL.
- [ ] **Paso 3:** añadir los dos endpoints con sus `ProducesResponseType` y la documentación del Art. 5.
- [ ] **Paso 4:** PASS (WebApi y Architecture completos).
- [ ] **Paso 5:** `git commit -m "feat(018): endpoints de cancelación de Caja y del cliente (T-05)"`.

### T-06 [RF-02, RF-04, RF-15]: Clientes del API y motivos en el frontend

**Archivos:**
- Modificar: `apps/web/src/tablero/apiTablero.ts`, `apps/web/src/tablero/presentacion.ts`, `apps/web/src/publico/apiPedidos.ts`
- Test: `apps/web/src/tablero/apiTablero.test.ts`, `apps/web/src/tablero/presentacion.test.ts`, `apps/web/src/publico/apiPedidos.test.ts`

**Interfaces:**
- Produce `type MotivoCancelacion = 'IngredienteAgotado' | 'PedidoCliente' | 'Duplicado' | 'SucursalNoAtiende' | 'Otro'`, `MOTIVOS_CANCELACION: { valor: MotivoCancelacion; texto: string }[]` (orden y textos de las restricciones globales), `cancelarPedido(token, slug, sucursal, id, { motivo, detalle }) → Promise<{ id, estado, pagado, avisoEnviado }>` en `apiTablero.ts`, y `cancelarPedido(slug, sucursal, id) → Promise<PedidoPublico>` en `apiPedidos.ts` (sin `Authorization`, como `confirmarPedido`).

- [ ] **Paso 1: Pruebas que fallan** (Vitest):
  - `"018/RF-02: MOTIVOS_CANCELACION tiene los cinco motivos en orden con sus textos"`;
  - `"018/RF-04: cancelarPedido del tablero hace POST a …/tablero/pedidos/{id}/cancelacion con el token y el cuerpo"`;
  - `"018/RF-15: cancelarPedido del cliente hace POST a …/pedidos/{id}/cancelacion sin token y devuelve el pedido"`.
- [ ] **Paso 2:** `npx vitest run src/tablero src/publico` (desde `apps/web`) → FAIL.
- [ ] **Paso 3:** implementar con `pedirApi` y `encodeURIComponent`, igual que las acciones existentes.
- [ ] **Paso 4:** PASS y `npx tsc -b`.
- [ ] **Paso 5:** `git commit -m "feat(018): clientes del API de cancelación (T-06)"`.

### T-07 [RF-01, RF-02, RF-03, RF-07, RF-09, RF-12, RF-13]: Cancelar desde la pantalla de Caja
UI: sí

Cubre también: RNF-04.

**Archivos:**
- Crear: `apps/web/src/tablero/DialogoCancelacion.tsx`, `DialogoCancelacion.module.css`, `DialogoCancelacion.test.tsx`; `apps/web/e2e/cancelacionCaja.spec.ts`
- Modificar: `apps/web/src/tablero/PedidoCaja.tsx` (+ test), `TableroCajaPagina.tsx` (+ test), `TableroPagina.module.css`; `apps/web/e2e/apiSimuladaTablero.ts` (acción `POST …/cancelacion`: aplica `Cancelada` al estado y responde `{ id, estado, pagado, avisoEnviado }`; opción `avisoEnviado` por defecto `true`; registra el cuerpo de la petición)

**Interfaces:**
- Consume T-06 y lo de la 017 (`simularTableroCaja`, `simularTableroCocina`, `simularHub`, `mensajeDeAccion`).
- Produce `DialogoCancelacion({ numero, total, pagado, enviando, onConfirmar(motivo, detalle), onVolver })`; `PedidoCaja` gana `onCancelado(numero: number, telefono: string, avisoEnviado: boolean)`.

- [ ] **Paso 1: Pruebas Playwright que fallan** (`e2e/cancelacionCaja.spec.ts`, con el ayudante simulado ampliado en el mismo commit), luego commit de las pruebas solas:
  - `"018/RF-01: Cancelar aparece en pedidos Nuevo y En preparación y no en Lista para entregar"`;
  - `"018/RF-02: el diálogo muestra los cinco motivos; Sí, cancelar pedido se habilita al elegir uno y con Otro sólo con texto"`;
  - `"018/RF-02: Volver cierra el diálogo sin enviar nada"`;
  - `"018/RF-12: cancelar con Otro envía motivo y detalle, muestra Se avisó al cliente y el pedido desaparece; ✕ cierra el aviso"`;
  - `"018/RF-03: en un pedido pagado el diálogo avisa de la devolución con el total"`;
  - `"018/RF-12: con avisoEnviado false el aviso pide llamar al teléfono del cliente"`;
  - `"018/RF-13: un 400 del servidor muestra el mensaje en el pedido y recarga el tablero"`;
  - `"018/RF-09: un aviso actualizado de un pedido cancelado en otra caja lo quita de Cocina sin recargar"`;
  - `"018/RF-07: en la vista Cocina no hay botón Cancelar"`.
- [ ] **Paso 2:** Vitest de `DialogoCancelacion` (motivos, campo con Otro, habilitado, aviso de pagado, Escape = Volver), de `PedidoCaja` (botón por estado) y de `TableroCajaPagina` (dos textos de aviso y cierre).
- [ ] **Paso 3 (Ralph Loop):** implementar hasta que las pruebas pasen sin tocar las de Playwright.
- [ ] **Paso 4:** `npx playwright test e2e/cancelacionCaja.spec.ts e2e/tableroCaja.spec.ts e2e/tableroCocina.spec.ts`, `npx vitest run` y `npx tsc -b` en verde.
- [ ] **Paso 5:** `git commit -m "feat(018): cancelar pedidos desde Caja (T-07)"`.

### T-08 [RF-14, RF-15, RF-16, RF-17]: Cancelar desde la página del cliente
UI: sí

Cubre también: RNF-04.

**Archivos:**
- Crear: `apps/web/e2e/cancelacionCliente.spec.ts`
- Modificar: `apps/web/src/publico/ConfirmarPedidoPagina.tsx` (+ `.module.css`, `.test.tsx`); `apps/web/e2e/apiSimuladaConfirmacion.ts` (respuesta configurable de `POST …/cancelacion`: pedido cancelado por defecto o error `{ status, title, detail }`); `apps/web/e2e/confirmacionPedido.spec.ts` (la prueba que carga un pedido `Cancelada` espera ahora `Pedido #N cancelado`, RF-17)

**Interfaces:**
- Consume T-06 (`cancelarPedido` del cliente) y `simularConfirmacion`, `pedidoPublico`, `consultaDe` de la 016.

- [ ] **Paso 1: Pruebas Playwright que fallan** (`e2e/cancelacionCliente.spec.ts` y el cambio en `confirmacionPedido.spec.ts`), luego commit de las pruebas solas:
  - `"018/RF-14: con el pedido pendiente aparece Cancelar pedido debajo de Reenviar código y pide confirmación; Volver no envía nada"`;
  - `"018/RF-15: Sí, cancelar envía la cancelación sin token y muestra Pedido #N cancelado sin código ni botones"`;
  - `"018/RF-16: un 409 muestra el mensaje y vuelve a pedir el pedido para mostrar su estado real"`;
  - `"018/RF-17: abrir el enlace de un pedido cancelado muestra Pedido #N cancelado"`.
- [ ] **Paso 2:** Vitest de `ConfirmarPedidoPagina` con los cuatro casos.
- [ ] **Paso 3 (Ralph Loop):** implementar hasta que las pruebas pasen sin tocar las de Playwright.
- [ ] **Paso 4:** `npx playwright test e2e/cancelacionCliente.spec.ts e2e/confirmacionPedido.spec.ts`, `npx vitest run` y `npx tsc -b` en verde.
- [ ] **Paso 5:** `git commit -m "feat(018): el cliente cancela su pedido pendiente (T-08)"`.

### T-09 [RF-09, RF-10, RF-15]: Flujo completo con el sistema real

Cubre también: RNF-01.

**Archivos:**
- Crear: `apps/web/e2e-stack/cancelacion.spec.ts`
- Modificar: `docs/ONBOARDING.md` (cómo probar la cancelación en local)

**Interfaces:**
- Consume todo lo anterior y los ayudantes de `e2e-stack/arranquePedido.ts` (`crearRestauranteConSucursalAbierta`, `enviarPedido`, `confirmarPedidoConCodigo`).

- [ ] **Paso 1: Pruebas que fallan** (sistema real con `WHATSAPP_MODO_PRUEBAS=true`):
  - `"018/RF-09: el cajero cancela un pedido En preparación y desaparece de Cocina abierta sin recargar en menos de 2 s; Caja muestra Se avisó al cliente"` (admin general en dos páginas, Cocina y Caja; el aviso confirma que el enviador aceptó el WhatsApp, RF-10; el texto exacto lo fijan las pruebas de T-03);
  - `"018/RF-15: el cliente cancela su pedido antes de verificarlo; nunca aparece en Cocina y la página muestra Pedido #N cancelado"`.
- [ ] **Paso 2:** con el stack local (dockerd, `pg-e2e`, API con `WHATSAPP_MODO_PRUEBAS=true`, Vite) `npx playwright test -c playwright.stack.config.ts e2e-stack/cancelacion.spec.ts` → PASS.
- [ ] **Paso 3:** suite completa `e2e-stack` en verde.
- [ ] **Paso 4:** `git commit -m "test(018): flujo completo de cancelación con el sistema real (T-09)"`.
