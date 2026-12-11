---
feature: 022-prn-01-generacion-del-formato-de-ticket
estado: borrador
---
# Diseño: PRN-01: Generación del formato de ticket

## Enfoque elegido y alternativas descartadas

**Elegido (A): armar el ticket al reclamar el trabajo.** `ReclamarTrabajoHandler` (021) ya tiene el trabajo y el
dispositivo que reclama, y por tanto el ancho de su papel. Tras reclamar, carga el pedido con sus líneas y opciones y
el nombre y la zona horaria de la sucursal, arma un **modelo de ticket** (renglones de texto ya maquetados al ancho) y
lo **codifica en ESC/POS**; la respuesta del reclamo añade el campo `ticket` en base64. Nada nuevo se guarda: el
pedido no cambia tras confirmarse, así que volver a armarlo (reclamo repetido del mismo dispositivo, reimpresión
futura) da los mismos bytes.

Descartadas:
- **(B) Armarlo al confirmar y guardarlo** en cada trabajo en los dos anchos (32 y 48): sigue la letra de RN1.2 y
  deja copia exacta, pero añade una migración, duplica texto y la cancelación igual tendría que revisarse al
  reclamar. El usuario eligió A.
- **El teléfono arma el ticket a partir de JSON**: duplica la lógica de maquetado en la app Android y el backlog
  (AC1) pide que lo genere el servidor.

**Cancelación: se comprueba en la cola y en el reclamo, no al cancelar.** La cola del dispositivo omite los trabajos
cuyo pedido está `Cancelada`, y el reclamo de uno de ellos lo pasa al nuevo estado `Descartado` y responde 409. Se
descartó marcar los trabajos dentro de la cancelación en caja (018): `AccionTablero` reintenta con
`ChangeTracker.Clear()` y recibe una transición síncrona, así que habría que cambiar la acción compartida por todo el
tablero (017); y aun así un trabajo `Enviado` con reclamo vencido podría reclamarse después. Comprobarlo al reclamar
cubre todos los casos sin tocar la cancelación. La cancelación por el cliente sólo existe antes de confirmar, cuando
no hay trabajos.

## Arquitectura

Clean Architecture como en 021; todo el maquetado vive en **Application** como código puro, sin dependencias de
infraestructura (salvo la codificación CP858, que es de .NET):

```
POST api/r/{slug}/s/{sucursal}/impresion/trabajos/{id}/reclamo   (esquema Dispositivo, 021)
  ImpresionController.Reclamar ──► ReclamarTrabajoHandler
        ├─ ColaImpresion.ObtenerDelDispositivoAsync (021)          404 si no es suyo
        ├─ IPedidoRepository.ObtenerPorIdAsync (con líneas y opciones, sin seguimiento)
        ├─ pedido Cancelada o trabajo Descartado ─► trabajo.Descartar(), guardar, 409
        ├─ IPedidoRepository.ObtenerDatosTicketSucursalAsync (nombre + zona horaria)
        ├─ GeneradorTicket.Armar(pedido, sucursal, estación, dispositivo.Ancho) ─► Ticket
        ├─ CodificadorEscPos.Codificar(ticket) ─► byte[]
        ├─ trabajo.Reclamar(...) + GuardarCambiosAsync (xmin, 021)
        └─ base64
  ◄── TrabajoReclamadoDto { …TrabajoImpresionDto, ticket }

GET …/impresion/trabajos (cola, 021): omite trabajos Descartado y los de pedidos Cancelada
```

El ticket se arma **antes** de guardar el reclamo: si algo falla al armarlo, el trabajo no queda `Enviado` sin que
el teléfono haya recibido su ticket.

Ubicación propuesta: `Restaurante.Application/Features/Impresion/Tickets/` (modelo, generador, maquetador de
columnas, formato de montos, codificador ESC/POS).

## Componentes

- **`Ticket` / `RenglonTicket` (modelo)**: lista ordenada de renglones; cada renglón tiene texto (ya del ancho
  exacto o menor), alineación (izquierda, centro) y estilo (normal, doble alto y ancho, sólo para `ORDEN #N`).
  Cubre: RF-02, RF-05
- **`MaquetadorColumnas`**: utilidades puras: centrar; renglón con texto a la izquierda y monto a la derecha
  (columna de precio de ancho fijo = longitud del monto más largo del ticket, mínimo 8); salto de línea por palabras
  con sangría de 2 espacios y corte de la palabra sólo si ella sola no cabe; ningún renglón supera el ancho.
  En doble ancho el renglón de `ORDEN #N` cuenta doble. Cubre: RF-02, RF-07, RF-09
- **`FormatoMonto`**: `$` + separador de miles `,` + punto decimal y 2 decimales (`$1,234.50`), cultura invariante
  fija (no depende del servidor). `IvaIncluido(total) = Math.Round(total * 16m / 116m, 2,
  MidpointRounding.AwayFromZero)`; la tasa es la constante `TasaIva = 16m`. Cubre: RF-09, RF-10
- **`GeneradorTicket`**: `Ticket Armar(Pedido pedido, DatosTicketSucursal sucursal, EstacionImpresion estacion,
  AnchoPapel ancho)`. Ancho: 58 mm → 32 columnas, 80 mm → 48. Encabezado (RF-05): nombre de sucursal centrado,
  `COCINA`/`MOSTRADOR` centrado, `ORDEN #<Numero>` centrado en doble tamaño, `Web`/`WhatsApp` (de
  `CanalPedido.Web`/`WhatsAppBot`) + ` · ` + `CreadoEn` convertido a la zona horaria de la sucursal en
  `dd/MM/yyyy HH:mm`, `Cliente: <NombreCliente>` (con salto si es largo), separador de guiones del ancho. Líneas
  (RF-06): `<Cantidad> <NombrePlatillo>`; debajo `  <NombreVariante>` salvo `Variante.NombreRegular`; cada opción
  `  + <NombreOpcion>` en su `Orden`. Mostrador (RF-09/10): subtotal de la línea en su primer renglón, alineado a
  la derecha; cierre con separador, `TOTAL` + total, `IVA incluido: $X`, `Pago al recoger en caja`. Cocina (RF-08):
  sin columna de precios (el texto usa todo el ancho) y sin cierre de totales. Cubre: RF-02, RF-05, RF-06, RF-07,
  RF-08, RF-09, RF-10
- **`CodificadorEscPos`**: `byte[] Codificar(Ticket ticket)`: `ESC @` (1B 40), `ESC t 19` (1B 74 13) para CP858;
  por renglón: alineación `ESC a n` (1B 61 0|1), estilo `GS ! n` (1D 21 11 para doble alto y ancho, 1D 21 00
  normal), texto en CP858 + `LF`; al final `GS V 66 3` (1D 56 42 03: avance y corte parcial). Codificación con
  `CodePagesEncodingProvider` (`System.Text.Encoding.CodePages`, página 858) y `EncoderReplacementFallback("?")`;
  si la plataforma no ofreciera 858, tabla propia de los caracteres de CP858 con el mismo reemplazo. Cubre: RF-03,
  RF-04
- **`TrabajoImpresion` (dominio, 021) — cambios**: nuevo valor `EstadoTrabajoImpresion.Descartado`; método
  `bool Descartar(DateTimeOffset ahora)` que pasa a `Descartado` desde `Pendiente`, `Fallido` o `Enviado` con
  reclamo vencido (devuelve `true`) y no toca `Impreso`, `Enviado` vigente ni `Descartado` (devuelve `false`);
  `EstaDisponible` devuelve `false` para `Descartado`. Nueva `PedidoCanceladoException` (dominio, mensaje
  `El pedido de este trabajo fue cancelado.`), mapeada a 409 en `FiltroExcepciones` junto a
  `TrabajoNoDisponibleException`. Cubre: RF-12, RF-13
- **Cola del dispositivo (021) — ajuste**: `TrabajoImpresionRepository.ListarPorEstacionesAsync` excluye en SQL
  `Descartado` (además de `Impreso`) y los trabajos cuyo pedido está `Cancelada` (unión con `pedidos` por
  `pedido_id`, misma sucursal). Cubre: RF-11
- **`ReclamarTrabajoHandler` (021) — cambios**: devuelve `TrabajoReclamadoDto`. Tras localizar el trabajo, carga el
  pedido; si el pedido está `Cancelada` o el trabajo `Descartado`, llama `Descartar(ahora)`, guarda si cambió y lanza
  `PedidoCanceladoException` (409), comprobado **antes** del atajo "ya es suyo y vigente" y de `EstaDisponible`. Si
  el pedido está cancelado pero el trabajo es `Enviado` vigente de **otro** dispositivo, `Descartar` no lo cambia y
  la respuesta es igualmente 409 de cancelación (RF-13: el teléfono que lo tiene ya recibió su ticket). Si no, arma
  y codifica el ticket, después reclama y guarda (conflicto de `xmin` → 409 como en 021). Sólo registra ids
  (RNF-02). Cubre: RF-01, RF-02, RF-12, RF-13
- **Ancho del dispositivo**: `IDispositivoActual` gana `AnchoPapel Ancho`; `AutenticacionDispositivo` añade el ancho
  del dispositivo a sus claims (ya lo lee de la fila al validar el código) y `DispositivoActual` lo expone, sin
  consulta adicional. Cubre: RF-02
- **`TrabajoReclamadoDto`**: `{ id, pedidoId, numeroOrden, estacion, estado, intentos, ticket }` (los campos de
  `TrabajoImpresionDto` más `ticket`: base64 estándar con relleno). `ImpresionController.Reclamar` documenta en
  OpenAPI el 200 con este tipo y el 409 de cancelación (Art. 5). Cubre: RF-01
- **`IPedidoRepository.ObtenerDatosTicketSucursalAsync`**: `DatosTicketSucursal(string Nombre, string ZonaHoraria)`
  de la sucursal del contexto (sustituye para este uso a `ObtenerZonaHorariaSucursalAsync`, que sigue existiendo).
  Cubre: RF-05
- **Documentación (Art. 5)**: `docs/context/http/impresion.http` (respuesta del reclamo con `ticket`, 409 de
  cancelación), `docs/ONBOARDING.md` (comando para decodificar el base64 y ver el texto, p. ej. `base64 -d | iconv
  -f CP858 -t UTF-8` quitando los bytes de control), glosarios ("ticket", "ESC/POS", "página de códigos",
  "trabajo descartado") y `docs/context/architecture-map.md`. Cubre: RF-01, RF-03

## Datos

- **Sin tablas ni columnas nuevas.** `trabajos_impresion.estado` ya es texto (`HasConversion<string>`, máximo 20):
  `Descartado` cabe sin migración. Si existiera una restricción `CHECK` sobre los valores, se añade una migración
  que la amplíe.
- El ticket no se persiste ni se registra.
- Entradas del generador: `Pedido` (`Numero`, `Canal`, `NombreCliente`, `CreadoEn`, `Total`, `Lineas` con `Orden`,
  `Cantidad`, `NombrePlatillo`, `NombreVariante`, `Subtotal` y `Opciones` con `Orden`, `NombreOpcion`), datos de
  sucursal (`Nombre`, `ZonaHoraria`), estación del trabajo y ancho del dispositivo (`IDispositivoActual`, 021).

Ejemplo (Mostrador, 58 mm; el renglón de la orden se imprime en doble tamaño):

```
        SUCURSAL CENTRO
           MOSTRADOR
           ORDEN #12
Web · 11/12/2026 14:35
Cliente: Ana López
--------------------------------
2 Tacos al pastor        $90.00
  Orden de 5
  + Extra queso
1 Agua de horchata con   $25.00
  canela de la casa
  Grande
--------------------------------
TOTAL                   $115.00
IVA incluido: $15.86
Pago al recoger en caja
```

## Manejo de errores

- Reclamar un trabajo de pedido `Cancelada` o ya `Descartado` → 409 ProblemDetails, detalle
  `El pedido de este trabajo fue cancelado.` (Art. 11), sin ticket.
- Los errores de 021 se conservan: 401 dispositivo, 404 trabajo ajeno o de otra estación, 409 reclamo de otro
  dispositivo o conflicto de concurrencia.
- Cancelación en caja y reclamo simultáneos: la cancelación sólo escribe el pedido y el reclamo sólo el trabajo, así
  que no chocan. Si el reclamo leyó el pedido antes de que se guardara la cancelación, el teléfono recibe el ticket
  (equivale a haberlo reclamado un instante antes de cancelar, RF-13). Si lo leyó después, responde 409.
- Si al descartar un trabajo otro dispositivo lo reclamó a la vez (conflicto de `xmin`), la respuesta sigue siendo
  409 de cancelación.
- Caracteres sin representación en CP858 → `?` (RF-04); nunca una excepción.
- Si el pedido del trabajo no se encontrara (no debería: misma sucursal, sin borrado físico) → 404 como trabajo no
  disponible.

## Estrategia de pruebas

Nombres con el RF calificado: `022/RF-NN: …` (xUnit `DisplayName`).

- **Unitarias del maquetado (Application.Tests)**: líneas y opciones entregadas en desorden salen por su `Orden`
  (RF-06); instantáneas de texto completo (renglones) para Mostrador y
  Cocina en 58 y 80 mm (RNF-03); nombre de platillo de 60 caracteres que salta con sangría sin invadir la columna de
  precio (RF-07); palabra más larga que el ancho (RF-07); modificador con extra y variante `Regular` omitida
  (RF-06); montos `$1,234.50` alineados (RF-09); IVA de `$116.00` = `$16.00` y de `$115.00` = `$15.86` (RF-10);
  Cocina sin `$` en ningún renglón (RF-08); encabezado con hora convertida a la zona de la sucursal y canal
  `WhatsApp` (RF-05); ningún renglón supera 32/48 (RF-02).
- **Unitarias del codificador**: prefijo `1B 40 1B 74 13`, sufijo `1D 56 42 03`, `Ñ`/`á`/`ü`/`¿` a sus bytes CP858
  (`A5`, `A0`, `81`, `A8`) y emoji → `3F` (RF-03, RF-04).
- **Dominio**: `Descartar(ahora)` desde cada estado, incluido `Enviado` vencido y vigente; `EstaDisponible` falso
  para `Descartado` (RF-12, RF-13).
- **Application**: `ReclamarTrabajoHandler` devuelve `ticket` con el ancho del dispositivo (RF-01, RF-02); con pedido
  `Cancelada` descarta el trabajo, no arma ticket y lanza `PedidoCanceladoException`, también si ya era suyo y
  vigente o si es `Enviado` vigente de otro (RF-12, RF-13); si el armado lanza, el trabajo no queda `Enviado`.
- **WebApi (integración con la fábrica en memoria)**: reclamo responde 200 con `ticket` base64 decodificable que
  empieza por `1B 40` y del ancho del dispositivo; reclamo de trabajo de pedido cancelado → 409 con el detalle exacto.
- **Infraestructura (PostgreSQL)**: la cola omite trabajos `Descartado` y los de pedidos `Cancelada` (RF-11); el
  reclamo de uno de ellos persiste `Descartado` (RF-12).
- **e2e-stack (Playwright con el sistema real)**: `022/RF-01` confirmar pedido web → reclamar Mostrador → decodificar
  el ticket y comprobar `ORDEN #`, el nombre del cliente, el total y `IVA incluido`; `022/RF-08` el de Cocina sin
  `$`; `022/RF-11` cancelar en caja otro pedido antes de imprimir → sus trabajos desaparecen de la cola, y
  `022/RF-12` reclamarlos da 409.
- Sin cambios de interfaz web: no hay tarea `UI: sí`.
