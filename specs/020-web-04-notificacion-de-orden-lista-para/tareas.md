---
feature: 020-web-04-notificacion-de-orden-lista-para
estado: borrador
---
# Tareas: WEB-04: Notificación de Orden Lista para Entrega

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** cuando Cocina marca "Lista" un pedido, el cliente recibe un WhatsApp de orden lista; si el envío
falla, el pedido queda marcado y la tarjeta de Caja muestra que hay que vocear al cliente.

**Arquitectura:**
- Domain: `Pedido.AvisoListaFallido` + `MarcarAvisoListaFallido()`.
- Infrastructure: columna en `pedidos`, migración `AgregarAvisoListaFallido`.
- Application (`Features/Tablero/`): `Acciones/MensajeLista.cs`, `AccionTablero.MarcarAsync`, `MarcarListaHandler`
  con envío; `PedidoCajaDto.AvisoListaFallido`.
- WebApi: sin rutas nuevas.
- Frontend: `apiTablero.ts` (`avisoListaFallido`), `PedidoCaja.tsx` (etiqueta).

**Stack:** .NET 10, MediatR, EF Core + Npgsql, xUnit, Testcontainers; React + TypeScript + Vite, TanStack Query,
Vitest + Testing Library, Playwright 1.49. Sin dependencias nuevas.

**Spec:** `specs/020-web-04-notificacion-de-orden-lista-para/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Base de patrones:
- 017: `AccionTablero`, `MarcarListaHandler`, `tests/…/Tablero/AccionesTableroTests.cs`, `PedidoCaja`,
  `e2e/apiSimuladaTablero.ts`, `e2e/hubSimulado.ts`, `e2e/tableroCaja.spec.ts`, `e2e-stack/tablero.spec.ts`.
- 018: `CancelarPedidoCajaHandler` (envío tras `AplicarAsync` con `cambio`, sucursal por `ISucursalRepository`,
  `CancellationToken.None`, log sólo con el id), migración `AgregarCancelacionPedido`, `CancelarPedidoCajaTests`.
- 016: `FabricaApi.WhatsApp` (`EnviadorWhatsAppPrueba`, puede devolver `false` o lanzar).

## Restricciones globales

- **Nombres de las pruebas:** `020/RF-NN: …` (o `020/RNF-NN: …`) en xUnit (`DisplayName`), Vitest y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir
  archivos con python inline: Write/Edit con rutas absolutas y `git -C`. Migración desde `apps/api`:
  `dotnet tool run dotnet-ef -- migrations add AgregarAvisoListaFallido --project src/Restaurante.Infrastructure --startup-project src/Restaurante.Infrastructure --output-dir Persistencia/Migraciones`.
- **WhatsApp (exacto):** `¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a recogerla.`
- **Etiqueta de Caja (exacta):** `⚠ No se pudo avisar por WhatsApp — vocear al cliente`, sólo con estado
  `ListaParaEntrega` y `avisoListaFallido` verdadero.
- **Campo JSON:** `avisoListaFallido` en cada pedido de `GET api/r/{slug}/s/{sucursal}/tablero/caja`.
- **Respuesta de `POST …/tablero/pedidos/{id}/lista`:** la de 017, sin cambios, también con el envío fallido.
- **Registros (Art. 1.5):** el log de un fallo lleva sólo el id del pedido; nunca nombre, teléfono ni texto; no se
  adjunta la excepción del enviador.
- **Art. 5:** `docs/context/http/tablero.http`, glosarios (`docs/GLOSSARY.md`, `docs/context/glossary.md`: "aviso de
  orden lista", "aviso de lista fallido") y `docs/context/architecture-map.md` en la tarea que cambia cada cosa.
- **Frontend:** sólo variables de tema; pruebas en los proyectos `escritorio` (1440) y `movil` (390).

## Foco de revisión

1. **Cocina marca "Lista" dos veces seguidas** (doble clic o dos pestañas): un solo WhatsApp (T-02).
2. **El enviador lanza** (proveedor caído): 200 a Cocina, pedido listo y marcado, log sin datos del cliente (T-02).
3. **Caja marca "Pagado" mientras se guarda la marca:** el conflicto se resuelve recargando; el pedido queda pagado
   y marcado, sin perder ninguno de los dos cambios (T-02).
4. **El pedido se entrega antes de guardar la marca:** la marca se guarda sin error y no reaparece nada en Caja
   (T-02, T-04).
5. **Un pedido creado antes de la migración:** lee `avisoListaFallido: false` (T-01, T-03).

---

### T-01 [RF-05]: Marca de aviso fallido en el dominio y la base de datos

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/Pedidos/Pedido.cs`
- Modificar: `apps/api/src/Restaurante.Infrastructure/Persistencia/PedidoConfiguration.cs` (o donde esté la
  configuración de `Pedido`)
- Crear: migración `AgregarAvisoListaFallido` (+ `Designer`, snapshot actualizado)
- Test: `apps/api/tests/Restaurante.Domain.Tests/Pedidos/PedidoAvisoListaTests.cs`,
  `apps/api/tests/Restaurante.Infrastructure.Tests/Pedidos/PedidoAvisoListaPersistenciaTests.cs`

**Interfaces:**
- Produce: `bool Pedido.AvisoListaFallido { get; private set; }` y `void Pedido.MarcarAvisoListaFallido()`.

- [ ] **Paso 1: Pruebas de dominio que fallan:** `020/RF-05: un pedido nuevo empieza sin aviso de lista fallido`
  (`False`); `020/RF-05: MarcarAvisoListaFallido marca el pedido y repetirlo no cambia nada` (`True` tras una y dos
  llamadas); `020/RF-05: MarcarAvisoListaFallido no lanza en ningún estado` (teoría con los estados del pedido).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~020/"` → FAIL (no compila).
- [ ] **Paso 3: Implementar** el campo y el método en `Pedido.cs` con su comentario XML (020/RF-05).
- [ ] **Paso 4: Prueba de integración que falla:** `020/RF-05: la marca de aviso de lista fallido se guarda y se lee`
  (guardar un pedido marcado y leerlo en un contexto nuevo: `True`; uno sin marcar: `False`).
- [ ] **Paso 5: Mapear** la propiedad como booleana no nula con valor por defecto `false` y crear la migración con
  el comando de las restricciones globales. Revisar que la migración sólo añade esa columna.
- [ ] **Paso 6:** `dotnet test apps/api/tests/Restaurante.Domain.Tests apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~020/"` → PASS.
- [ ] **Paso 7: Commit** `feat(020): marca de aviso de lista fallido en el pedido`.

---

### T-02 [RF-01, RF-02, RF-03, RF-04, RF-05, RF-08, RF-09]: Envío del aviso de orden lista en Application

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Tablero/Acciones/MensajeLista.cs`
- Modificar: `apps/api/src/Restaurante.Application/Features/Tablero/Acciones/AccionTablero.cs`,
  `MarcarListaHandler.cs`
- Modificar: `apps/api/tests/Restaurante.Application.Tests/Features/Tablero/AccionesTableroTests.cs` (sólo la
  construcción de `MarcarListaHandler` con sus nuevas dependencias)
- Test: `apps/api/tests/Restaurante.Application.Tests/Features/Tablero/AvisoListaTests.cs`

**Interfaces:**
- Consume: `Pedido.MarcarAvisoListaFallido()` (T-01); `AccionTablero.AplicarAsync` (018);
  `ISucursalRepository.ObtenerPorIdAsync`, `IEnviadorWhatsApp.EnviarAsync` (016).
- Produce: `public static string MensajeLista.Texto(string nombre, int numero)`;
  `public Task AccionTablero.MarcarAsync(Guid pedidoId, Action<Pedido> marca)` (sin token, no lanza por conflicto ni
  por pedido inexistente); `MarcarListaHandler(AccionTablero, ISucursalRepository, IEnviadorWhatsApp, ILogger<MarcarListaHandler>)`.

- [ ] **Paso 1: Pruebas que fallan** en `AvisoListaTests.cs`, con los dobles que usan `CancelarPedidoCajaTests`:
  - `020/RF-01: MensajeLista.Texto da el texto exacto` (`("Ana", 7)` →
    `¡Hola Ana! Tu orden #7 está lista. Ya puedes pasar a recogerla.`).
  - `020/RF-01: marcar Lista un pedido EnPreparacion envía el aviso` (número de la sucursal, teléfono del pedido y
    texto exacto; un envío).
  - `020/RF-02: un pedido ya ListaParaEntrega no envía nada` y `020/RF-02: el envío ocurre después de guardar y avisar
    al tablero` (el doble del enviador comprueba que el pedido ya se guardó y que hubo un aviso al tablero).
  - `020/RF-03: Lista sobre un pedido Confirmada lanza la transición inválida y no envía`.
  - `020/RF-04: la respuesta es la de 017 con envío correcto y con envío fallido` (mismo id, estado, pagado y fecha).
  - `020/RF-05: un envío fallido marca el pedido, lo guarda y avisa al tablero` (teoría: enviador `false`, enviador que
    lanza, sucursal nula; el pedido guardado tiene `AvisoListaFallido` y hay dos avisos `Actualizado`).
  - `020/RF-05: un envío correcto no marca el pedido`.
  - `020/RF-09: el log del fallo lleva el id y no el nombre, el teléfono ni el texto` (sin excepción adjunta).
  - `020/RNF-02: un conflicto al guardar la marca recarga y la reaplica` y
    `020/RNF-02: dos conflictos al guardar la marca registran el id y no lanzan`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~020/"` → FAIL.
- [ ] **Paso 3: Implementar** `MensajeLista`, `AccionTablero.MarcarAsync` (carga, marca, guarda con
  `CancellationToken.None`, un reintento tras `DescartarCambios`, aviso `Actualizado` tras guardar; log `Warning`
  con sólo el id si no se puede) y el nuevo `MarcarListaHandler` (ver componente en `diseno.md`). Actualizar la
  construcción del handler en `AccionesTableroTests.cs` sin cambiar sus aserciones.
- [ ] **Paso 4:** `dotnet test apps/api/tests/Restaurante.Application.Tests` → PASS (las de 017 y 018 siguen verdes).
- [ ] **Paso 5: Commit** `feat(020): aviso por WhatsApp de orden lista y marca de fallo`.

---

### T-03 [RF-04, RF-06]: Campo avisoListaFallido en el tablero de Caja y documentación

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Features/Tablero/ObtenerTableroCaja/TableroCajaDto.cs`,
  `ObtenerTableroCajaHandler.cs`
- Modificar: `docs/context/http/tablero.http`, `docs/GLOSSARY.md`, `docs/context/glossary.md`,
  `docs/context/architecture-map.md`
- Test: `apps/api/tests/Restaurante.WebApi.Tests/Tablero/AvisoListaTableroTests.cs`

**Interfaces:**
- Consume: T-01, T-02; `FabricaApi.WhatsApp` (`EnviadorWhatsAppPrueba`).
- Produce: `PedidoCajaDto(…, bool AvisoListaFallido)` → JSON `avisoListaFallido`.

- [ ] **Paso 1: Pruebas que fallan:**
  - `020/RF-06: el tablero de Caja devuelve avisoListaFallido falso por defecto`.
  - `020/RF-06: tras un envío fallido el tablero de Caja devuelve avisoListaFallido verdadero` (enviador de prueba que
    devuelve `false`; `POST …/lista` y luego `GET …/caja`).
  - `020/RF-04: POST …/lista responde 200 con el cuerpo de 017 aunque el envío falle`.
  - `020/RF-01: POST …/lista envía un mensaje con el texto de orden lista al teléfono del cliente`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.WebApi.Tests --filter "DisplayName~020/"` → FAIL.
- [ ] **Paso 3: Implementar** el campo en `PedidoCajaDto` y su mapeo.
- [ ] **Paso 4: Documentación (Art. 5, RNF-04):** en `tablero.http`, nota en `POST …/lista` (envía el aviso, fallo →
  marca) y `avisoListaFallido` en el ejemplo de `GET …/caja`; glosarios ("aviso de orden lista", "aviso de lista
  fallido", `MensajeLista`, `AccionTablero.MarcarAsync`); mapa de arquitectura (sección 020).
- [ ] **Paso 5:** `dotnet test apps/api` → PASS.
- [ ] **Paso 6: Commit** `feat(020): avisoListaFallido en el tablero de Caja`.

---

### T-04 [RF-07, RF-08]: Etiqueta de vocear en la tarjeta de Caja
UI: sí

**Archivos:**
- Crear: `apps/web/e2e/avisoLista.spec.ts`
- Modificar: `apps/web/e2e/apiSimuladaTablero.ts` (campo `avisoListaFallido` en `PedidoTableroSimulado`, por defecto
  `false`, incluido en la respuesta de Caja; forma de cambiarlo durante la prueba para simular la marca)
- Modificar: `apps/web/src/tablero/apiTablero.ts` (`avisoListaFallido: boolean` en `PedidoCaja`),
  `apps/web/src/tablero/PedidoCaja.tsx` (+ `PedidoCaja.test.tsx`), `apps/web/src/tablero/TableroPagina.module.css`
  (`.avisoVocear`)

**Interfaces:**
- Consume: JSON `avisoListaFallido` (T-03); `simularHub` de `e2e/hubSimulado.ts`.

- [ ] **Paso 1: Pruebas Playwright que fallan** en `e2e/avisoLista.spec.ts` (escritorio y móvil):
  - `020/RF-07: un pedido lista con avisoListaFallido muestra la etiqueta de vocear` (texto exacto) y
    `020/RF-07: sin avisoListaFallido no muestra la etiqueta`.
  - `020/RF-07: la etiqueta no aparece en un pedido EnPreparacion aunque llegue marcado`.
  - `020/RF-08: tras un aviso en tiempo real la etiqueta aparece sin recargar la página` (la API simulada pasa el
    pedido a `avisoListaFallido: true` y el hub simulado emite el cambio; la etiqueta aparece sin `page.reload`).
- [ ] **Paso 2:** `npx playwright test e2e/avisoLista.spec.ts --trace off` → FAIL; commit de las pruebas solas
  (`test(020): pruebas Playwright de la etiqueta de vocear`).
- [ ] **Paso 3: Vitest que falla:** `020/RF-07: PedidoCaja muestra la etiqueta sólo con ListaParaEntrega y
  avisoListaFallido` (casos: lista+marca → visible con `role="status"`; lista sin marca, EnPreparacion con marca,
  Confirmada → no visible).
- [ ] **Paso 4: Implementar** el campo en `apiTablero.ts`, la etiqueta en `PedidoCaja.tsx` y `.avisoVocear` en el CSS
  (sólo variables de tema). Actualizar los datos de ejemplo de pruebas existentes que construyan `PedidoCaja` si
  TypeScript lo exige, sin cambiar sus aserciones.
- [ ] **Paso 5:** `npx vitest run`, `npx tsc -b` y
  `npx playwright test e2e/avisoLista.spec.ts e2e/tableroCaja.spec.ts e2e/cancelacionCaja.spec.ts --trace off` → PASS;
  `git diff <commit del paso 2> -- apps/web/e2e/avisoLista.spec.ts` vacío.
- [ ] **Paso 6: Commit** `feat(020): etiqueta de vocear al cliente en Caja`.

---

### T-05 [RF-01, RF-06]: Flujo completo con el sistema real

**Archivos:**
- Crear: `apps/web/e2e-stack/avisoLista.spec.ts`
- Modificar: `docs/ONBOARDING.md` (cómo probar el aviso de orden lista en local)

**Interfaces:**
- Consume: los ayudantes de `e2e-stack/tablero.spec.ts` y `e2e-stack/arranquePedido.ts` para crear restaurante,
  sucursal, usuarios y un pedido confirmado.

- [ ] **Paso 1: Prueba** `020/RF-06: Cocina marca Lista y Caja ve el pedido Lista para entregar sin la etiqueta de
  vocear` (con el sistema levantado: crear y confirmar un pedido, Cocina pulsa "Iniciar preparación" y "Lista",
  Caja ve "Lista para entregar" y no ve `⚠ No se pudo avisar por WhatsApp — vocear al cliente`; además
  `GET …/tablero/caja` devuelve `avisoListaFallido: false`).
- [ ] **Paso 2:** ejecutarla con el sistema levantado como indica `docs/ONBOARDING.md` (Vite + `dotnet run` +
  PostgreSQL local si no hay `docker compose`), junto con `e2e-stack/tablero.spec.ts` y `cancelacion.spec.ts` → PASS.
- [ ] **Paso 3: Documentación:** en `docs/ONBOARDING.md`, cómo comprobar el aviso de orden lista (la línea
  `WhatsApp desde …` del log con el teléfono enmascarado) y que la etiqueta sólo aparece si el envío falla.
- [ ] **Paso 4: Commit** `test(020): flujo de orden lista con el sistema real`.
