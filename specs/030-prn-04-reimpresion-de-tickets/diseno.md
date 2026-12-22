---
feature: 030-prn-04-reimpresion-de-tickets
estado: borrador
---
# Diseño: PRN-04: reimpresión de tickets

## Enfoque elegido y alternativas descartadas

**Elegido (por el usuario): la reimpresión es otro trabajo de impresión.** `TrabajoImpresion` (021) gana dos datos:
si es reimpresión y quién la pidió; el «cuándo» es su `CreadoEn`. Un endpoint nuevo del tablero crea el trabajo
aplicando las reglas de RF-01 a RF-10 y avisa a los teléfonos como un pedido nuevo. El generador del ticket (022)
añade la línea «REIMPRESIÓN …» cuando el trabajo reclamado es reimpresión. El teléfono lista, reclama e informa el
trabajo con los endpoints de siempre, así que la app Android no cambia (RNF-04). Cada reimpresión deja su propia fila,
lo que cubre el registro de quién, cuándo y qué estación (RN-R1 del backlog).

Descartadas:

- **Tabla aparte de reimpresiones** que apunte al trabajo creado: sólo aportaría si los trabajos se borraran con el
  tiempo, y no se borran. Sería una tabla y una migración más sin ganancia.
- **Volver a poner en cola el trabajo ya impreso** (`Impreso` → `Pendiente`): es el cambio más pequeño, pero pierde el
  historial. Con dos reimpresiones no se sabe quién pidió cada una, y no hay dónde guardar la hora de la leyenda sin
  mezclarla con el original.

## Arquitectura

Sigue la Clean Architecture y el CQRS de la constitución (Art. 6, 7):

```
Tablero web (Caja / Cocina)
  └─ POST /api/r/{slug}/s/{sucursal}/tablero/pedidos/{id}/reimpresion  { "estacion": "Mostrador" | "Cocina" }
       TableroController (delgado) → ReimprimirTicketCommand (MediatR)
         ReimprimirTicketHandler (Application)
           ├─ IPedidoRepository        → pedido del contexto (404) y su estado (400)
           ├─ IUsuarioActual           → rol (cocinero sólo Cocina → 403) e id del solicitante
           ├─ IDispositivoImpresionRepository.EstacionesAtendidasAsync → impresora activa (409)
           ├─ ITrabajoImpresionRepository.ListarPorPedidoAsync → trabajo esperando o fallido (409)
           ├─ TrabajoImpresion.CrearReimpresion(...) → Agregar + GuardarCambiosAsync
           │     (choque con el índice de «uno esperando» → 409 RF-09)
           ├─ ILogger → «Reimpresión solicitada» con ids (RF-20)
           └─ INotificadorImpresion.NuevoPedidoGuardadoAsync (nunca lanza) (RF-08)

Teléfono (sin cambios)
  └─ POST /api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/reclamo
       ReclamarTrabajoHandler → GeneradorTicket.Armar(..., reimpresionEn: trabajo.EsReimpresion ? trabajo.CreadoEn : null)
```

La autorización por estación (cocinero sólo `Cocina`) vive en el handler, porque depende del cuerpo de la petición. El
atributo `RequiereRol` del endpoint admite los cuatro roles del tablero.

## Componentes

- **`TrabajoImpresion` (Domain, modificado)**: nuevas propiedades `EsReimpresion` (`bool`, por defecto `false`) y
  `SolicitadoPorUsuarioId` (`Guid?`). Nueva fábrica `CrearReimpresion(Pedido pedido, EstacionImpresion estacion,
  Guid usuarioId, DateTimeOffset ahora)`: trabajo `Pendiente` con `EsReimpresion = true`, `SolicitadoPorUsuarioId =
  usuarioId` y `CreadoEn = ahora`; rechaza `EstacionImpresion.Ninguna` o combinadas. `Crear` (original) no cambia.
  Nueva consulta `EstaEsperando` (`Pendiente` o `Enviado`, con el reclamo vigente o vencido). Cubre: RF-01, RF-05,
  RF-06, RF-10, RF-20.
- **`Pedido` (Domain, sin cambios de estado)**: el handler usa su `Estado` para decidir si se puede reimprimir
  (`Confirmada`, `EnPreparacion`, `ListaParaEntrega`). La lista de estados reimprimibles vive en una constante de
  Application junto al handler. Cubre: RF-03.
- **`ReimprimirTicketCommand(Guid PedidoId, EstacionImpresion? Estacion)` + `ReimprimirTicketValidator`
  (Application)**: `PedidoId` no vacío; `Estacion` obligatoria y sólo `Mostrador` o `Cocina` → 400 con el campo
  `estacion`. Cubre: RF-04.
- **`ReimprimirTicketHandler` (Application)**: en este orden, y sin crear nada si alguna regla falla:
  1. carga el pedido del contexto → `NoEncontradoException` (404, RF-02);
  2. si el usuario es `cocinero` y la estación es `Mostrador` → `ProhibidoException` (403, RF-16);
  3. si el estado no es reimprimible → `ReimpresionNoPermitidaException` (400, RF-03);
  4. si ninguna impresora activa atiende la estación → `ConflictoException` con el texto de RF-07;
  5. si hay un trabajo `Fallido` del pedido y la estación → `ConflictoException` con el texto de RF-06; si hay uno
     esperando (`Pendiente` o `Enviado`) → `ConflictoException` con el texto de RF-05;
  6. crea el trabajo con `CrearReimpresion`, guarda y, si el guardado choca con el índice de «uno esperando», responde
     `ConflictoException` con el texto de RF-05 (RF-09);
  7. registra el log de RF-20, avisa a los teléfonos (RF-08) y devuelve `ReimpresionDto`.

  La comprobación de impresora va antes de la de trabajos esperando: sin impresora, el mensaje útil es el de RF-07.
  Cubre: RF-01, RF-02, RF-03, RF-05, RF-06, RF-07, RF-08, RF-09, RF-15, RF-16, RF-20.
- **`ReimpresionDto(Guid TrabajoId, Guid PedidoId, string Estacion)` (Application)**: respuesta 200. Cubre: RF-01.
- **`MensajesReimpresion` (Application)**: textos fijos:
  - `NoReimprimible` = «Este pedido ya no se puede reimprimir»;
  - `Esperando(estacion)` = «Ya hay un ticket de {estación} esperando impresión»;
  - `Fallido(estacion)` = «El ticket de {estación} falló: reintenta desde el teléfono de impresión»;
  - `SinImpresora(estacion)` = «No hay una impresora activa para {estación} en esta sucursal»;
  - `{estación}` es «Mostrador» o «Cocina».

  Cubre: RF-03, RF-05, RF-06, RF-07.
- **`ReimpresionNoPermitidaException` (Application)**: se mapea a 400 en el filtro global de excepciones (Art. 11), como
  `TransicionInvalidaException`. Cubre: RF-03.
- **`ITrabajoImpresionRepository` (Application) + `TrabajoImpresionRepository` (Infrastructure)**: nuevo
  `ListarPorPedidoAsync(Guid pedidoId, EstacionImpresion estacion, CancellationToken ct)`, que devuelve los trabajos de
  la sucursal del contexto para ese pedido y esa estación. `GuardarCambiosAsync` traduce la violación del índice
  `ix_trabajos_impresion_pedido_estacion_esperando` a una nueva `TrabajoEsperandoException` (Application), que el
  handler convierte en el 409 de RF-05. Cubre: RF-05, RF-06, RF-09.
- **`TrabajoImpresionConfiguration` (Infrastructure) + migración `ReimpresionTickets`**:
  - columnas `es_reimpresion` (`boolean not null default false`) y `solicitado_por_usuario_id` (`uuid null`);
  - el índice único `ix_trabajos_impresion_pedido_estacion` pasa a ser **parcial**, `WHERE es_reimpresion = false`,
    con el mismo nombre (`VerificacionPedidoRepository` sigue reconociéndolo para 021/RF-12);
  - índice único parcial nuevo `ix_trabajos_impresion_pedido_estacion_esperando` sobre `(pedido_id, estacion)`
    `WHERE estado IN ('Pendiente', 'Enviado', 'Fallido')`.

  Los datos existentes cumplen ambos índices, porque hasta hoy había un solo trabajo por pedido y estación. Cubre:
  RF-09, RF-10, RNF-03.
- **`GeneradorTicket.Armar` (Application, modificado)**: nuevo parámetro opcional `DateTimeOffset? reimpresionEn =
  null`. Si trae valor, añade justo después de la línea de la estación un renglón centrado «REIMPRESIÓN dd/MM/yyyy
  HH:mm», con la hora convertida a `sucursal.ZonaHoraria` (igual que `CanalYFecha`). El texto cabe en 32 columnas y
  «Ó» existe en CP858. Sin valor, el ticket es idéntico al de la 022. Cubre: RF-18, RF-19.
- **`ReclamarTrabajoHandler` (Application, modificado)**: pasa `trabajo.EsReimpresion ? trabajo.CreadoEn : null` al
  generador. Cubre: RF-18, RF-19, RNF-04.
- **`TableroController` (WebApi, modificado)**: acción `Reimpresion(Guid id, ReimpresionPeticion peticion)` en
  `POST pedidos/{id:guid}/reimpresion`, con `RequiereRol(AdministradorGeneral, AdministradorSucursal, Cajero,
  Cocinero)`. Swagger documenta 200 (`ReimpresionDto`), 400 (`ValidationProblemDetails` y `ProblemDetails`), 401, 403,
  404 y 409. `ReimpresionPeticion { string? Estacion }` convierte el texto al enum, igual que `CancelacionPeticion`
  con el motivo. Cubre: RF-01, RF-04, RF-15, RF-16, RNF-02.
- **`apiTablero.ts` (web)**: `reimprimir(token, slug, sucursal, id, estacion: 'Mostrador' | 'Cocina')`, que devuelve
  `ReimpresionTablero`. Cubre: RF-11, RF-17.
- **`DialogoReimpresion.tsx` (web, nuevo)**: diálogo con el título «¿Qué ticket reimprimir?» y los botones
  «Mostrador», «Cocina» y «Cancelar». Sigue el patrón de `DialogoCancelacion`. Cubre: RF-11.
- **`PedidoCaja.tsx` (web, modificado)**: botón «Reimprimir» siempre visible en los pedidos del tablero de Caja. Abre
  `DialogoReimpresion`; al elegir, llama a `onReimprimir(estacion)`. Muestra el aviso de éxito con `role="status"` y el
  error con el `role="alert"` existente. Cubre: RF-11, RF-12, RF-13, RF-14.
- **`TarjetaCocina.tsx` (web, modificado)**: botón «Reimprimir» que llama a `onReimprimir()` con `Cocina`, sin diálogo,
  y muestra el aviso o el error igual que Caja. Cubre: RF-12, RF-13, RF-14, RF-17.
- **`TableroCajaPagina.tsx` / `TableroCocinaPagina.tsx` (web, modificados)**: gestionan el estado por pedido
  (`ocupado`, aviso, error) de la reimpresión, como hoy con las demás acciones. El mensaje de error sale de
  `mensajeDeError(error, 'No se pudo reimprimir el ticket.')`. Una reimpresión no cambia el pedido, así que no recarga
  el tablero. Cubre: RF-12, RF-13, RF-14.

## Datos

Tabla `trabajos_impresion`, columnas nuevas:

| Columna | Tipo | Nulo | Por defecto | Significado |
|---|---|---|---|---|
| `es_reimpresion` | `boolean` | no | `false` | El trabajo se creó con «Reimprimir» (RF-01, RF-20). |
| `solicitado_por_usuario_id` | `uuid` | sí | — | Usuario que pidió la reimpresión; nulo en los originales (RF-20). |

El «cuándo» es `creado_en` y la estación es `estacion`, ambas ya existentes. No hay clave foránea al usuario: los
usuarios no se borran físicamente (Art. 13), y el trabajo, igual que con `dispositivo_id`, no depende de él.

Índices:

| Índice | Columnas | Condición | Para |
|---|---|---|---|
| `ix_trabajos_impresion_pedido_estacion` (único) | `pedido_id, estacion` | `es_reimpresion = false` | Un original por pedido y estación (021/RF-12, RF-10). |
| `ix_trabajos_impresion_pedido_estacion_esperando` (único) | `pedido_id, estacion` | `estado IN ('Pendiente','Enviado','Fallido')` | Uno esperando por pedido y estación (RF-09, RF-10). |
| `ix_trabajos_impresion_sucursal_estado` | sin cambios | — | Cola del teléfono. |

El `estado` se guarda como texto (`HasConversion<string>()`), por eso la condición usa los nombres del enum.

## Manejo de errores

| Caso | Respuesta | Detalle |
|---|---|---|
| Sin token o token inválido | 401 | Filtro de autenticación existente. |
| Rol sin acceso al tablero, o cocinero pidiendo `Mostrador` | 403 | `ProblemDetails` «Acceso denegado» (RF-16). |
| Pedido de otro restaurante o sucursal, o inexistente | 404 | `ProblemDetails` (RF-02, RNF-01). |
| Estación ausente o inválida | 400 | `ValidationProblemDetails` con `estacion` (RF-04). |
| Pedido no reimprimible | 400 | «Este pedido ya no se puede reimprimir» (RF-03). |
| Sin impresora activa para la estación | 409 | «No hay una impresora activa para … en esta sucursal» (RF-07). |
| Trabajo `Fallido` de esa estación | 409 | «El ticket de … falló: reintenta desde el teléfono de impresión» (RF-06). |
| Trabajo esperando, o choque concurrente | 409 | «Ya hay un ticket de … esperando impresión» (RF-05, RF-09). |
| Falla el aviso a los teléfonos | 200 | Se registra el fallo; el teléfono lo verá en su siguiente consulta (RF-08). |
| Error inesperado | 500 | `ProblemDetails` con `traceId`, sin detalle interno (Art. 11). |

En el tablero, el 403, el 404 y los errores de red muestran el mensaje genérico de `mensajeDeError` cuando no traen un
detalle útil (RF-13).

## Estrategia de pruebas

TDD (Art. 2). Los nombres de prueba llevan el RF calificado: `030/RF-NN: …`.

- **Domain (`Restaurante.Domain.Tests`)**:
  - `CrearReimpresion` marca la reimpresión y el solicitante y deja el trabajo `Pendiente` (RF-01, RF-20);
  - `EstaEsperando` es cierto para `Pendiente` y `Enviado` (vigente o vencido) y falso para `Impreso`, `Fallido` y
    `Descartado` (RF-05, RF-06).
- **Application (`Restaurante.Application.Tests`)**, con dobles de los repositorios:
  - handler: un caso por regla, cada uno comprobando que no se agrega trabajo cuando falla. Cubre los estados
    reimprimibles y no reimprimibles (RF-01, RF-03), el 404 (RF-02), el cocinero con `Mostrador` (RF-16) y con
    `Cocina` (RF-15), sin impresora (RF-07), `Fallido` (RF-06) y esperando (RF-05). Prueba que el orden impresora →
    fallido → esperando da el mensaje esperado y que el choque al guardar responde RF-05 (RF-09). También comprueba el
    aviso a los teléfonos, incluso cuando falla (RF-08), y el log con ids y sin datos del cliente (RF-20, RNF-05);
  - validador: estación ausente o inválida (RF-04);
  - `GeneradorTicket`:
    - con `reimpresionEn`, la línea «REIMPRESIÓN 22/12/2026 19:50» va centrada justo después de «COCINA» y de
      «MOSTRADOR», en 58 y 80 mm y en la zona horaria de la sucursal (RF-18);
    - sin él, el ticket es idéntico al de la 022 (RF-19);
  - `ReclamarTrabajoHandler`: un trabajo de reimpresión lleva la línea y un original no (RF-18, RF-19).
- **Infrastructure / integración (`Restaurante.Infrastructure.Tests`, PostgreSQL)**:
  - la migración aplica sobre datos existentes;
  - un segundo original del mismo pedido y estación viola el índice de originales;
  - una reimpresión con el original `Impreso` se guarda;
  - un segundo trabajo esperando del mismo pedido y estación viola el índice de esperando y llega como
    `TrabajoEsperandoException` (RF-09, RF-10);
  - `ListarPorPedidoAsync` respeta los filtros de restaurante y sucursal.
- **WebApi (`Restaurante.WebApi.Tests`)**:
  - extremo a extremo del endpoint, con 200, 400 (RF-03 y RF-04), 403 (RF-16), 404 y 409 (RF-05, RF-06, RF-07);
  - aislamiento: restaurante A frente a B y sucursal A frente a B, ambos 404 (RNF-01);
  - Swagger lista las respuestas (RNF-02);
  - el trabajo creado aparece en `GET /api/r/{slug}/s/{sucursal}/impresion/trabajos` del teléfono con el formato de siempre (RNF-04).
- **Web (Vitest + Testing Library)**:
  - `DialogoReimpresion`: opciones y «Cancelar» (RF-11);
  - `PedidoCaja`: el diálogo llama con la estación elegida (RF-11); aviso de éxito (RF-12); error con detalle y
    genérico (RF-13); desactivado mientras está ocupado (RF-14);
  - `TarjetaCocina`: reimprime `Cocina` sin diálogo (RF-17), con aviso y error;
  - `apiTablero.reimprimir`: ruta, método y cuerpo.
- **Playwright, suite simulada (`apps/web/e2e/`)**, con la API simulada:
  - Caja reimprime Cocina y ve «Reimpresión enviada a Cocina» (RF-11, RF-12);
  - Caja recibe el 409 de RF-05 y ve el mensaje (RF-13);
  - Cocina reimprime con un toque (RF-17).
- **Playwright, suite completa (`apps/web/e2e-stack/`)**, con el sistema levantado:
  - flujo real: un pedido confirmado con una impresora de Cocina activa; su original se reclama e informa como impreso;
  - desde el tablero de Caja se reimprime Cocina;
  - el teléfono simulado (código de vinculación) reclama el trabajo nuevo y el ticket decodificado contiene
    «REIMPRESIÓN» (RF-01, RF-18), con las mismas utilidades que `ticket.spec.ts`.
