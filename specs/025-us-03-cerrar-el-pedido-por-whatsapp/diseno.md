---
feature: 025-us-03-cerrar-el-pedido-por-whatsapp
estado: borrador
---
# Diseño: US-03: cerrar el pedido por WhatsApp

## Enfoque elegido y alternativas descartadas

**Elegido (A): un cierre propio del bot que reutiliza las piezas del pedido web.** Un comando nuevo,
`CerrarPedidoWhatsAppCommand`, convierte el carrito de la 024 en un `Pedido` con las mismas piezas que el registro y la
confirmación web: `ConstructorMenuOfrecido` + `ValidadorPedido` (validación y precio), `IPedidoRepository`
(`SiguienteNumeroAsync`, `EnTransaccionAsync`, clave de idempotencia), `Consentimiento`, `CalculadoraEstadoAtencion`
con `MargenCierre`, `IProveedorAvisoPrivacidad`, `CreadorTrabajosImpresion` e `IBajaAvisosRepository.QuitarAsync`. Lo que
hoy hace `ConfirmarPedidoWebHandler` después de confirmar (avisar al tablero y a los teléfonos de impresión) pasa a una
pieza compartida, `AvisosPedidoConfirmado`, que usan los dos canales. El estado del cierre (esperando nombre, resumen
mostrado, nombre elegido, precio mostrado por línea) vive en el carrito de la 024. El pedido sólo se crea al confirmar.

Descartadas:
- **B. Primero un «servicio de pedidos» común (P-13) y WhatsApp encima**: arquitectura más limpia a largo plazo, pero
  rehace a fondo el registro y la confirmación web, ya aceptados, y agranda mucho la feature.
- **C. Crear el pedido como `PendienteConfirmacion` al recibir el nombre y confirmarlo con el botón**: reutiliza el
  vencimiento de 15 minutos, pero cada cliente que se arrepiente en el resumen consume un número diario y deja un pedido
  vencido, y un cambio de precio entre el nombre y el botón obligaría a recalcular un pedido ya creado.

Decisiones del usuario (análisis): confirmación final explícita con «Confirmar pedido» que equivale a aceptar el aviso;
el bot recuerda el nombre; reutilizar las piezas web; límite de 3 pedidos por hora; flujo y textos propuestos.

Decisiones del analista (propuestas sin objeción o tomadas al escribir):
- WhatsApp no usa código de verificación: el pedido se registra directamente en `Confirmada`; el teléfono ya está
  probado por la propia conversación.
- El estado del cierre se guarda en `carritos_whatsapp` (no en la conversación de 30 min): así sigue la caducidad de
  2 h del carrito y se borra con CANCELAR, BAJA y la purga. Pero **esperar el nombre** sólo aplica con la conversación
  vigente (30 min), igual que la espera de cantidad de la 024: con la conversación caducada, un texto suelto recibe la
  bienvenida (+ recordatorio) y no se toma como nombre.
- Un saludo («hola») mientras se espera el nombre no se toma como nombre: repite la petición (RF-04). El resto del texto
  libre sí, según lo aprobado.
- Al terminar se quitan del carrito las líneas que ya no están a la venta y se avisa cuáles (RF-01, P-31): el pedido no
  puede llevarlas y US-04 aún no permite quitarlas a mano.
- La clave de idempotencia del pedido es el id del carrito: el carrito se borra al registrar, así que un carrito
  produce como máximo un pedido. El botón lleva ese id y la versión del resumen (`confirmar:{carritoId}:{version}`):
  cada resumen final mostrado incrementa `VersionResumen` del carrito, así que tocar «Confirmar» en un resumen anterior
  (versión distinta) responde «no vigente» (RF-11) en vez de registrar algo que el cliente no vio. *(Decisión del
  analista tras la revisión.)*
- El nombre «recordado» es el del pedido más reciente del teléfono en el **restaurante** (cualquier sucursal, cualquier
  canal) en estado `Confirmada`, `EnPreparacion`, `ListaParaEntrega` o `Entregada` —se excluyen `PendienteConfirmacion`,
  `Expirada` y `Cancelada`, que pueden no estar verificados—, o el que el cliente ya escribió para este carrito.
  *(Decisión del analista tras la revisión.)*
- «Ya no está a la venta» (RF-01) se decide con `ConstructorMenuOfrecido` + `ValidadorPedido` (líneas `quitada`), la
  misma regla que el pedido web y que el paso 6 del comando, para no tener dos criterios.
- El límite de 3 pedidos por hora cuenta pedidos de canal `WhatsAppBot` de la sucursal creados en los últimos 60 min,
  en cualquier estado.
- IVA incluido con `FormatoMonto.IvaIncluido` (16 %, P-08), la misma cuenta que el ticket impreso (022).
- El ticket digital de confirmación (RF-08) repite el resumen para que el cliente lo tenga como comprobante (AC3).

## Arquitectura

Extiende el bot de la 024; no cambia la recepción, la bandeja, el procesador, el buzón, el tablero ni la impresión.

```
ProcesadorBandejaWhatsApp ──▶ AtenderMensajeWhatsAppCommand ──▶ BotMenuWhatsApp
                                                                   │ InterpreteMensajeCliente (+ ids usar-nombre,
                                                                   │   confirmar:{carritoId}:{version})
                                                                   ├──▶ BotCarritoWhatsApp (024)
                                                                   ├──▶ BotCierreWhatsApp (nuevo)
                                                                   │       ├─ ICarritoWhatsAppRepository (+ cierre)
                                                                   │       ├─ IPedidoRepository (+ último nombre,
                                                                   │       │   pedidos recientes)
                                                                   │       ├─ ResumenCarritoWhatsApp (024)
                                                                   │       └─ IMediator ─▶ CerrarPedidoWhatsAppCommand
                                                                   │                         ├─ ConstructorMenuOfrecido
                                                                   │                         ├─ ValidadorPedido
                                                                   │                         ├─ IPedidoRepository
                                                                   │                         ├─ Consentimiento / avisos
                                                                   │                         ├─ CreadorTrabajosImpresion
                                                                   │                         ├─ IBajaAvisosRepository
                                                                   │                         └─ AvisosPedidoConfirmado
                                                                   └──▶ IMensajeroWhatsApp (buzón)
ConfirmarPedidoWebHandler ──▶ AvisosPedidoConfirmado (extraído, misma conducta)
```

Orden de decisión en `BotMenuWhatsApp` (extiende el de la 024; los pasos nuevos o cambiados en **negrita**):
1. BAJA (vacía el carrito, con su cierre).
2. Sucursal o restaurante inactivos → texto de inactiva (RF-17).
3. CANCELAR (vacía el carrito, con su cierre).
4. Reintento de un agregado de la 024.
5. Fuera de horario: **las acciones de cierre (`terminar`/TERMINAR, nombre esperado, `usar-nombre`,
   `confirmar:`) usan el margen de 30 min (`CalculadoraEstadoAtencion.AceptaPedidos`)**; todo lo demás, como en la
   024, recibe el cerrado (RF-14).
6. CARRITO → resumen de la 024; **TERMINAR o `terminar` → `BotCierreWhatsApp.IniciarAsync` (RF-01)**.
7. **Con la conversación vigente y el carrito esperando nombre, un saludo → repetir la petición (RF-04).**
8. Bienvenida (conversación no vigente, saludo o MENÚ) → como en la 024.
9. Selección de lista o botón (ids de la 023/024 + **`usar-nombre`, `confirmar:{carritoId}:{version}`**).
10. Espera de cantidad (024).
11. **Con la conversación vigente y el carrito esperando nombre, cualquier otro texto → nombre (RF-03).**
12. Ayuda.

Toda acción salvo los pasos 7 y 11 deja de esperar el nombre (`PasoCierre` de `EsperandoNombre` a `Ninguno`); agregar,
CANCELAR, BAJA y «Agregar más» (`volver:cats`) dejan el cierre en `Ninguno` también desde `ResumenMostrado` (RF-04,
RF-12).

## Componentes

- **InterpreteMensajeCliente / PaginadorListasWhatsApp / SeleccionLista** (extendidos): ids nuevos `usar-nombre`
  (botón «Usar {nombre}») y `confirmar:{carritoId}:{version}` (GUID formato `N` y entero ≥ 1). Un id malformado → ayuda, como en la 024.
  Cubre: RF-02, RF-07, RF-10, RF-11
- **BotMenuWhatsApp** (extendido): el orden de decisión de arriba; TERMINAR deja de mostrar el resumen con el aviso
  «muy pronto» y llama a `BotCierreWhatsApp`; las acciones de cierre fuera de horario usan el margen de 30 min; los
  comandos y selecciones dejan de esperar el nombre. Cubre: RF-01, RF-04, RF-12, RF-14, RF-17
- **BotCierreWhatsApp** (nuevo, Application). No guarda (lo hace el handler de la 023), salvo lo que haga el comando.
  - `IniciarAsync`: carrito vigente con alguna línea a la venta → quita las que no lo están, pasa a `EsperandoNombre`
    y pide el nombre, con «Usar {nombre}» si hay nombre recordado (RF-01, RF-02); sin aviso de privacidad → RF-15;
    carrito vacío → «Tu carrito está vacío.» + categorías (024/RF-16).
  - `RecibirNombreAsync(texto)` y `UsarNombreAsync`: valida con `NombreCliente` (las reglas de 015/RF-02); válido →
    guarda el nombre, guarda en cada línea el precio mostrado, pasa a `ResumenMostrado` y envía el resumen final;
    inválido → mensaje de RF-03 y sigue esperando.
  - `ConfirmarAsync(carritoId, version)`: envía `CerrarPedidoWhatsAppCommand` y traduce su resultado a mensajes: ticket (RF-08,
    RF-10), resumen no vigente (RF-11), cambios + nuevo resumen o carrito vacío (RF-13), cerrado (RF-14), sin aviso
    (RF-15), límite (RF-16).
  Cubre: RF-01, RF-02, RF-03, RF-04, RF-05, RF-08, RF-10, RF-11, RF-12, RF-13, RF-14, RF-15, RF-16
- **CerrarPedidoWhatsAppCommand / Handler** (nuevo, Application, `Features/WhatsApp/Cierre`). Entrada: teléfono,
  `carritoId`, `version`, slug del restaurante. Orden:
  1. Pedido con clave `carritoId` en la sucursal → `YaRegistrado(pedido)` (RF-10).
  2. Carrito actual inexistente, caducado, de otro id, no en `ResumenMostrado` o con `VersionResumen` distinta →
     `NoVigente` (RF-11).
  3. Margen de cierre (RF-14) → `Cerrado(mensaje)`.
  4. Aviso de privacidad del restaurante → `SinAviso` (RF-15).
  5. Pedidos `WhatsAppBot` del teléfono en la sucursal desde `ahora - 1 h` ≥ 3 → `Limite` (RF-16).
  6. `ValidadorPedido.Validar(menuOfrecido, líneas con el precio mostrado)`; cambios → quita del carrito las líneas
     `quitada`, actualiza el precio mostrado y responde `Cambios(cambios)` (RF-13), guardando el carrito.
  7. `EnTransaccionAsync`: número, `Pedido.Crear(..., CanalPedido.WhatsAppBot, nombre, telefono, líneas, clave
     carritoId, ahora)` + `Confirmar()`, `Consentimiento.Crear(..., CanalPedido.WhatsAppBot, ...)`,
     `CreadorTrabajosImpresion.AgregarAsync`, `IBajaAvisosRepository.QuitarAsync`, `ICarritoWhatsAppRepository.Quitar`,
     guardar. `PedidoDuplicadoException` → se relee por clave y se trata como `YaRegistrado`.
  8. Tras guardar: `AvisosPedidoConfirmado` (sin el token de la petición) → `Registrado(pedido)`.
  Cubre: RF-06, RF-07, RF-09, RF-10, RF-11, RF-13, RF-14, RF-15, RF-16, RF-18, RF-19, RNF-02, RNF-03, RNF-05
- **AvisosPedidoConfirmado** (nuevo, Application, extraído de `ConfirmarPedidoWebHandler` sin cambiar su conducta):
  `AvisarAsync(pedido, hayTrabajos)` avisa `TipoCambioTablero.Nuevo` a los tableros (017/RF-18) y, si hubo trabajos, a
  los teléfonos de impresión (021/RF-19); un fallo sólo se registra con el id del pedido. La confirmación web pasa a
  usarlo. Cubre: RF-09, RF-18
- **ResumenFinalWhatsApp** (nuevo, Application, junto a `ResumenCarritoWhatsApp`): textos del resumen final, del
  ticket, de los cambios y del IVA (`FormatoMonto.IvaIncluido`), con el mismo nombre de línea que la 024 (platillo +
  variante entre paréntesis según el catálogo). Cubre: RF-05, RF-06, RF-08, RF-13
- **TextosBotWhatsApp** (extendido): petición del nombre, «Quitamos de tu carrito…», nombre no válido, resumen final,
  «Confirmar pedido», «Usar {nombre}», ticket, «Ese resumen ya no está vigente.», «Tu pedido cambió:», «Tu carrito quedó
  vacío.», sin aviso, límite. Se elimina el texto «cierre próximo» de la 024. Cubre: RF-01 a RF-16
- **CarritoWhatsApp** (Domain, extendido): `PasoCierre` (`Ninguno | EsperandoNombre | ResumenMostrado`), `NombreCliente`
  (string?), `VersionResumen` (int, empieza en 0), `EsperarNombre()`, `MostrarResumen(nombre, preciosPorVariante)` (incrementa
  `VersionResumen`), `ReiniciarCierre()`, `Quitar(varianteId)`
  (sólo para RF-01/RF-13). `Agregar` y `Vaciar` llaman `ReiniciarCierre()`; `ReiniciarCierre` conserva `NombreCliente`
  para ofrecerlo en «Usar {nombre}» (RF-02). `LineaCarritoWhatsApp` gana `PrecioMostrado` (decimal?).
  Cubre: RF-01, RF-02, RF-03, RF-05, RF-12, RF-13
- **IPedidoRepository** (extendido): `ObtenerUltimoNombreAsync(restauranteId, telefono)` (pedido más reciente del
  teléfono en cualquier sucursal del restaurante y cualquier canal, en `Confirmada`, `EnPreparacion`,
  `ListaParaEntrega` o `Entregada`; ignora el filtro de sucursal pero no el de restaurante) y
  `ContarDeCanalDesdeAsync(telefono, canal, desde)` (sucursal del contexto). Cubre: RF-02, RF-16
- **Tablero, impresión y aviso de lista**: sin cambios; ya muestran el canal («WhatsApp» en `NOMBRES_CANAL` y en el
  ticket) y el aviso de la 020 no depende del canal. Se cubren con pruebas de integración del flujo. Cubre: RF-18,
  RF-19, RF-20

## Datos

Migración `WhatsAppCierre`:
- `carritos_whatsapp`: `paso_cierre smallint not null default 0` (0 Ninguno, 1 EsperandoNombre, 2 ResumenMostrado),
  `nombre_cliente varchar(80) null`, `version_resumen integer not null default 0`.
- `lineas_carrito_whatsapp`: `precio_mostrado numeric(10,2) null`.
- `pedidos`: índice `(sucursal_id, telefono_cliente, canal, creado_en)` para el límite por hora, y
  `(restaurante_id, telefono_cliente, creado_en desc)` para el último nombre, si no existen ya índices equivalentes.

Sin tablas nuevas. El pedido, sus líneas, el consentimiento, los trabajos de impresión y la secuencia diaria son las
tablas de la 015, 016 y 021.

## Manejo de errores

- **Reintento de la bandeja tras registrar**: si el procesamiento falla después de guardar el pedido (por ejemplo al
  enviar el ticket), el reintento encuentra el pedido por la clave `carritoId` y reenvía el ticket (RF-10, RNF-05).
- **Dos «Confirmar» simultáneos**: la bandeja atiende en orden por teléfono; aun así, la restricción única de clave de
  la 015 convierte el segundo en `YaRegistrado`.
- **Fallo del aviso al tablero o a impresión**: se registra con el id del pedido y no cambia la respuesta (RF-09).
- **Fallo dentro de la transacción**: no queda pedido, número ni consentimiento y el carrito sigue en
  `ResumenMostrado`; el reintento de la bandeja vuelve a intentarlo (RNF-03).
- **Id malformado** (`confirmar:` sin GUID o sin versión entera): ayuda, como en la 024.
- **Nombre con caracteres no permitidos o fuera de longitud**: mensaje de RF-03; nunca se registra en el log.

## Estrategia de pruebas

Pruebas nombradas `025/RF-NN: …` (o `025/RNF-NN`).
- **Dominio**: `CarritoWhatsApp` (pasos del cierre, `ReiniciarCierre` al agregar o vaciar, conserva el nombre,
  `Quitar`, precio mostrado, `VersionResumen` incrementa en cada resumen).
- **Application** (dobles en memoria): `BotCierreWhatsApp` (petición con y sin «Usar», nombre válido e inválido,
  saludo, comandos que salen de la espera, conversación caducada → bienvenida, resumen final exacto con IVA);
  `CerrarPedidoWhatsAppHandler` (cada rama del orden: ya registrado, no vigente —incluida la versión de un resumen anterior—, cerrado y margen de 30 min, sin aviso,
  límite de 3 en 60 min, cambios de precio y de disponibilidad, registro con estado `Confirmada`, canal, consentimiento,
  trabajos, baja quitada y carrito borrado); `AvisosPedidoConfirmado` (la confirmación web conserva su conducta: las
  pruebas 016/017/021 siguen en verde); `RNF-01` (log sin teléfono, nombre ni platillos).
- **Infraestructura** (PostgreSQL, `Integracion`): migración y relectura del cierre del carrito; `ObtenerUltimoNombreAsync`
  entre sucursales del mismo restaurante, aislado de otro restaurante e ignorando pedidos pendientes, expirados
  o cancelados; `ContarDeCanalDesdeAsync`; dos cierres
  concurrentes de ambos canales sin número repetido (RF-19); transacción atómica (RNF-03).
- **WebApi**: flujo por la bandeja con `FabricaApi` (terminar → nombre → resumen → confirmar → ticket en el buzón,
  pedido en el tablero de Caja con canal `WhatsAppBot`, trabajos de impresión creados; doble confirmar → un pedido).
- **E2E stack** (`apps/web/e2e-stack/whatsappCierre.spec.ts`): un cliente arma su carrito por WhatsApp, termina, da su
  nombre, confirma y recibe el ticket con número; el pedido aparece en el tablero de Caja con la etiqueta «WhatsApp».
