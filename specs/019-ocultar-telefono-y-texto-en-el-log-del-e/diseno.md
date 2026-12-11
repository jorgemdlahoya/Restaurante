---
feature: 019-ocultar-telefono-y-texto-en-el-log-del-e
estado: borrador
---
# Diseño: Ocultar teléfono y texto en el log del enviador de WhatsApp (Art. 1.5)

## Enfoque elegido y alternativas descartadas

**Elegido: cambiar sólo `EnviadorWhatsAppRegistro`** (Infrastructure). La línea de log pasa de
`WhatsApp desde {NumeroSucursal} a {TelefonoCliente}: {Texto}` a
`WhatsApp desde {NumeroSucursal} a {TelefonoEnmascarado} ({Longitud} caracteres)`, con el enmascarado en una función
pura `EnmascararTelefono`, probada por separado. La interfaz y los tres llamadores no cambian.

Descartadas:
- **Dejar el código de confirmación en el log y ocultar el resto:** era más práctico mientras no haya WhatsApp real,
  pero deja una excepción al Art. 1.5. El usuario eligió ocultarlo todo.
- **Ampliar `IEnviadorWhatsApp` con el id del pedido y el tipo de mensaje** para que la línea de log sea correlable:
  toca la interfaz, los tres llamadores y sus dobles por una traza que los registros de error de los llamadores ya
  dan (id del pedido, sucursal y tipo). El enviador real (HT-WA) decidirá su propia traza.
- **Bajar la línea a `Debug` en vez de enmascarar:** los datos seguirían en el log si alguien sube el nivel; el
  Art. 1.5 no depende del nivel.

## Arquitectura

Sin cambios de capas. `Restaurante.Infrastructure/WhatsApp/EnviadorWhatsAppRegistro.cs` sigue registrado como
singleton de `IEnviadorWhatsApp` en `DependencyInjection.cs`. No hay cambios en Domain, Application, WebApi ni web.

## Componentes

- **`EnviadorWhatsAppRegistro.EnviarAsync`** (Infrastructure): escribe una única línea `Information` con la plantilla
  `WhatsApp desde {NumeroSucursal} a {TelefonoEnmascarado} ({Longitud} caracteres)`, donde `Longitud` es
  `texto.Length`; nunca pasa `telefonoCliente` ni `texto` (ni fragmentos suyos) al logger; devuelve `true`. Se
  actualiza su comentario XML: ya no dice que el log sea la vía por la que llega el código. Cubre: RF-01, RF-02, RF-05
- **`EnviadorWhatsAppRegistro.EnmascararTelefono(string? telefono) → string`** (`public static`, misma clase; Infrastructure no expone internos a sus pruebas): toma
  sólo los dígitos del teléfono; con más de 4 dígitos devuelve `"•••"` + los 4 últimos; con 4 o menos, vacío o nulo,
  devuelve `"•••"`. El prefijo es siempre `"•••"` (tres U+2022). Cubre: RF-03, RF-04, RNF-01
- **Documentación** (Art. 5): `docs/GLOSSARY.md` (entrada de `EnviadorWhatsAppRegistro`), `docs/context/glossary.md`
  (línea «log `Information` con sucursal, teléfono y texto») y `docs/context/architecture-map.md` (sección del
  enviador) describen la nueva línea y el enmascarado. Cubre: RNF-03
- **Contrato sin cambios**: `IEnviadorWhatsApp`, `ServicioCodigoPedido`, `CancelarPedidoCajaHandler` y sus pruebas
  no se tocan. Cubre: RNF-02

## Datos

Sin cambios de esquema ni de configuración. Ejemplos del enmascarado:

| Entrada | Salida |
|---|---|
| `+52 55 1234 4567` | `•••4567` |
| `5512344567` | `•••4567` |
| `55-1234-4567` | `•••4567` |
| `4567` | `•••` |
| `""` o `null` | `•••` |

## Manejo de errores

El enviador no lanza: `EnmascararTelefono` acepta nulo y vacío. El comportamiento ante fallos de los llamadores
(excepción → `false`, log de error sin datos personales) es el de 016 y 018, sin cambios.

## Estrategia de pruebas

- **Infrastructure.Tests (xUnit, unitarias, sin PostgreSQL)**, en `tests/Restaurante.Infrastructure.Tests/WhatsApp/`,
  con un logger capturador como el `RegistroLogs<T>` que ya usa `ProveedorAvisoPrivacidadArchivosTests` (mensaje
  formateado y valores de la plantilla):
  - `019/RF-01`: una sola entrada `Information` con la sucursal, `•••4567` y `(N caracteres)` con la longitud real.
  - `019/RF-02`: con el teléfono `+52 55 1234 4567` y el texto real de 016 (`MensajeCodigo.Texto` con un código
    `123456`) y el de 018 (`TextosMotivoCancelacion.Mensaje` con motivo «Otro» `Se fue la luz`), ni el mensaje formateado ni ningún valor de la
    plantilla contiene el teléfono completo (con y sin formato), el código ni el motivo.
  - `019/RF-03` y `019/RF-04`: teoría con los casos de la tabla de Datos.
  - `019/RNF-01`: teléfonos de 8 y de 13 dígitos dan el mismo prefijo `•••` y la misma longitud de salida.
  - `019/RF-05`: `EnviarAsync` devuelve `true`.
- **Regresión:** las suites de Application y WebApi existentes (016, 018) siguen en verde sin cambios, porque usan
  dobles del enviador.
- **Sin pruebas de interfaz:** no hay cambios visibles (ninguna tarea `UI: sí`); la suite e2e-stack existente se
  ejecuta en la última aceptación como siempre.
