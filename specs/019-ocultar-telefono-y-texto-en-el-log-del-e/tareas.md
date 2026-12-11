---
feature: 019-ocultar-telefono-y-texto-en-el-log-del-e
estado: borrador
---
# Tareas: Ocultar teléfono y texto en el log del enviador de WhatsApp (Art. 1.5)

> **Para agentes:** se ejecuta con `/implementar`, con TDD. La tarea se cierra con
> `python3 .claude/scripts/completar-tarea.py T-01` (sólo con `comando_test` en verde). Los pasos usan casillas
> (`- [ ]`).

**Objetivo:** el log del enviador provisional de WhatsApp registra la sucursal, el teléfono enmascarado y la longitud
del texto, nunca el teléfono completo ni el contenido del mensaje.

**Arquitectura:** sólo cambia `apps/api/src/Restaurante.Infrastructure/WhatsApp/EnviadorWhatsAppRegistro.cs` (más la
documentación). `IEnviadorWhatsApp`, sus llamadores y sus dobles no se tocan.

**Stack:** .NET 10, xUnit. Sin dependencias nuevas.

**Spec:** `specs/019-ocultar-telefono-y-texto-en-el-log-del-e/requerimiento.md` y `diseno.md`.

## Restricciones globales

- Plantilla de log exacta: `WhatsApp desde {NumeroSucursal} a {TelefonoEnmascarado} ({Longitud} caracteres)`, nivel
  `Information`, una sola entrada por envío.
- Prefijo del enmascarado: exactamente `•••` (tres U+2022), seguido de los 4 últimos dígitos sólo si hay más de 4.
- Pruebas nombradas `019/RF-NN: …` o `019/RNF-NN: …` (`DisplayName`).
- Comandos `dotnet` con `PATH=/root/.dotnet:$PATH`.

## Foco de revisión

1. Que ningún valor estructurado de la plantilla (no sólo el mensaje formateado) lleve el teléfono o el texto: un
   sink estructurado (Seq, JSON) registra los argumentos aunque la plantilla no los muestre.
2. Teléfonos con formato (`+52 55 1234 4567`, guiones): el teléfono "sin formato" (`525512344567`) tampoco debe
   aparecer.
3. Teléfono nulo o vacío: no lanza.
4. Que la longitud registrada sea `texto.Length` del texto real, no del enmascarado.

---

### T-01 [RF-01, RF-02, RF-03, RF-04, RF-05]: Enviador provisional con log sin datos del cliente

**Archivos:**
- Crear: `apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/EnviadorWhatsAppRegistroTests.cs`
- Modificar: `apps/api/src/Restaurante.Infrastructure/WhatsApp/EnviadorWhatsAppRegistro.cs`
- Modificar: `docs/GLOSSARY.md` (entrada de `EnviadorWhatsAppRegistro`), `docs/context/glossary.md` (línea «log
  `Information` con sucursal, teléfono y texto»), `docs/context/architecture-map.md` (sección del enviador)

**Interfaces:**
- Consume: `MensajeCodigo.Texto(int numero, string restaurante, string codigo)` (Application, 016) y
  `TextosMotivoCancelacion.Mensaje(int numero, string motivo)` (Application, 018), sólo en las pruebas.
- Produce: `public static string EnmascararTelefono(string? telefono)` en `EnviadorWhatsAppRegistro`.

- [ ] **Paso 1: Escribir las pruebas que fallan** en `EnviadorWhatsAppRegistroTests.cs`, con un logger capturador
  propio (mismo patrón que `RegistroLogs<T>` de `Privacidad/ProveedorAvisoPrivacidadArchivosTests.cs`) que guarde
  nivel, mensaje formateado y los pares clave/valor del estado (`state` como
  `IReadOnlyList<KeyValuePair<string, object?>>`):
  - `019/RF-01: registra una sola entrada Information con sucursal, teléfono enmascarado y longitud`: con
    `("+52 55 0000 1111", "+52 55 1234 4567", texto)` hay exactamente una entrada, nivel `Information`, y el mensaje es
    `$"WhatsApp desde +52 55 0000 1111 a •••4567 ({texto.Length} caracteres)"`.
  - `019/RF-02: el log no contiene el teléfono ni el texto del código de confirmación`: texto
    `MensajeCodigo.Texto(7, "La Fonda", "123456")`; ni el mensaje ni ningún valor del estado contiene
    `"+52 55 1234 4567"`, `"525512344567"`, `"5512344567"`, `"123456"` ni `"La Fonda"`; ninguna clave del estado es
    `TelefonoCliente` ni `Texto`.
  - `019/RF-02: el log no contiene el motivo libre de la cancelación`: texto
    `TextosMotivoCancelacion.Mensaje(7, "Se fue la luz")`; ni el mensaje ni los valores contienen `"Se fue la luz"`
    ni `"Tu pedido"`.
  - `019/RF-03: enmascara con ••• y los 4 últimos dígitos` (teoría): `"+52 55 1234 4567"`, `"5512344567"`,
    `"55-1234-4567"` → `"•••4567"`; `"12345"` → `"•••2345"`.
  - `019/RF-04: con 4 dígitos o menos, vacío o nulo devuelve sólo •••` (teoría): `"4567"`, `"12"`, `"+ -"`, `""`,
    `null` → `"•••"`.
  - `019/RNF-01: el prefijo no revela la longitud del teléfono`: `"12345678"` y `"5215512344567"` dan salidas que
    empiezan por `"•••"` y miden 7 caracteres las dos.
  - `019/RF-05: EnviarAsync devuelve true`.

- [ ] **Paso 2: Ejecutar y ver el rojo**

  Run: `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~019/"`
  Expected: FAIL (no compila: `EnmascararTelefono` no existe).

- [ ] **Paso 3: Implementar** en `EnviadorWhatsAppRegistro.cs`:
  - `EnmascararTelefono`: dígitos del teléfono (`char.IsAsciiDigit`); si son más de 4, `"•••" + últimos 4`; si no,
    `"•••"`. Acepta `null`.
  - `EnviarAsync` registra
    `logger.LogInformation("WhatsApp desde {NumeroSucursal} a {TelefonoEnmascarado} ({Longitud} caracteres)", numeroSucursal, EnmascararTelefono(telefonoCliente), texto.Length)`
    y devuelve `true`.
  - Comentario XML: enviador provisional hasta HT-WA, que deja en el log la sucursal, el teléfono enmascarado y la
    longitud del texto (019, Art. 1.5). Quitar la frase de que el log es la vía por la que llega el código.

- [ ] **Paso 4: Ejecutar y ver el verde**

  Run: `PATH=/root/.dotnet:$PATH dotnet test apps/api/tests/Restaurante.Infrastructure.Tests --filter "DisplayName~019/"`
  Expected: PASS (todas las de 019).

- [ ] **Paso 5: Documentación (Art. 5, RNF-03).** En los tres documentos, sustituir «log con sucursal, teléfono y
  texto» por la nueva línea (sucursal, teléfono enmascarado `•••` + 4 últimos dígitos, longitud del texto; nunca el
  texto ni el código; 019). En `docs/GLOSSARY.md` y `docs/context/glossary.md`, añadir que con
  `WHATSAPP_MODO_PRUEBAS` apagado el código no se puede leer en ningún sitio hasta HT-WA.

- [ ] **Paso 6: Regresión.** Run: `PATH=/root/.dotnet:$PATH dotnet test apps/api` (sin filtro de categoría si
  Docker está disponible; si no, `--filter "Category!=Integracion"`).
  Expected: PASS; las suites de 016 y 018 en Application y WebApi no cambian.

- [ ] **Paso 7: Commit**

```bash
git add apps/api/src/Restaurante.Infrastructure/WhatsApp/EnviadorWhatsAppRegistro.cs apps/api/tests/Restaurante.Infrastructure.Tests/WhatsApp/EnviadorWhatsAppRegistroTests.cs docs/GLOSSARY.md docs/context/glossary.md docs/context/architecture-map.md
git commit -m "fix(019): el enviador provisional de WhatsApp no registra teléfono ni texto (Art. 1.5)"
```
