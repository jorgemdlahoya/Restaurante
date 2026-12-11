---
feature: 022-prn-01-generacion-del-formato-de-ticket
estado: borrador
---
# Tareas: PRN-01: Generación del formato de ticket

> **Para agentes:** se ejecuta con `/implementar`, tarea por tarea, con TDD. Cada tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-NN` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** al reclamar un trabajo de impresión, el teléfono recibe el ticket del pedido maquetado al ancho de su
papel y codificado en ESC/POS (Cocina sin precios, Mostrador con la cuenta completa), y los trabajos de pedidos
cancelados dejan de imprimirse.

**Arquitectura:**
- Domain (`Impresion/`): estado `Descartado`, `TrabajoImpresion.Descartar`, `PedidoCanceladoException`.
- Application (`Features/Impresion/Tickets/`, nuevo): `Ticket`/`RenglonTicket`, `MaquetadorColumnas`,
  `FormatoMonto`, `GeneradorTicket`, `CodificadorEscPos` — código puro.
- Application (`Features/Impresion/`): `ReclamarTrabajoHandler` arma el ticket y devuelve `TrabajoReclamadoDto`.
- Infrastructure: la cola omite trabajos de pedidos `Cancelada`; `ObtenerDatosTicketSucursalAsync`.
- WebApi: ancho del dispositivo en los claims, `ImpresionController.Reclamar`, `FiltroExcepciones`.

**Stack:** .NET 10, MediatR, EF Core + Npgsql, xUnit, Testcontainers; Playwright 1.49 para e2e-stack. Sin paquetes
nuevos: `System.Text.CodePagesEncodingProvider` viene con .NET (comprobado: `GetEncoding(858)` da `Ñ`→`A5`,
`á`→`A0`, `ü`→`81`, `¿`→`A8`, `€`→`D5`).

**Spec:** `specs/022-prn-01-generacion-del-formato-de-ticket/requerimiento.md` y `diseno.md`; constitución en
`specs/000-constitucion/`. Base de 021: `Domain/Impresion/TrabajoImpresion.cs`,
`Application/Features/Impresion/ReclamarTrabajoCommand.cs` (`ReclamarTrabajoHandler`, `ColaImpresion`),
`Infrastructure/Persistencia/TrabajoImpresionRepository.cs`, `WebApi/Seguridad/AutenticacionDispositivo.cs` y
`DispositivoActual.cs`, `WebApi/Controllers/ImpresionController.cs`, `WebApi/Filtros/FiltroExcepciones.cs`, pruebas
de API con `tests/Restaurante.WebApi.Tests/Infraestructura/ImpresionEnMemoria.cs`.

## Restricciones globales

- **Nombres de las pruebas:** `022/RF-NN: …` (o `022/RNF-NN: …`) en xUnit (`DisplayName`) y Playwright.
- **Integración con PostgreSQL:** `[Trait("Category", "Integracion")]` + `[Collection(PostgresCollection.Nombre)]`.
  Si `docker info` no responde, `dockerd > /tmp/claude-0/dockerd.log 2>&1 &`.
- **Comandos:** `dotnet` con `PATH=/root/.dotnet:$PATH`; un hook bloquea combinar `cd` con escrituras y escribir
  archivos con python inline: Write/Edit con rutas absolutas y `git -C`.
- **Anchos:** `AnchoPapel` 58 → 32 columnas; 80 → 48. Ningún renglón supera el ancho (en doble ancho cuenta doble).
- **Bytes ESC/POS:** inicio `1B 40` + `1B 74 13` (CP858); alineación `1B 61 00|01`; estilo `1D 21 11` (doble alto y
  ancho) / `1D 21 00`; cada renglón termina en `0A`; final `1D 56 42 03`.
- **Textos exactos:** estaciones `COCINA` / `MOSTRADOR`; `ORDEN #<número>`; canal `Web` / `WhatsApp`
  (`CanalPedido.WhatsAppBot`); separador ` · `; fecha `dd/MM/yyyy HH:mm`; `Cliente: <nombre>`; `TOTAL`;
  `IVA incluido: $X`; `Pago al recoger en caja`; 409 `El pedido de este trabajo fue cancelado.`
- **Montos:** `$` + miles con `,` + 2 decimales con `.` (`$1,234.50`), cultura invariante. IVA =
  `Math.Round(total * 16m / 116m, 2, MidpointRounding.AwayFromZero)`; constante `TasaIva = 16m`.
- **Sangría:** 2 espacios para variante, opciones (`  + <opción>`) y continuaciones de texto largo.
- **Registros (Art. 1.5):** sólo ids; nunca el ticket ni el nombre del cliente.
- **Art. 5:** OpenAPI del reclamo, `docs/context/http/impresion.http`, glosarios (`docs/GLOSSARY.md`,
  `docs/context/glossary.md`: "ticket", "ESC/POS", "página de códigos", "trabajo descartado") y
  `docs/context/architecture-map.md` en la tarea que cambia cada cosa.

## Ticket de referencia (instantánea)

Pedido web #12, sucursal "SUCURSAL CENTRO" (`America/Mexico_City`), `CreadoEn` = `2026-12-11T20:35:00Z`, cliente
`Ana López`, total `$115.00`; líneas: (1) `2 × Tacos al pastor`, variante `Orden de 5`, opción `Extra queso`,
subtotal `$90.00`; (2) `1 × Agua de horchata con canela de la casa`, variante `Grande`, subtotal `$25.00`.
`Ticket.ComoTexto()` une los renglones con `\n`; los centrados llevan a la izquierda los espacios con que la impresora
los centra (`(columnas − largo) / 2` truncado, con columnas = ancho, o ancho / 2 en doble tamaño) y ningún renglón
lleva espacios al final. Mostrador, 58 mm (columna de precio de 8, texto de 23):

```
        SUCURSAL CENTRO
           MOSTRADOR
   ORDEN #12
Web · 11/12/2026 14:35
Cliente: Ana López
--------------------------------
2 Tacos al pastor         $90.00
  Orden de 5
  + Extra queso
1 Agua de horchata con    $25.00
  canela de la casa
  Grande
--------------------------------
TOTAL                    $115.00
IVA incluido: $15.86
Pago al recoger en caja
```

Cocina, 58 mm (sin columna de precio: el texto usa las 32 columnas):

```
        SUCURSAL CENTRO
             COCINA
   ORDEN #12
Web · 11/12/2026 14:35
Cliente: Ana López
--------------------------------
2 Tacos al pastor
  Orden de 5
  + Extra queso
1 Agua de horchata con canela de
  la casa
  Grande
```

## Foco de revisión

1. Nombres con acentos descompuestos (NFD, frecuentes al copiar desde el teléfono) deben imprimirse como la letra
   acentuada, no como `a?` → normalizar a NFC antes de codificar (prueba en T-02).
2. Un emoji (par sustituto) debe dar **un** `?`, no `??` → reemplazo por `Rune` (prueba en T-02).
3. Montos grandes (`$12,345.00`) ensanchan la columna de precio para todo el ticket sin romper la alineación ni el
   ancho (prueba en T-04).
4. Un pedido creado cerca de medianoche UTC debe mostrar la fecha local de la sucursal, no la UTC (prueba en T-04).
5. El mismo dispositivo que repite el reclamo de un trabajo vigente cuyo pedido se canceló después debe recibir 409,
   no un segundo ticket (prueba en T-06).

---

### T-01 [RF-12, RF-13]: Estado Descartado en el trabajo de impresión

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Domain/Impresion/EstadoTrabajoImpresion.cs`, `TrabajoImpresion.cs`
- Crear: `apps/api/src/Restaurante.Domain/Impresion/PedidoCanceladoException.cs`
- Prueba: `apps/api/tests/Restaurante.Domain.Tests/Impresion/TrabajoImpresionTests.cs`

**Interfaces:**
- Produce: `EstadoTrabajoImpresion.Descartado` (al final del enum); `bool TrabajoImpresion.Descartar(DateTimeOffset
  ahora)`; `PedidoCanceladoException` (mensaje `El pedido de este trabajo fue cancelado.`, constante pública
  `PedidoCanceladoException.Mensaje`).

- [ ] **Paso 1: pruebas rojas** (`TrabajoImpresionTests`):
  - `022/RF-12: descartar un trabajo Pendiente o Fallido lo deja Descartado y devuelve true`;
  - `022/RF-12: descartar un trabajo Enviado con reclamo vencido (más de 2 minutos) lo deja Descartado`;
  - `022/RF-13: descartar un trabajo Impreso o Enviado vigente no lo cambia y devuelve false`;
  - `022/RF-12: descartar un trabajo ya Descartado devuelve false`;
  - `022/RF-12: un trabajo Descartado no está disponible (EstaDisponible false)`.
- [ ] **Paso 2:** ejecutar `dotnet test apps/api/tests/Restaurante.Domain.Tests --filter "DisplayName~022/"` → FAIL.
- [ ] **Paso 3:** implementar; `EstaDisponible` ya cae en `false` para estados no listados: dejarlo explícito.
- [ ] **Paso 4:** mismas pruebas → PASS; proyecto Domain completo en verde.
- [ ] **Paso 5: Commit** `feat(022): estado descartado del trabajo de impresión`.

### T-02 [RF-03, RF-04]: Modelo de ticket y codificador ESC/POS

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Impresion/Tickets/Ticket.cs` (`Ticket`, `RenglonTicket`,
  `AlineacionRenglon`, `EstiloRenglon`), `CodificadorEscPos.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/Tickets/CodificadorEscPosTests.cs`

**Interfaces:**
- Produce: `sealed record RenglonTicket(string Texto, AlineacionRenglon Alineacion = Izquierda, EstiloRenglon Estilo
  = Normal)`; `enum AlineacionRenglon { Izquierda, Centro }`; `enum EstiloRenglon { Normal, DobleTamano }`;
  `sealed class Ticket(int columnas, IReadOnlyList<RenglonTicket> renglones)` con `Columnas`, `Renglones` y
  `string ComoTexto()` (formato de la sección "Ticket de referencia"); `static class CodificadorEscPos` con
  `byte[] Codificar(Ticket ticket)`.

- [ ] **Paso 1: pruebas rojas:**
  - `022/RF-03: el ticket empieza con 1B 40 1B 74 13 y termina con 1D 56 42 03`;
  - `022/RF-03: un renglón centrado en doble tamaño se emite como 1B 61 01 1D 21 11 <texto> 0A y luego vuelve a 1B 61
    00 1D 21 00`;
  - `022/RF-04: Ñ, á, ü, ¿ y ¡ se codifican como A5, A0, 81, A8 y AD`;
  - `022/RF-04: un emoji se codifica como un solo 3F`;
  - `022/RF-04: una vocal con acento combinado (NFD) se codifica igual que la precompuesta`;
  - `022/RF-03: ComoTexto centra con espacios a la izquierda y no deja espacios finales`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~022/"` → FAIL.
- [ ] **Paso 3:** implementar. Registrar `CodePagesEncodingProvider.Instance` una vez (constructor estático) y usar
  `Encoding.GetEncoding(858)`. No basta con el reemplazo por defecto (un emoji daría `3F 3F`): normalizar el texto a
  NFC, recorrerlo por `Rune` y emitir un solo `3F` por cada `Rune` que CP858 no pueda representar.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(022): modelo de ticket y codificador ESC/POS`.

### T-03 [RF-02, RF-07, RF-09, RF-10]: Columnas, salto de línea y montos

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Impresion/Tickets/MaquetadorColumnas.cs`, `FormatoMonto.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/Tickets/MaquetadorColumnasTests.cs`,
  `FormatoMontoTests.cs`

**Interfaces:**
- Produce: `static class FormatoMonto` con `const decimal TasaIva = 16m`, `string Formatear(decimal monto)`,
  `decimal IvaIncluido(decimal total)`; `static class MaquetadorColumnas` con
  `IReadOnlyList<string> Envolver(string texto, int columnas)` (primer renglón sin sangría, continuaciones con 2
  espacios; corta entre palabras y sólo corta una palabra que sola no cabe) y
  `IReadOnlyList<string> ConPrecio(string texto, string precio, int columnas, int anchoPrecio)` (envuelve el texto en
  `columnas − anchoPrecio − 1` y pone el precio alineado a la derecha sólo en el primer renglón).

- [ ] **Paso 1: pruebas rojas:**
  - `022/RF-09: 1234.5 se formatea $1,234.50 y 0.5 como $0.50`;
  - `022/RF-10: el IVA incluido de 116.00 es 16.00 y el de 115.00 es 15.86`;
  - `022/RF-07: un nombre de 60 caracteres se envuelve en renglones de como máximo 23 columnas con sangría de 2`;
  - `022/RF-07: una palabra de 40 letras se corta para no exceder el ancho`;
  - `022/RF-09: ConPrecio("2 Tacos al pastor", "$90.00", 32, 8) da "2 Tacos al pastor         $90.00"`;
  - `022/RF-02: ningún renglón devuelto excede las columnas pedidas` (32 y 48).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~022/"` → FAIL.
- [ ] **Paso 3:** implementar con `CultureInfo.InvariantCulture` y formato `#,##0.00`.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(022): maquetado de columnas y formato de montos`.

### T-04 [RF-02, RF-05, RF-06, RF-07, RF-08, RF-09, RF-10]: Generador del ticket por estación

**Archivos:**
- Crear: `apps/api/src/Restaurante.Application/Features/Impresion/Tickets/GeneradorTicket.cs`,
  `DatosTicketSucursal.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/Tickets/GeneradorTicketTests.cs`

**Interfaces:**
- Consume: `Ticket`, `RenglonTicket` (T-02); `MaquetadorColumnas`, `FormatoMonto` (T-03).
- Produce: `sealed record DatosTicketSucursal(string Nombre, string ZonaHoraria)`; `static class GeneradorTicket`
  con `Ticket Armar(Pedido pedido, DatosTicketSucursal sucursal, EstacionImpresion estacion, AnchoPapel ancho)`.
  Ancho de la columna de precio = largo del monto formateado más largo del ticket (líneas y total), mínimo 8. Líneas
  y opciones se ordenan por `Orden`. Construir pedidos de prueba con los mismos auxiliares que las pruebas existentes
  de `Pedido` (busca `Pedido.Crear` en `tests/`).

- [ ] **Paso 1: pruebas rojas:**
  - `022/RF-09: el ticket de Mostrador de 58 mm coincide con la instantánea de referencia` (texto exacto de la
    sección "Ticket de referencia");
  - `022/RF-08: el ticket de Cocina de 58 mm coincide con la instantánea de referencia y no contiene "$"`;
  - `022/RF-02: en 80 mm ningún renglón supera 48 columnas y el de 58 mm ninguno supera 32` (incluido el doble
    tamaño contando doble);
  - `022/RF-05: un pedido de WhatsApp creado 2026-12-12T03:10:00Z muestra "WhatsApp · 11/12/2026 21:10"` (zona
    `America/Mexico_City`);
  - `022/RF-06: la variante Regular no se imprime y líneas y opciones entregadas en desorden salen por su Orden`;
  - `022/RF-10: con un total de $12,345.00 la columna de precio se ensancha y TOTAL, IVA y líneas quedan alineados
    sin exceder 32`;
  - `022/RF-07: un nombre de cliente de 80 caracteres continúa en renglones con sangría de 2`.
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests --filter "DisplayName~022/"` → FAIL.
- [ ] **Paso 3:** implementar según la sección Componentes de `diseno.md` (`GeneradorTicket`); conversión de hora con
  `TimeZoneInfo.FindSystemTimeZoneById(sucursal.ZonaHoraria)`.
- [ ] **Paso 4:** mismas pruebas → PASS.
- [ ] **Paso 5: Commit** `feat(022): generador del ticket de cocina y mostrador`.

### T-05 [RF-01, RF-02, RF-12, RF-13]: El reclamo entrega el ticket

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Application/Abstracciones/IDispositivoActual.cs`,
  `apps/api/src/Restaurante.WebApi/Seguridad/AutenticacionDispositivo.cs`, `DispositivoActual.cs`,
  `apps/api/src/Restaurante.Application/Abstracciones/IPedidoRepository.cs`,
  `apps/api/src/Restaurante.Infrastructure/Persistencia/PedidoRepository.cs`,
  `apps/api/src/Restaurante.Application/Features/Impresion/ReclamarTrabajoCommand.cs`,
  `apps/api/src/Restaurante.WebApi/Controllers/ImpresionController.cs`,
  `apps/api/src/Restaurante.WebApi/Filtros/FiltroExcepciones.cs`, almacenes en memoria de
  `tests/Restaurante.WebApi.Tests/Infraestructura/`, `docs/context/http/impresion.http`
- Crear: `apps/api/src/Restaurante.Application/Features/Impresion/TrabajoReclamadoDto.cs`
- Prueba: `apps/api/tests/Restaurante.Application.Tests/Features/Impresion/ColaImpresionTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Impresion/ColaImpresionApiTests.cs`

**Interfaces:**
- Consume: `Descartar`, `PedidoCanceladoException` (T-01); `GeneradorTicket.Armar`, `DatosTicketSucursal` (T-04);
  `CodificadorEscPos.Codificar` (T-02).
- Produce: `AnchoPapel IDispositivoActual.Ancho` (claim `AutenticacionDispositivo.ClaimAncho = "ancho"`);
  `Task<DatosTicketSucursal> IPedidoRepository.ObtenerDatosTicketSucursalAsync(CancellationToken ct)`;
  `sealed record TrabajoReclamadoDto(Guid Id, Guid PedidoId, int NumeroOrden, string Estacion, string Estado, int
  Intentos, string Ticket)`; `ReclamarTrabajoCommand : IRequest<TrabajoReclamadoDto>`.

- [ ] **Paso 1: pruebas rojas** (Application con dobles; WebApi con la fábrica en memoria):
  - `022/RF-01: reclamar devuelve el trabajo Enviado y un ticket base64 que empieza por 1B 40`;
  - `022/RF-02: un dispositivo de 80 mm recibe el ticket de 48 columnas y uno de 58 mm el de 32`;
  - `022/RF-12: reclamar un trabajo cuyo pedido está Cancelada lo deja Descartado, no arma ticket y lanza
    PedidoCanceladoException` y en WebApi `→ 409 con el detalle "El pedido de este trabajo fue cancelado."`;
  - `022/RF-12: el mismo dispositivo que repite el reclamo vigente de un pedido cancelado después recibe 409`;
  - `022/RF-13: si el trabajo es Enviado vigente de otro dispositivo y el pedido se canceló, responde 409 de
    cancelación sin cambiar el trabajo`;
  - `022/RF-01: si armar el ticket falla, el trabajo no queda Enviado`;
  - `022/RNF-02: el reclamo no registra el nombre del cliente ni el ticket` (registrador de prueba).
- [ ] **Paso 2:** `dotnet test apps/api/tests/Restaurante.Application.Tests apps/api/tests/Restaurante.WebApi.Tests
  --filter "DisplayName~022/"` → FAIL.
- [ ] **Paso 3:** implementar según "`ReclamarTrabajoHandler` — cambios" de `diseno.md`: cargar pedido, comprobar
  cancelación **antes** del atajo "ya es suyo y vigente", armar y codificar, y sólo después `Reclamar` y guardar;
  `PedidoCanceladoException` → 409 en `FiltroExcepciones` junto a `TrabajoNoDisponibleException`; OpenAPI del 200
  con `TrabajoReclamadoDto` y del 409; actualizar `impresion.http`.
- [ ] **Paso 4:** mismas pruebas → PASS; `dotnet test apps/api` completo en verde (las pruebas de 021 que leen la
  respuesta del reclamo siguen pasando).
- [ ] **Paso 5: Commit** `feat(022): el reclamo entrega el ticket ESC/POS`.

### T-06 [RF-11, RF-12]: La cola omite los pedidos cancelados

**Archivos:**
- Modificar: `apps/api/src/Restaurante.Infrastructure/Persistencia/TrabajoImpresionRepository.cs`
  (`ListarPorEstacionesAsync`), `tests/Restaurante.WebApi.Tests/Infraestructura/ImpresionEnMemoria.cs`
- Prueba: `apps/api/tests/Restaurante.Infrastructure.Tests/Impresion/ColaImpresionPersistenciaTests.cs`,
  `apps/api/tests/Restaurante.WebApi.Tests/Impresion/ColaImpresionApiTests.cs`

**Interfaces:**
- Consume: `EstadoTrabajoImpresion.Descartado` (T-01); reclamo con cancelación (T-05).

- [ ] **Paso 1: pruebas rojas:**
  - Infraestructura (PostgreSQL): `022/RF-11: la cola no lista los trabajos de un pedido cancelado en caja ni los
    Descartado` y `022/RF-12: reclamar un trabajo de pedido cancelado persiste Descartado`;
  - WebApi: `022/RF-11: tras cancelar el pedido en caja, GET de la cola ya no muestra sus trabajos`.
- [ ] **Paso 2:** ejecutar las pruebas con `--filter "DisplayName~022/"` → FAIL.
- [ ] **Paso 3:** en SQL, excluir `Descartado` y unir con `pedidos` por `PedidoId` excluyendo `EstadoPedido.Cancelada`
  (misma sucursal por los filtros globales); replicar la regla en el almacén en memoria.
- [ ] **Paso 4:** mismas pruebas → PASS; `dotnet test apps/api` completo en verde.
- [ ] **Paso 5: Commit** `feat(022): la cola de impresión omite pedidos cancelados`.

### T-07 [RF-01, RF-08, RF-11, RF-12]: Flujo con el sistema real y documentación

**Archivos:**
- Crear: `apps/web/e2e-stack/ticket.spec.ts`
- Modificar: `docs/ONBOARDING.md`, `docs/GLOSSARY.md`, `docs/context/glossary.md`,
  `docs/context/architecture-map.md`

**Interfaces:**
- Consume: todo lo anterior con la API real (`E2E_API_URL`); reutiliza el arranque de
  `apps/web/e2e-stack/impresion.spec.ts` (restaurante, impresora con ambas estaciones, pedido web confirmado).

- [ ] **Paso 1: pruebas (Playwright contra el sistema real):**
  - `022/RF-01: el teléfono reclama el trabajo de Mostrador y el ticket decodificado contiene ORDEN #, el nombre del
    cliente, TOTAL e IVA incluido`;
  - `022/RF-08: el ticket de Cocina decodificado no contiene "$"`;
  - `022/RF-11: al cancelar en caja otro pedido antes de imprimir, sus trabajos desaparecen de la cola`;
  - `022/RF-12: reclamar un trabajo de ese pedido cancelado responde 409 con el detalle exacto`.
  Para leer el ticket: base64 → bytes → quitar los bytes de control ESC/POS → `TextDecoder` no conoce CP858, así que
  basta con comprobar textos ASCII (`ORDEN #`, `TOTAL`, `IVA incluido`) y el nombre del cliente sin acentos.
- [ ] **Paso 2:** ejecutar con la API real como en 021 (PostgreSQL, `dotnet run`, Vite) → PASS.
- [ ] **Paso 3:** documentar en `ONBOARDING.md` cómo ver el ticket desde `impresion.http`
  (`base64 -d | iconv -f CP858 -t UTF-8`), y actualizar glosarios y mapa de arquitectura.
- [ ] **Paso 4: Commit** `test(022): ticket con el sistema real y documentación`.
