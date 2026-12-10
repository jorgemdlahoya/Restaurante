---
feature: 016-confirmacion-del-pedido-web-con-codigo-p
estado: borrador
---
# Diseño: Confirmación del pedido web con código por WhatsApp (WEB-03)

## Enfoque elegido y alternativas descartadas

- **Envío (decisión del usuario):** interfaz `IEnviadorWhatsApp` con un enviador que registra el mensaje en el log;
  el enviador real de la Cloud API llega con HT-WA. Descartado esperar a HT-WA.
- **Modo de pruebas (decisión del usuario, B):** variable `WHATSAPP_MODO_PRUEBAS` (apagada por defecto); con ella, el
  registro y el reenvío devuelven `codigoPrueba` y la página lo muestra. Descartado (A) dejar el código sólo en el log:
  obligaría a leer los logs de Docker para probar y aceptar en el servidor.
- **Intentos fallidos (decisión del usuario, C):** sin bloqueo por tiempo; 3 fallos invalidan el código y hay que pedir
  otro (máximo 3 reenvíos: 12 intentos como mucho contra 10 000 códigos). Descartados (A) el bloqueo de 15 minutos de
  P-20, que con la expiración del pedido a los 15 minutos lo cancelaba en la práctica, y (B) un bloqueo de 5 minutos.
- **Arquitectura (decisión del usuario, B):** entidad `VerificacionPedido` aparte, uno a uno con el pedido; `Pedido`
  gana `Confirmar()` y `Expirar()`. Descartados (A) meter los campos del código en `Pedido` (el pedido del chatbot no
  usa código) y (C) una tabla genérica de verificaciones por teléfono sin pedido (sin otro uso hoy).
- **Llamadas del agente (para revisar con el diseño):**
  - límite de 5 códigos por teléfono y hora dentro del restaurante (429), contra el uso del formulario para mandar
    mensajes a terceros; el backlog pedía "bloqueo por teléfono + rate limit de reenvíos";
  - la pantalla muestra sólo los 4 últimos dígitos del teléfono (la consulta por id es anónima);
  - el código se genera en la transacción del registro y se envía después de guardar; un fallo de envío no deshace el
    pedido;
  - el hash es SHA-256 con sal aleatoria por código; el código vive 10 minutos, así que no hace falta una clave secreta
    nueva;
  - confirmar un pedido ya `Confirmada` responde 200 (idempotente) para que un doble clic no muestre un error.
- **Decisiones de detalle del agente (tras la revisión del constructor):**
  - **Carrera confirmar/expirar:** `pedidos` gana `xmin` como token de concurrencia. La expiración masiva sólo toca filas
    con `estado = 'PendienteConfirmacion'`, y confirmar guarda pedido y verificación juntos. Si choca, se recarga: si el
    pedido ya está `Expirada`, la respuesta es 409 "Tu pedido expiró".
  - **Consulta de un pedido vencido:** `GET` calcula el estado efectivo (más de 15 min en `PendienteConfirmacion` →
    `Expirada`) sin escribir. El vencimiento del código nunca pasa de `CreadoEn + 15 min`.
  - **Pedidos de la 015 sin verificación:** confirmar responde 409 "Pide un código nuevo"; el reenvío crea la
    verificación sin descontar un reenvío. No hay migración de datos, porque los pendientes antiguos expiran en el
    primer minuto del proceso.
  - **Respuesta idempotente del registro:** `codigoEnviado = !UltimoEnvioFallido` y sin `codigoPrueba`, porque el código
    sólo está guardado como hash. En modo de pruebas, tras un reintento de red, se usa "Reenviar código". La consulta
    `GET` nunca devuelve el código, ni en modo de pruebas: al recargar la página se pide uno nuevo.
  - **Orden del registro:** sucursal (404) → idempotencia (200) → margen de cierre (409) → aviso (409) → límite por
    teléfono (429) → `ValidadorPedido` (409) → transacción → envío. El 429 no escribe nada. La fila de `envios_codigo` se
    escribe tras el envío, con su resultado, y sólo los envíos con éxito cuentan para el límite.
  - **Fallos del enviador:** `IEnviadorWhatsApp` puede lanzar; el caso de uso convierte la excepción en `false` y la
    registra. Anotar el resultado del envío se hace en un guardado aparte; si choca por concurrencia (el cliente ya
    confirmó), se registra en el log y se ignora. Si un reenvío falla, el código anterior ya quedó invalidado, pero el
    reenvío no se descuenta y la pantalla pide otro.
  - **Reintentos por concurrencia:** hasta 3 recargas antes de responder 409 "Inténtalo de nuevo". Dos reenvíos
    simultáneos son dos peticiones legítimas y consumen dos reenvíos.
  - **Nombre en el mensaje:** `{restaurante}` es el nombre del restaurante (`Restaurante.Nombre`), que el handler
    obtiene del contexto del restaurante resuelto por el slug.

## Arquitectura

Sobre la Clean Architecture de 001–015:

- **Domain** (`Pedidos/`):
  - `Pedido.Confirmar()` (sólo desde `PendienteConfirmacion`; desde `Confirmada` no hace nada) y
    `Pedido.Expirar(ahora)` (sólo desde `PendienteConfirmacion`); otra transición → `TransicionInvalidaException`.
  - `Pedido.VencioConfirmacion(ahora)`: `ahora − CreadoEn > 15 min`.
  - `VerificacionPedido` (`IEntidadDeSucursal`): `PedidoId`, `HashCodigo`, `Sal`, `GeneradoEn`, `VenceEn`,
    `IntentosRestantes` (3), `ReenviosRestantes` (3), `UltimoEnvioFallido`; métodos
    `Crear(pedidoId, codigo, ahora)`, `Verificar(codigo, ahora) → ResultadoVerificacion`
    (`Correcto`, `Incorrecto(intentosRestantes)`, `Agotado`, `Vencido`), `Renovar(codigo, ahora)` (consume un
    reenvío salvo que el último envío fallara, reinicia intentos y vencimiento) y `RegistrarEnvio(exito)`.
  - `CodigoVerificacion`: `Generar()` con `RandomNumberGenerator.GetInt32(0, 10000)` → `"D4"`; `Hash(codigo, sal)`
    y comparación con `CryptographicOperations.FixedTimeEquals`.
- **Application**:
  - `IEnviadorWhatsApp.EnviarAsync(numeroSucursal, telefonoCliente, texto, ct) → bool` (Abstracciones).
  - `OpcionesVerificacion` (`ModoPruebas`).
  - `IVerificacionPedidoRepository` (`ObtenerPorPedidoAsync`, `Agregar`, `RegistrarEnvio(envio)`,
    `ContarEnviosRecientesAsync(telefono, desde)`, `GuardarCambiosAsync` con concurrencia optimista).
  - `RegistrarPedidoWebHandler` (015) se amplía: comprueba el límite por teléfono, crea la `VerificacionPedido` en la
    misma transacción y, tras guardar, envía el código y anota el resultado; no envía en la respuesta idempotente.
  - `ConfirmarPedidoWeb` (comando + validador de forma + handler), `ReenviarCodigoPedido` y `ObtenerPedidoPublico`
    (consulta).
  - `MensajeCodigo.Texto(numero, restaurante, codigo)`.
  - `ExpirarPedidosPendientes` (caso de uso llamado por el proceso en segundo plano).
- **Infrastructure**:
  - tablas `verificaciones_pedido` y `envios_codigo`, migración `VerificacionPedidos`; `xmin` como token de
    concurrencia en `verificaciones_pedido` y en `pedidos` (columna de sistema de PostgreSQL, sin columna nueva);
  - `EnviadorWhatsAppRegistro` (log estructurado con sucursal, teléfono y texto; siempre devuelve `true`);
  - `PedidoRepository.ExpirarPendientesAsync(limite)` con un `UPDATE … WHERE estado = 'PendienteConfirmacion' AND
    canal = 'Web' AND creado_en < limite` que ignora los filtros globales (recorre todos los restaurantes).
- **WebApi**:
  - `PedidosPublicosController` gana `GET pedidos/{id}`, `POST pedidos/{id}/confirmacion` y `POST pedidos/{id}/codigo`;
  - `ServicioExpiracionPedidos` (`BackgroundService`, cada 60 s, con `PeriodicTimer` y un ámbito de DI por vuelta);
  - la variable `WHATSAPP_MODO_PRUEBAS` en `ConfiguracionEntorno`, en `.env.example` y en `docker-compose.yml`.
- **Frontend** (`apps/web/src/publico/`):
  - `apiPedidos.ts` gana `obtenerPedido`, `confirmarPedido` y `reenviarCodigo`;
  - nueva `ConfirmarPedidoPagina` en `/r/{slug}/s/{sucursal}/pedido/{id}/confirmar`;
  - `PedidoPagina` navega a ella al registrar, en lugar de mostrar la pantalla de éxito de la 015, y le pasa en el
    estado de la navegación `codigoPrueba` y `codigoEnviado`;
  - las pruebas de la 015 que comprueban el aviso "Muy pronto te enviaremos un código…" se actualizan a la nueva
    pantalla (sigue mostrando "Pedido #N registrado" y el WhatsApp de la sucursal).

## Componentes

- **`CodigoVerificacion`** (Domain, puro): generación criptográfica de 4 dígitos, hash con sal, comparación en tiempo
  constante. Cubre: RF-01, RNF-01
- **`VerificacionPedido`** (Domain): vencimiento a los 10 min, 3 intentos, 3 reenvíos, invalidación tras 3 fallos,
  reenvío que reinicia y no se descuenta si el envío anterior falló. Cubre: RF-01, RF-03, RF-07, RF-08, RF-09, RF-10
- **Transiciones de `Pedido`** (Domain): `Confirmar`, `Expirar`, `VencioConfirmacion`. Cubre: RF-05, RF-12, RF-13
- **`IEnviadorWhatsApp` y `EnviadorWhatsAppRegistro`** (Application/Infrastructure): envío desde el WhatsApp de la
  sucursal; registro en el log. Cubre: RF-01, RNF-04
- **`RegistrarPedidoWebHandler` ampliado** (Application): límite por teléfono (429), verificación en la transacción,
  envío tras guardar, `codigoEnviado` y `codigoPrueba` en la respuesta, nada nuevo en la respuesta idempotente.
  Cubre: RF-01, RF-02, RF-03, RF-04, RF-11
- **`ConfirmarPedidoWebHandler`** (Application): 404, expiración, estado, verificación y transición; idempotente si ya
  está `Confirmada`. Cubre: RF-05, RF-06, RF-07, RF-08, RF-13, RF-14, RNF-02
- **`ReenviarCodigoPedidoHandler`** (Application): 404, expiración, límite por teléfono, `Renovar` y envío. Cubre: RF-04,
  RF-09, RF-10, RF-11, RF-13, RF-14
- **`ObtenerPedidoPublicoHandler`** (Application): datos visibles sin datos personales completos. Cubre: RF-14, RF-15
- **`ExpirarPedidosPendientes` y `ServicioExpiracionPedidos`** (Application/WebApi): cada minuto, `limite = ahora −
  15 min`. Cubre: RF-12, RNF-03
- **Persistencia** (Infrastructure): `verificaciones_pedido` con FK única al pedido, `xmin` y filtro global;
  `envios_codigo` para el límite por teléfono. Cubre: RF-11, RNF-02, RNF-03
- **`PedidosPublicosController` ampliado** (WebApi). Cubre: RF-05, RF-09, RF-14, RF-15
- **`apiPedidos.ts` ampliado** (Frontend): `obtenerPedido`, `confirmarPedido` (`ErrorApi` con
  `extensiones.intentosRestantes`), `reenviarCodigo`. Cubre: RF-15, RF-17
- **`ConfirmarPedidoPagina`** (Frontend): carga con `obtenerPedido`; campo "Código" con `inputMode="numeric"`,
  `autoComplete="one-time-code"` y `maxLength=4`; "Confirmar pedido" con estado ocupado; "Reenviar código (te quedan
  {n})"; errores junto al campo; aviso de modo de pruebas; vistas de confirmado y expirado. Cubre: RF-16, RF-17, RF-18,
  RNF-05
- **`PedidoPagina` ajustada** (Frontend): al registrar vacía el carrito (015/RF-16) y navega a la confirmación.
  Cubre: RF-16

## Datos

- `verificaciones_pedido`: `id`, `restaurante_id`, `sucursal_id`, `pedido_id` (único, FK cascade), `hash_codigo
  bytea`, `sal bytea`, `generado_en timestamptz`, `vence_en timestamptz`, `intentos_restantes int`,
  `reenvios_restantes int`, `ultimo_envio_fallido bool` y `xmin` como token de concurrencia.
- `envios_codigo`: `id`, `restaurante_id`, `sucursal_id`, `pedido_id`, `telefono varchar(16)`, `enviado_en
  timestamptz`, `exito bool`; índice `(restaurante_id, telefono, enviado_en)`. Cada envío (correcto o fallido) suma
  al límite de 5 por hora.
- Respuesta del registro (015/RF-01) ampliada: `{ id, numero, estado, total, codigoEnviado, codigoPrueba? }`.
- `GET pedidos/{id}` → `{ numero, estado, total, telefonoTerminacion: "5678", verificacion: { venceEn,
  intentosRestantes, reenviosRestantes, ultimoEnvioFallido } | null }`.
- `POST pedidos/{id}/confirmacion` `{ "codigo": "4821" }` → 200 `{ numero, estado: "Confirmada" }`.
- `POST pedidos/{id}/codigo` → 200 `{ reenviosRestantes, venceEn, codigoEnviado, codigoPrueba? }`.

## Manejo de errores

- 400 `codigo`: "El código debe tener 4 dígitos"; "Código incorrecto. Te quedan {n} intentos" / "Código incorrecto.
  Pide un código nuevo", con la extensión `intentosRestantes`.
- 404 "Pedido no encontrado" (también para otra sucursal o restaurante); 404 de sucursal o restaurante como en 015.
- 409 "Tu código venció. Pide uno nuevo", "Pide un código nuevo", "Ya no puedes pedir más códigos para este pedido",
  "Tu pedido expiró. Vuelve a hacerlo", "Este pedido ya no se puede confirmar".
- 429 "Demasiados códigos para este número. Inténtalo más tarde".
- 409 por concurrencia al guardar la verificación: se reintenta una vez cargando de nuevo; si vuelve a chocar, 409
  "Inténtalo de nuevo".
- Fallo del enviador: se registra con nivel de error (sucursal y pedido, sin el código) y la respuesta lleva
  `codigoEnviado: false`.
- Frontend: errores junto al campo; error de red → "No se pudo confirmar el pedido. Inténtalo de nuevo.".

## Estrategia de pruebas

- **Domain (xUnit)**: `CodigoVerificacion` (4 dígitos con ceros a la izquierda, hash distinto con otra sal,
  comparación) (`016/RF-01`); `VerificacionPedido` (correcto; incorrecto descuenta; tercer fallo → agotado; vencido a
  los 10 min y 1 s; renovar reinicia intentos e invalida el anterior; 3 reenvíos; reenvío tras envío fallido no
  descuenta) (`016/RF-07`–`RF-10`); transiciones de `Pedido` (`016/RF-05`, `RF-12`, `RF-13`).
- **Application (xUnit, dobles)**: el registro envía una vez y no en la respuesta idempotente (`016/RF-02`); fallo de
  envío conserva el pedido (`RF-03`); `codigoPrueba` sólo con el modo de pruebas (`RF-04`); límite de 5 por hora
  (`RF-11`); expiración con reloj de prueba (`RF-12`, `RF-13`).
- **WebApi (xUnit + `FabricaApi`)**: confirmar con el código del enviador de prueba (`016/RF-05`); 400 de forma e
  incorrecto con `intentosRestantes` (`RF-06`, `RF-07`); 409 vencido, agotado, sin reenvíos, expirado (`RF-08`,
  `RF-10`, `RF-13`); 429 (`RF-11`); 404 y aislamiento A/B (`RF-14`, RNF-03); consulta sin datos personales completos
  (`RF-15`).
- **Integración (PostgreSQL)**: dos intentos simultáneos descuentan dos (`016/RNF-02`); `ExpirarPendientesAsync` sólo
  toca los pendientes web de más de 15 min de todos los restaurantes (`RF-12`).
- **Frontend (Vitest)**: `ConfirmarPedidoPagina` (campo numérico, errores, modo de pruebas).
- **Playwright simulada (`apps/web/e2e/`, 1440 y 390)**: tras registrar va a la confirmación con número, total y
  terminación del teléfono (`016/RF-16`); código incorrecto con intentos restantes, vencido y reenvío (`RF-17`);
  confirmado y expirado (`RF-18`); recargar la página conserva el estado (`RF-16`).
- **Playwright e2e-stack**: con `WHATSAPP_MODO_PRUEBAS=true`, el cliente registra un pedido, lee el código del aviso
  de modo de pruebas, se equivoca una vez, lo escribe bien y ve "¡Pedido #1 confirmado!".
- Todos los nombres llevan el prefijo `016/RF-NN:`.
