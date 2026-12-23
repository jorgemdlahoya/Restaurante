# Guía: encender el envío real de WhatsApp con Meta

Para quien opera el servidor. Al terminar, los avisos al cliente (código del pedido web, orden lista y pedido
cancelado) y las respuestas del bot salen por la **Cloud API de WhatsApp**, desde el número de cada sucursal.

Mientras no exista `WHATSAPP_ACCESS_TOKEN`, todo sigue **simulado**: los avisos sólo quedan en el log y las respuestas del
bot se guardan en el buzón de pruebas. No hay que tocar código.

Las pantallas de Meta cambian con frecuencia; si un nombre no coincide, consulta la documentación oficial:
<https://developers.facebook.com/docs/whatsapp/cloud-api>

**Antes de empezar** necesitas: el sistema publicado con HTTPS en un dominio propio, y un número de teléfono por sucursal
que puedas usar para WhatsApp Business (que reciba SMS o llamada para verificarlo).

## 1. Portafolio comercial, app de Meta y cuenta de WhatsApp Business (WABA)

1. Crea (o usa) el **portafolio comercial** de tu negocio en Meta Business. Meta puede pedirte verificar el negocio.
2. En <https://developers.facebook.com>, crea una **app** de tipo negocio y agrégale el producto **WhatsApp**. Vincúlala a
   tu portafolio comercial.
3. Al agregar WhatsApp se crea o se elige una **cuenta de WhatsApp Business (WABA)**. Las plantillas y los números
   pertenecen a esa cuenta.

## 2. Registrar el número de cada sucursal

Repite por cada sucursal:

1. En el administrador de WhatsApp de Meta Business, agrega el número de la sucursal, con el **nombre visible** que verá
   el cliente (Meta lo revisa).
2. Verifica el número con el código que Meta envía.
3. Copia el **identificador del número de teléfono** (`Phone number ID`). Es un número largo que Meta asigna; **no** es el
   teléfono.
4. En el sistema, edita la sucursal y pega ese valor en el campo **`phone_number_id (opcional)`**. Guarda.

Una sucursal sin `PhoneNumberId` no envía nada: el aviso queda como no enviado y Caja debe vocear al cliente.

## 3. Webhook (mensajes entrantes)

1. En el `.env` del servidor define `WHATSAPP_VERIFY_TOKEN` (un texto aleatorio que tú eliges) y `WHATSAPP_APP_SECRET`
   (el *App secret* de la app de Meta). Reinicia el API (`docker compose up -d api`). Sin las dos variables el webhook
   responde 404.
2. En la configuración de WhatsApp de la app de Meta, registra el webhook:
   - **URL de devolución de llamada**: `https://{dominio}/api/whatsapp/webhook`
   - **Token de verificación**: el mismo valor de `WHATSAPP_VERIFY_TOKEN`
3. Suscríbelo al campo **`messages`**.
4. Comprueba que la WABA quede suscrita a tu app (ver la documentación oficial); sin eso no llegan los mensajes.
5. Según la documentación de Meta, la app debe pasar al modo **activo (publicada)** para recibir webhooks reales y
   escribir a números reales fuera del número de pruebas; verifícalo en <https://developers.facebook.com>.

## 4. Las tres plantillas

Fuera de las 24 horas posteriores al último mensaje del cliente, Meta sólo permite **plantillas aprobadas**. Créalas en
el administrador de WhatsApp (plantillas de mensajes) de la misma WABA, **con estos nombres e idioma exactos**: el sistema
los tiene fijos.

| Nombre | Categoría | Idioma | Texto exacto |
|---|---|---|---|
| `codigo_pedido` | Autenticación | `es_MX` | Texto fijo de Meta: «*{{1}}* es tu código de verificación.», con «Este código caduca en 10 minutos.» y botón **Copiar código** |
| `orden_lista` | Utilidad | `es_MX` | `¡Hola {{1}}! Tu orden #{{2}} está lista. Ya puedes pasar a recogerla.` |
| `pedido_cancelado` | Utilidad | `es_MX` | `Tu pedido #{{1}} fue cancelado. Motivo: {{2}}.` |

Notas:

- En `codigo_pedido` no se escribe el cuerpo: Meta lo pone. Elige entrega del código por el botón **Copiar código** y
  activa la caducidad de **10 minutos**. El sistema manda el código para el cuerpo y para el botón.
- En `orden_lista`, `{{1}}` es el nombre del cliente y `{{2}}` el número de pedido.
- En `pedido_cancelado`, `{{1}}` es el número de pedido y `{{2}}` el motivo (el sistema le quita el punto final para que
  no quede doble).
- Meta puede pedir ejemplos de cada variable; usa datos ficticios (p. ej. `Ana`, `12`, `Sin ingredientes`).
- Espera a que las tres aparezcan como **aprobadas** antes de encender el envío.

## 5. Token permanente y encendido

1. En la configuración del portafolio comercial, crea un **usuario del sistema** y asígnale la app y la WABA.
2. Genera su token para la app, sin caducidad, con el permiso **`whatsapp_business_messaging`**. No uses el token temporal
   de la página de inicio de la app: caduca en horas.
3. Ponlo en el `.env` **del servidor**:

   ```
   WHATSAPP_ACCESS_TOKEN=<token-del-usuario-del-sistema>
   ```

4. Reinicia el API para que lea la variable: `docker compose up -d api`. En el log de arranque debe aparecer
   `Envío de WhatsApp: real (Cloud API)`.

El token es un secreto: no lo subas al repositorio, no lo pegues en chats ni capturas. Si se filtra, revócalo en Meta,
genera otro y reinicia el API. Para volver al modo simulado, deja la variable vacía y reinicia.

## 6. Primera prueba con el número de pruebas de Meta

La app incluye un **número de pruebas** que sólo envía a teléfonos que agregues como destinatarios permitidos.

1. En la configuración de WhatsApp de la app, agrega tu teléfono como destinatario y copia el `Phone number ID` del número
   de pruebas.
2. Pon ese `PhoneNumberId` en una sucursal de prueba y enciende el token (paso 5).
3. Las plantillas propias pertenecen a una WABA: el número de pruebas usa la WABA de pruebas, así que para probar los tres
   avisos créalas también ahí, o prueba los avisos con el número real.
4. Escribe al número desde tu teléfono y comprueba que el bot responde.
5. Haz un pedido web de prueba con tu teléfono y comprueba que llega el código; márcalo como **Lista** en Cocina y
   verifica el aviso. Si no sale, el aviso de «vocear al cliente» aparece en Caja.
6. Si algo no llega, revisa el log del API: cada fallo deja la sucursal, el teléfono enmascarado, el tipo de mensaje y el
   **código de error** de Meta. Búscalo en la documentación oficial.

Si Meta rechaza el envío a un teléfono de México, comprueba cómo quedó registrado en los destinatarios permitidos: el
sistema envía `52` seguido de los 10 dígitos.

Cuando todo funcione, cambia la sucursal al `PhoneNumberId` del número real.

## 7. Precio por mensaje

Meta cobra según el tipo de plantilla y el país. Consulta la tarifa vigente en
<https://developers.facebook.com/docs/whatsapp/pricing> y revisa que la cuenta tenga un método de pago configurado.
