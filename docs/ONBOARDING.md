# Onboarding

Cómo levantar el sistema (feature 001-plataforma-base: API de usuarios y autenticación) y
ejecutar las pruebas. Todos los comandos se ejecutan desde la **raíz del repositorio**.

## Requisitos previos

- **Docker** con Docker Compose v2 (para levantar el sistema y para las pruebas `Integracion`).
- **SDK de .NET 10** (para compilar y probar la API fuera de Docker).
- **Node 18+ con npm** (para `apps/web`).

## Levantar el sistema con Docker

1. Crea tu archivo de entorno a partir de la plantilla:

   ```bash
   cp .env.example .env
   ```

2. Edita `.env` y sustituye cada *placeholder* `<...>`:
   - `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`. La cadena de conexión de la API
     (`DB_CONNECTION_STRING`) la compone `docker-compose.yml` con estos tres valores (host `db`,
     puerto 5432), por lo que no se define en `.env`. La contraseña **no debe contener `;`**.
   - `JWT_SIGNING_KEY`: clave aleatoria de **al menos 32 caracteres**.
   - `CORS_ALLOWED_ORIGINS`: orígenes separados por comas (por defecto
     `http://localhost:5173,http://localhost:8080`).
   - `ADMIN_USERNAME` y `ADMIN_PASSWORD`: administrador inicial, que se crea al primer arranque.
   - Opcionales del bot de WhatsApp (023): `WHATSAPP_VERIFY_TOKEN`, `WHATSAPP_APP_SECRET` y `WEB_PUBLIC_URL`; ver
     [Menú por WhatsApp](#menú-por-whatsapp-webhook-y-buzón-simulado).

   `.env` está en `.gitignore`; nunca lo subas al repositorio.

3. Levanta la base de datos y la API:

   ```bash
   docker compose up
   ```

   La API aplica las migraciones al arrancar (`APPLY_MIGRATIONS=true`) y crea el administrador
   inicial. Escucha en `http://localhost:5000`. El servicio `web` (nginx con la interfaz
   compilada, `apps/web/Dockerfile`) escucha en `http://localhost:8080` y reenvía `/api/` y
   `/health` a la API; úsalo con `docker compose up -d --build`. Los tableros de Cocina y Caja
   (017) reciben los avisos en tiempo real por un WebSocket de SignalR
   (`/api/r/{slug}/s/{sucursal}/tablero/tiempo-real`) a través del mismo proxy: `nginx.conf` reenvía
   `Upgrade`/`Connection` en `/api/` (HTTP/1.1, `proxy_read_timeout 1h`). Si pones otro proxy delante,
   también debe dejar pasar WebSocket; si no, SignalR cae a LongPolling. El WebSocket lleva el JWT en la query
   (`?access_token=`): `nginx.conf` lo sustituye por `[redactado]` en su access log (`log_format sin_token`) y
   cualquier proxy delante debe hacer lo mismo. El error log de nginx, con el nivel `error`, sí cita la URL
   completa de las peticiones que fallan contra la API: no lo envíes a un agregador compartido.

4. Comprueba que está viva:

   ```bash
   curl -i localhost:5000/health
   ```

   Debe responder `200` (si la base de datos no es accesible responde `503`).

La imagen de la API (`apps/api/Dockerfile`) instala `tzdata` en la etapa de ejecución: la imagen
`aspnet` no trae la base de zonas horarias IANA y sin ella `TimeZoneInfo` no resuelve
`America/Mexico_City` ni las demás zonas de las sucursales (horario y estado de atención).

Para parar: `docker compose down` (añade `-v` para borrar también el volumen `datos-db`).

### Al desplegar la feature 004 (usuarios y sucursales)

La migración de la 004 es aditiva (RNF-04), pero tiene dos efectos visibles:

- **Todas las sesiones abiertas terminan**: cada usuario recibe un sello de sesión nuevo, los
  tokens previos dejan de valer y todo el mundo debe volver a iniciar sesión.
- **El personal existente queda sin sucursales**: los usuarios que no son administrador general
  (administrador de sucursal, cajero, cocinero) conservan su rol, pero no pueden entrar
  («No tienes sucursales activas…») hasta que un administrador general les asigne sucursales
  desde la pantalla **Usuarios** (`/r/<slug>/usuarios`, botón *Editar*). La asignación no es
  automática; hazla justo después del despliegue.

## Ejecutar la API sin compose

La API lee `DB_CONNECTION_STRING` del entorno del proceso; compose la construye por ti, pero si
arrancas la API a mano (`dotnet run --project apps/api/src/Restaurante.WebApi`) debes exportarla
junto con el resto de variables obligatorias:

```bash
export DB_CONNECTION_STRING="Host=localhost;Port=5432;Database=<POSTGRES_DB>;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>"
export JWT_SIGNING_KEY="<clave-aleatoria-de-al-menos-32-caracteres>"
export CORS_ALLOWED_ORIGINS="http://localhost:5173"
export ADMIN_USERNAME="<usuario-administrador>"   # 3-50 caracteres: letras, números, . _ -
export ADMIN_PASSWORD="<contrasena-del-administrador>"   # mínimo 8 caracteres
```

Sin `DB_CONNECTION_STRING` (o con otra variable obligatoria ausente) la API se niega a arrancar y
lo indica en el log.

## Avisos de privacidad por restaurante

El aviso de privacidad de cada restaurante vive en archivos JSON de `apps/api/avisos/` (guía
completa y formato en `apps/api/avisos/README.md`). Compose monta esa carpeta en `/app/avisos` como
sólo lectura y define `AVISOS_PRIVACIDAD_DIR=/app/avisos`; fuera de compose la variable es opcional
(por defecto, la carpeta `avisos` junto a la aplicación) y nunca impide el arranque.

- `{slug}.json`: aviso del restaurante con ese slug; si existe, gana.
- `_predeterminado.json`: respaldo para restaurantes sin archivo propio, con datos ficticios.
  **Sólo para QA/staging** y la suite completa; en producción se quita del servidor.
- **Producción:** Compose monta por defecto `./apps/api/avisos`, que trae `_predeterminado.json`. Define
  `AVISOS_PRIVACIDAD_HOST_DIR` (ver `.env.example`) con una carpeta propia del servidor, sin
  `_predeterminado.json`, para no publicar el aviso ficticio.
- **Recarga sin reiniciar:** la API compara la fecha de modificación en cada consulta; basta con
  reemplazar el archivo.
- **Alerta en el log:** si el archivo nuevo es inválido se sigue sirviendo la última versión válida
  y se escribe un `Warning` con la ruta y los errores (`Error` si nunca hubo una versión válida).
  Revisa el log tras editar un aviso.

## Código de confirmación por WhatsApp y modo de pruebas

Al registrar un pedido web la API genera un código de confirmación de 4 dígitos y lo "envía" por WhatsApp desde el
número de la sucursal (016). Con `WHATSAPP_ACCESS_TOKEN` se envía de verdad por la Cloud API (031, ver
[la guía de Meta](guias/whatsapp-meta.md)). Sin él (lo normal en local) el envío es simulado con
`EnviadorWhatsAppRegistro`: deja en el log (`Information`) sólo la sucursal, el teléfono enmascarado (`•••` + 4 últimos
dígitos) y la longitud del texto, nunca el texto ni el código (019), y lo da por enviado; con `WHATSAPP_MODO_PRUEBAS`
apagado el código no se puede leer en ningún sitio. La respuesta del registro lleva `codigoEnviado`.

- `WHATSAPP_MODO_PRUEBAS` (opcional, `false` por defecto): con `true` (sin distinguir mayúsculas), el registro y el
  reenvío devuelven además `codigoPrueba` con el código en claro y la página lo muestra; cualquier otro valor o su
  ausencia lo apaga y el campo no aparece en el JSON. Compose la toma de `.env` (`${WHATSAPP_MODO_PRUEBAS:-false}`).
  **Sólo para QA/staging y la suite completa**; en producción, siempre `false`.
- Límite: 5 códigos enviados con éxito por teléfono y restaurante en la última hora; el siguiente registro con ese
  teléfono responde 429 "Demasiados códigos para este número. Inténtalo más tarde".

## Menú por WhatsApp: webhook y buzón simulado

El cliente escribe al número de WhatsApp de una sucursal y el bot (023) le responde con la bienvenida, las categorías,
los platillos y su detalle, o atiende la baja de avisos (`BAJA`). Meta avisa de cada mensaje al webhook
`POST /api/whatsapp/webhook`; la API lo guarda en la **bandeja de entrada**, responde 200 al instante y un proceso en
segundo plano (cada 2 s) lo atiende. Con `WHATSAPP_ACCESS_TOKEN` (secreto, opcional; 031) las respuestas salen por la Cloud
API; sin él se guardan en el **buzón simulado** (24 h) con el mismo JSON que se mandaría a `/messages`. No definas el token en
local ni en QA: enviaría mensajes reales. Trámite con Meta: [guía](guias/whatsapp-meta.md).

Variables de entorno (todas opcionales; compose las toma de `.env`, ver `.env.example`):

- `WHATSAPP_VERIFY_TOKEN`: token que Meta devuelve en la verificación `GET /api/whatsapp/webhook`
  (`hub.mode=subscribe`, `hub.verify_token`, `hub.challenge`). Texto aleatorio que tú eliges y capturas también en la app de
  Meta.
- `WHATSAPP_APP_SECRET`: secreto de la app de Meta; cada `POST` debe traer `X-Hub-Signature-256: sha256=<hmac>`, el
  HMAC-SHA256 hexadecimal en minúsculas de los bytes exactos del cuerpo. Sin firma válida, 401; cuerpos de más de 1 MB, 413.
- **Sin una de las dos, el webhook no existe** (GET y POST dan 404) y la API lo avisa al arrancar (`Warning`, sólo con los
  nombres de las variables). Nunca pongas valores reales en el repositorio ni en `.env.example`.
- `WEB_PUBLIC_URL`: URL absoluta http(s) de la web, sin parámetros (p. ej. `https://app.ejemplo.com`); el bot arma con
  ella el enlace `{WEB_PUBLIC_URL}/r/{slug}/aviso-de-privacidad`. Si falta se usa el primer origen de
  `CORS_ALLOWED_ORIGINS`; si está mal escrita, la API no arranca.

Cómo probarlo en local (sin Meta):

1. Define `WHATSAPP_VERIFY_TOKEN`, `WHATSAPP_APP_SECRET` y `WHATSAPP_MODO_PRUEBAS=true` en `.env` y recrea la API
   (`docker compose up -d api`). Asigna a una sucursal su `phone_number_id` (pantalla de sucursales o `PUT`).
2. Firma una notificación de ejemplo y envíala siguiendo `docs/context/http/whatsapp.http` (`openssl dgst -sha256 -hmac
   "$WHATSAPP_APP_SECRET" notificacion.json`; envía el archivo con `curl --data-binary`, sin reformatearlo).
3. Un par de segundos después consulta las respuestas del bot:
   `GET /api/pruebas/whatsapp/mensajes?telefono=%2B525511112222` (`[{ fecha, tipo, contenido }]`). Este endpoint
   **sólo existe con `WHATSAPP_MODO_PRUEBAS=true`** (si no, 404) y no pide token: úsalo sólo en QA/staging.

Art. 1.5: ni el registro ni los errores llevan teléfonos completos ni textos de mensajes; los teléfonos salen enmascarados.

## Recuperar el acceso de administrador

El sistema impide dejar el último administrador activo (RF-17) y el administrador inicial
sólo se crea cuando no existe ningún administrador de plataforma (RF-09; el filtro global por
restaurante hace que sólo se cuenten los usuarios sin restaurante), así que **no se vuelve a sembrar**. Si aun así
se pierde el acceso (p. ej. dos administradores que se degradan o desactivan a la vez), la
**única vía de recuperación** es reactivar y promover un usuario existente directamente en la base
de datos, con el sistema levantado:

```bash
docker compose exec db psql -U <POSTGRES_USER> -d <POSTGRES_DB> -c \
  "UPDATE usuarios SET activo = true, rol = 'administrador_general' WHERE nombre_usuario_normalizado = '<usuario>';"
```

Sustituye `<POSTGRES_USER>` y `<POSTGRES_DB>` por los valores de tu `.env` y `<usuario>` por el
nombre del usuario **en minúsculas**. Debe responder `UPDATE 1`; después inicia sesión con él.

## Levantar el frontend

El frontend (React + TypeScript + Vite) vive en `apps/web`. Con la API en `http://localhost:5000`:

```bash
cd apps/web
npm install
npm run dev      # http://localhost:5173 (proxy de /api, con WebSocket, y /health hacia http://localhost:5000)
npm run build    # tsc --noEmit && vite build
```

`VITE_API_URL` (opcional) fija la URL base de la API; sin ella se usan rutas relativas con el proxy.
Las pruebas de Playwright (`npx playwright test`) arrancan solas el servidor de Vite en el puerto 5173.

### Probar el tablero de Caja y Cocina en local (017)

1. Levanta la base de datos y la API (compose o `dotnet run`, ver arriba) con `WHATSAPP_MODO_PRUEBAS=true`
   para poder confirmar pedidos (sin token de WhatsApp es la única forma de ver el código), y `npm run dev` en `apps/web`.
2. Como administrador de plataforma crea un restaurante; entra como su administrador, crea una sucursal con
   horario abierto, categorías y platillos.
3. Abre en dos pestañas `http://localhost:5173/r/<slug>/tablero/cocina` y `.../tablero/caja` (con una sola
   sucursal entran directo; con varias aparece el selector `Sucursal`). Cada pestaña mantiene su propia sesión
   (`sessionStorage`): inicia sesión en ambas. También están `Cocina` y `Caja` en el menú lateral (botón «Abrir menú» del encabezado).
4. En una ventana sin sesión abre `http://localhost:5173/r/<slug>/s/<sucursal>`, arma un pedido, envíalo y
   confírmalo con el código que muestra la página. El pedido aparece solo en ambas pestañas.
5. En Cocina pulsa `Iniciar preparación` y `Lista`; en Caja cobra con `Pagado` → `Sí, cobrado` y entrega con
   `Entregada`. Para ver la reconexión, detén la API: aparece `Sin conexión en tiempo real. Reconectando…` y,
   al volver, el tablero se recarga solo. `Activar sonido` avisa con un tono cada pedido nuevo.

Peticiones de ejemplo en `docs/context/http/tablero.http`.

### Probar la cancelación de pedidos en local (018)

Con el mismo entorno que el tablero (API con `WHATSAPP_MODO_PRUEBAS=true` y `npm run dev`):

1. **Desde Caja:** con un pedido `Nuevo` o `En preparación` (confírmalo y, si quieres, pulsa `Iniciar
   preparación` en Cocina), pulsa `Cancelar` en su tarjeta de Caja, elige un motivo (`Otro` pide escribirlo,
   hasta 200 caracteres) y `Sí, cancelar pedido`. El pedido sale de Cocina y de Caja sin recargar y Caja muestra
   `Pedido #N cancelado. Se avisó al cliente.`; el WhatsApp al cliente (`Tu pedido #N fue cancelado. Motivo: …`)
   lo "envía" `EnviadorWhatsAppRegistro`, que sólo deja constancia del envío en el log (sin el texto) y siempre lo da por enviado. Si el envío fallara, el aviso
   diría `… No se pudo avisar al cliente: llámale al {teléfono}.`. Si el pedido ya estaba cobrado, el diálogo
   recuerda devolver el total.
2. **Desde el cliente:** envía un pedido y, en la página del código (`/r/<slug>/s/<sucursal>/pedido/<id>/confirmar`),
   pulsa `Cancelar pedido` → `Sí, cancelar` antes de confirmarlo: la página muestra `Pedido #N cancelado` y el
   pedido nunca llega a los tableros.

Si levantas la API con `dotnet run`, exporta también `AVISOS_PRIVACIDAD_DIR=$PWD/apps/api/avisos` (desde la raíz):
sin el aviso de privacidad la página `Tu pedido` no muestra el formulario y no se puede enviar el pedido.
Peticiones de ejemplo en `docs/context/http/tablero.http` y `docs/context/http/pedidos.http`.

### Probar la cola de impresión en local, simulando el teléfono (021)

Con el mismo entorno que el tablero (API con `WHATSAPP_MODO_PRUEBAS=true` y `npm run dev`); la app de impresión
real vive aparte, así que el teléfono se simula con `docs/context/http/impresion.http`:

1. Como administrador, abre `http://localhost:5173/r/<slug>/impresoras` (opción `Impresoras` del menú lateral),
   pulsa `Agregar impresora`, escribe el nombre, elige `58 mm` u `80 mm` y las estaciones (`Mostrador` y `Cocina`
   vienen marcadas) y `Guardar`. El diálogo `Código de vinculación` muestra el código **una sola vez**: cópialo
   (`Copiar`) antes de `Listo`; si lo pierdes, usa `Regenerar código`.
2. En `impresion.http` ajusta `@slug` y `@sucursal` (la sección de impresoras trae valores de ejemplo,
   `la-esquina` y `centro`), pega el código en `@codigo` (sólo en local; no lo commitees) y pega tus credenciales en la
   petición `login` (sólo hace falta para registrar impresoras desde el archivo).
3. Confirma un pedido web (`Tu pedido` → código de WhatsApp): se crea un trabajo por cada estación atendida.
   `Listar los trabajos disponibles` (`GET …/impresion/trabajos`, cabecera `X-Codigo-Dispositivo`) los muestra
   `Pendiente` con el `numeroOrden`.
4. `Reclamar un trabajo` (`POST …/trabajos/{id}/reclamo`) lo deja `Enviado` a nombre de esa impresora; otra
   impresora con otro código recibe `409 El trabajo ya lo tomó otro dispositivo.`. Sin informar resultado, el reclamo
   vence a los 2 minutos y el trabajo vuelve a la cola.
5. `Informar el resultado` (`POST …/resultado` con `{ "impreso": true }`) lo pasa a `Impreso` y sale de la cola;
   con `false` queda `Fallido` y vuelve a la cola.
6. Ver el ticket (022): `Reclamar un trabajo` ahora responde `ticket` (base64) con los bytes ESC/POS listos para la impresora. Para leerlo
   como texto, copia el valor de `ticket` y decodifícalo (CP858 es la página de códigos de la impresora):

   ```bash
   echo "<ticket>" | base64 -d | iconv -f CP858 -t UTF-8
   ```

   Verás los renglones del ticket (`ORDEN #N`, `Cliente: …`, `TOTAL`, `IVA incluido: $X`; el de `Cocina` no lleva `$`), pero también **bytes de
   control** (`ESC @`, `ESC t`, alineación, doble tamaño y el corte final) que la terminal muestra como símbolos raros o desaparecidos: es normal.
   Reclamar un trabajo de un pedido cancelado en caja responde `409 El pedido de este trabajo fue cancelado.` y ese trabajo ya no aparece en la cola.

Prueba automática contra el sistema real: `apps/web/e2e-stack/impresion.spec.ts` y `ticket.spec.ts` (ver más abajo).

## Ejecutar las pruebas

- **Suite habitual** (`comando_test` de `harness.config.json`; no necesita Docker):

  ```bash
  (cd apps/web && npx vitest run --passWithNoTests && npx playwright test --pass-with-no-tests) \
    && dotnet test apps/api --filter "Category!=Integracion"
  ```

- **Suite de integración** (PostgreSQL real con Testcontainers; **requiere Docker en marcha**):

  ```bash
  dotnet test apps/api --filter "Category=Integracion"
  ```

- **Suite de punta a punta contra el sistema levantado** (`comando_e2e_stack`; requiere
  `docker compose up -d --build` en marcha). La prueba de alta de restaurante necesita
  `ADMIN_USERNAME` y `ADMIN_PASSWORD`, así que exporta `.env` antes:

  ```bash
  set -a; . ./.env; set +a
  dotnet test apps/api --filter "Category=Integracion" \
    && (cd apps/web && npx playwright test --config playwright.stack.config.ts)
  ```

  `E2E_BASE_URL` (por defecto `http://localhost:8080`) apunta a la interfaz y `E2E_API_URL`
  (por defecto `http://localhost:5000`) a la API.

  **Limpieza de los datos de prueba (034).** La suite completa borra los restaurantes cuyo slug empieza por
  `e2e-` al empezar y al terminar, con `scripts/limpiar_datos_prueba.sql` dentro del servicio `db`; nunca toca
  los demás, ni `rinconsitocdmx`, ni el administrador de plataforma. Necesita `docker compose` levantado desde la
  raíz del repositorio, y limpia siempre la base de ese `docker compose` local, aunque `E2E_BASE_URL` o
  `E2E_API_URL` apunten a otro servidor. Un restaurante real nunca debe tener un slug que empiece por `e2e-`: se
  borraría en la siguiente ejecución. Si la limpieza falla, la suite falla con
  `La limpieza de los datos de prueba falló: <motivo>`. Para omitirla (por ejemplo, para inspeccionar los datos o
  si el sistema no corre con ese `docker compose`), exporta `E2E_LIMPIEZA=no`.

  También puedes correr el script a mano desde la raíz del repositorio. Sin `accion` es una vista previa que no
  borra nada; con `-v accion=COMMIT` borra:

  ```bash
  # Vista previa
  docker compose exec -T db sh -c 'psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' \
    < scripts/limpiar_datos_prueba.sql
  # Borrado
  docker compose exec -T db sh -c 'psql -v ON_ERROR_STOP=1 -v accion=COMMIT -U "$POSTGRES_USER" -d "$POSTGRES_DB"' \
    < scripts/limpiar_datos_prueba.sql
  ```

  Toda tabla nueva con datos de un restaurante debe añadirse a `scripts/limpiar_datos_prueba.sql`, la única
  definición de qué se borra.

  Qué cubre la suite completa (`apps/web/e2e-stack/`):
  - `salud.spec.ts`: `/health` responde 200 en el sistema levantado.
  - `limpieza.spec.ts` (034/RF-01, RF-03): da de alta `e2e-limp-<marca>`, lo borra con la limpieza acotada a su
    propio slug y comprueba que desaparece de la plataforma (`identidad` → 404) sin cambiar los restaurantes sin
    prefijo `e2e-`. Se omite con `E2E_LIMPIEZA=no`.
  - `restaurante.spec.ts` (002): la plataforma da de alta un restaurante y su administrador entra en `/r/<slug>/login`.
  - `sucursales.spec.ts` (003/RF-01, RF-12): el administrador general crea la sucursal `Centro` desde
    `Sucursales`, guarda su horario de lunes a domingo 00:00–23:59 y `GET /api/r/<slug>/s/centro/estado`
    (sin token) responde 200 con `abierta` booleano. Comprueba de paso que la imagen de la API resuelve las
    zonas horarias IANA (`tzdata`).
  - `usuarios.spec.ts` (004/RF-01, RF-20, RF-13): en dos contextos de navegador, el administrador
    general crea las sucursales `Centro` y `Norte` y un cajero con ambas desde `Usuarios`; el cajero
    entra, elige sucursal en `/r/<slug>/elegir-sucursal` y llega al inicio con el selector `Sucursal`;
    al desactivarlo, su siguiente petición autenticada recibe 401 y vuelve al login con el aviso
    «Tu sesión terminó. Vuelve a iniciar sesión.».
  - `categorias.spec.ts` (005/RF-01, RF-05, RF-07): el administrador general entra a `Menú`, crea las
    categorías `Bebidas` (orden 1) y `Pozoles` (orden 2), edita `Bebidas` a orden 3 y comprueba que
    `Pozoles` queda en la primera fila, elimina `Bebidas` confirmando y vuelve a crear `Bebidas`
    (orden 2), reutilizando el nombre.
  - `platillos.spec.ts` (006/RF-01, RF-09, RF-12): el administrador general crea la categoría `Pozoles`,
    abre `Platillos` y crea `Pozole rojo` con precio `120` y los ingredientes `Crema` y `Cebolla` (la tabla muestra `2`);
    al eliminar `Pozoles` ve «Esta categoría tiene 1 platillo» y cancela; elimina `Pozole rojo`
    confirmando y entonces `Pozoles` se elimina y desaparece.
  - `variantes.spec.ts` (007/RF-10): el administrador general crea la categoría `Bebidas` y el platillo
    `Agua de horchata` con `Precio` `25`, abre `Variantes` y ve `Regular` con `$25.00`; agrega `1 litro`
    a `45.50` (queda después de `Regular`), elimina `Regular` confirmando y al intentar eliminar `1 litro`
    ve «No se puede eliminar la única variante del platillo».
  - `directorio.spec.ts` (008/RF-01, RF-05): el administrador general crea las sucursales `Centro` y `Norte`
    y desactiva `Norte`; en un contexto de navegador nuevo, sin sesión, `/r/<slug>` muestra «Nuestras
    sucursales» con la tarjeta `Centro` y su enlace `wa.me` (`target="_blank"`) y no muestra `Norte`.
  - `modificadores.spec.ts` (009/RF-10): el administrador general crea la categoría `Pozoles` y el platillo
    `Pozole rojo` con precio `120`, crea el grupo `Picoso` (mínimo 0, máximo 1) desde `Modificadores`, lo
    agrega a `Todo el platillo` desde la fila del platillo y lo ve en esa sección; en el catálogo la columna
    `Platillos` muestra `1` y al intentar eliminarlo confirmando ve «El grupo está en uso: desvincúlalo
    primero o desactívalo».
  - `disponibilidad.spec.ts` (010/RF-02): el administrador general crea las sucursales `Centro` y `Norte`, la
    categoría `Pozoles`, el platillo `Pozole rojo` con precio `120` y un cocinero asignado sólo a `Norte`; en
    `Agotados`, con `Centro`, pulsa `Agotado` en el platillo y lo ve `Disponible`; con `Norte` sigue disponible.
    En un contexto de navegador nuevo, el cocinero entra, abre `Agotados` y ve `Sucursal: Norte` (sin selector)
    con el platillo disponible: agotar en una sucursal no lo agota en otra.
  - `opciones.spec.ts` (011/RF-14): el administrador general crea el grupo `Salsas` (mínimo 1, máximo 2) desde
    `Modificadores` y ve `Incompleto` con `0` en `Opciones`; en `Opciones` ve el aviso «Este grupo pide elegir 1
    y sólo tiene 0 opciones activas: no se muestra a los clientes.», agrega `Verde` (costo `0`, orden `1`) y
    `Roja` (costo `5`, orden `2`) y ve `Sin costo` y `$5.00`; el aviso desaparece y en el catálogo `Salsas`
    muestra `2` y ya no `Incompleto`.
  - `menuPublico.spec.ts` (012/RF-12): el administrador general crea la sucursal `Centro` abierta todo el día,
    la categoría `Bebidas` con `Agua de jamaica` (`33.33`) y `Pozoles` con `Pozole` (variantes `Chico` `95.00` y
    `Grande` `120.00`). En un contexto de navegador nuevo, sin sesión, `/r/<slug>` → `Pedir en línea` muestra
    ambos platillos (`Pozole` con `Desde $95.00`); al pulsar 3 veces `Agregar uno de Agua de jamaica` la barra
    muestra `Total a pagar` `$99.99` y `3 artículos`, y `Continuar` abre `Tu pedido` con la línea y el total
    `$99.99`.
  - `eleccion.spec.ts` (013/RF-10): el administrador general crea la sucursal `Centro` abierta todo el día, la
    categoría `Pozoles` con `Pozole` (variantes `Chico` `95.00` y `Grande` `120.00`), el grupo `Salsa` (de 1 a 1;
    `Verde` y `Roja` sin costo) vinculado a `Todo el platillo` y el grupo `Extras` (hasta 2; `Queso` `$10.00`)
    vinculado a `Grande`. En un contexto de navegador nuevo, sin sesión, `/r/<slug>/s/centro` → `Elegir Pozole`
    abre el panel; el cliente elige `Grande`, `Roja` y `Queso`, sube la cantidad a 2, ve `$260.00` y pulsa
    `Agregar al pedido`; la barra muestra `2 artículos` y `$260.00` y `Continuar` abre `Tu pedido` con la línea
    `Grande · Salsa: Roja · Extras: Queso`.
  - `avisoPrivacidad.spec.ts` (014/RF-08): la plataforma crea un restaurante nuevo (sin archivo propio); en un
    contexto de navegador nuevo, sin sesión, `/r/<slug>` → enlace `Aviso de privacidad` abre
    `/r/<slug>/aviso-de-privacidad` con el título `Aviso de Privacidad`, `Última actualización: 10 de noviembre de 2026`
    y la sección `Datos personales que recabamos`, tomados de `apps/api/avisos/_predeterminado.json`. Requiere
    que la API tenga montada la carpeta de avisos (`AVISOS_PRIVACIDAD_DIR`).
  - `registroPedido.spec.ts` (015/RF-16): el administrador general crea la sucursal `Centro` abierta (horario
    sin minuto abierto coincidente con el cierre), `Agua de jamaica` (`33.33`) y `Pozole` configurable (variantes
    `Chico`/`Grande`, grupos `Salsa` y `Extras`). En un contexto de navegador nuevo, sin sesión, el cliente agrega
    ambos, abre `Tu pedido`, escribe `José Ñúñez` y `55 1234 5678`, marca la casilla del aviso y pulsa
    `Enviar pedido`: ve `Pedido #1 registrado`; otro cliente (contexto distinto, con su propio carrito) ve
    `Pedido #2 registrado`. Requiere el aviso de ejemplo montado (`AVISOS_PRIVACIDAD_DIR`), porque el registro
    exige un aviso vigente. Desde 016 el registro lleva a la pantalla de confirmación
    (`/r/<slug>/s/centro/pedido/<id>/confirmar`).
  - `confirmacionPedido.spec.ts` (016/RF-05): con la sucursal `Centro` abierta y `Agua de jamaica` (`33.33`), un
    cliente sin sesión envía su pedido, lee el código del aviso `Modo de pruebas: tu código es NNNN`, escribe uno
    distinto y ve `Código incorrecto. Te quedan 2 intentos`; con el correcto ve `¡Pedido #1 confirmado!`. Comparte
    el arranque con `registroPedido.spec.ts` (`e2e-stack/arranquePedido.ts`). **Requiere `WHATSAPP_MODO_PRUEBAS=true`
    en el entorno de la API**; si no, falla con «Activa WHATSAPP_MODO_PRUEBAS=true en la API».
  - `tablero.spec.ts` (017/RF-18, RF-21, RNF-01): el administrador general (una sola sucursal, entra directo)
    abre `Cocina` y `Caja` en dos páginas con la misma sesión; el cliente envía su pedido y lo confirma con el
    código del modo de pruebas (`confirmarPedidoConCodigo`, en `arranquePedido.ts`). El pedido aparece en Cocina
    sin recargar en menos de 2 s tras confirmar; Cocina lo pasa a `En preparación` y a `Lista` y Caja lo refleja
    sin recargar (`Lista para entregar`); en Caja `Entregada` está deshabilitado hasta cobrar con `Pagado` →
    `Sí, cobrado`, y al entregar el pedido sale de ambos tableros. **Requiere `WHATSAPP_MODO_PRUEBAS=true`.**
  - `cancelacion.spec.ts` (018/RF-09, RF-10, RF-15, RNF-01), con un restaurante nuevo por prueba:
    - el administrador general abre `Cocina` y `Caja` en dos páginas; el cliente confirma su pedido, Cocina pulsa
      `Iniciar preparación` y Caja lo cancela (`Cancelar` → `Se agotó un ingrediente` → `Sí, cancelar pedido`).
      El pedido sale de la Cocina abierta sin recargar en menos de 2 s desde el clic y Caja muestra
      `Pedido #1 cancelado. Se avisó al cliente.` (el enviador provisional de WhatsApp acepta el aviso);
    - el cliente envía su pedido y, sin escribir el código, lo cancela desde la página (`Cancelar pedido` →
      `Sí, cancelar`): ve `Pedido #1 cancelado` y la Cocina, abierta todo el tiempo, nunca lo muestra (tampoco
      tras recargar). **Requiere `WHATSAPP_MODO_PRUEBAS=true`.**
  - `avisoLista.spec.ts` (020/RF-01, RF-06): con un restaurante nuevo por prueba, Cocina pulsa `Iniciar preparación`
    y `Lista`; Caja muestra `Lista para entregar` y no la etiqueta `⚠ No se pudo avisar por WhatsApp — vocear al
    cliente` (tampoco tras recargar), y `GET /api/r/<slug>/s/centro/tablero/caja` devuelve `avisoListaFallido: false`
    (el enviador provisional siempre da el envío por aceptado). **Requiere `WHATSAPP_MODO_PRUEBAS=true`.**

  - `impresion.spec.ts` (021/RF-02, RF-10, RF-15, RF-16, RF-17), con un restaurante nuevo (pruebas en serie): el
    administrador general registra `Teléfono cocina` y `Teléfono barra` (ambas estaciones) en `Impresoras`, lee cada
    código de vinculación del diálogo (43 caracteres, una sola vez) y lo cierra con `Listo`. Un cliente confirma el
    pedido #1 y el teléfono, simulado con `request` y `X-Codigo-Dispositivo`, ve dos trabajos `Pendiente` (`Mostrador` y
    `Cocina`) con `numeroOrden` 1; reclama el de `Cocina` (`Enviado`), la otra impresora recibe 409
    `El trabajo ya lo tomó otro dispositivo.` e informa `impreso: true` (`Impreso`), tras lo cual el trabajo ya no está
    en la cola. **Requiere `WHATSAPP_MODO_PRUEBAS=true`.**
  - `ticket.spec.ts` (022/RF-01, RF-08, RF-11, RF-12), con un restaurante nuevo (pruebas en serie): registra por API una impresora de 58 mm con ambas
    estaciones y confirma el pedido #1 (cliente `Ana Lopez`). El teléfono simulado reclama el trabajo de `Mostrador` y decodifica `ticket` (base64):
    empieza con `1B 40 1B 74 13`, termina con `1D 56 42 03` y contiene `ORDEN #1`, `Cliente: Ana Lopez`, `TOTAL` e `IVA incluido`; el de `Cocina` no
    contiene `$`. Con el pedido #2 confirmado, Caja lo cancela (`POST …/tablero/pedidos/{id}/cancelacion`): sus trabajos salen de la cola y reclamarlos
    responde 409 `El pedido de este trabajo fue cancelado.`. **Requiere `WHATSAPP_MODO_PRUEBAS=true`.**
  - `whatsappMenu.spec.ts` (023/RF-09, RF-21), con un restaurante nuevo por prueba: asigna el `phone_number_id` a `Centro`, firma con HMAC-SHA256
    (`WHATSAPP_APP_SECRET`) las notificaciones al webhook y lee las respuestas del bot en `GET /api/pruebas/whatsapp/mensajes` (bienvenida con el
    aviso de privacidad, categorías, platillos y detalle; y, tras `BAJA`, Caja muestra "vocear al cliente"). **Requiere `WHATSAPP_MODO_PRUEBAS=true`,
    `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN` exportadas; si faltan, la prueba falla con un mensaje claro (no se salta).**
  - `whatsappCarrito.spec.ts` (024/RF-13), con un restaurante nuevo: menú con un platillo de dos variantes (Regular $95.00 y Grande $120.00) y otro de una;
    por el webhook firmado el cliente elige `Agregar`, el tamaño `Grande`, escribe «2» y ve la confirmación; agrega el otro platillo con el botón `1` y
    vuelve a sumar `Grande`; `Ver carrito` muestra `3x … (Grande) · $360.00` con el total y `Terminar pedido` la petición del nombre (desde la 025). Los ids se leen
    del buzón. Comparte los helpers con la 023 (`whatsappComun.ts`) y **requiere las mismas variables** (`WHATSAPP_MODO_PRUEBAS=true`,
    `WHATSAPP_APP_SECRET`, `WHATSAPP_VERIFY_TOKEN`); si faltan, falla con un mensaje claro.
  - `whatsappCierre.spec.ts` (025/RF-07), con un restaurante nuevo y un teléfono único por ejecución: el cliente agrega 2 `Pozole`, toca `Terminar pedido`, escribe «Ana López»,
    ve el resumen final (`Total`, `IVA incluido` y el enlace del aviso) y toca `Confirmar pedido`; recibe el ticket `✅ Pedido #N confirmado` y el tablero de Caja (sesión del
    administrador) muestra ese número con la etiqueta «WhatsApp», `Nuevo` y `Por cobrar`. Ids leídos del buzón. **Requiere las mismas variables** que la 023 y la 024.
  - `whatsappOpciones.spec.ts` (026/RF-07), con un restaurante nuevo y un teléfono único por ejecución: un `Pozole` ($95.00) con los grupos `Proteína` (Elige 2: Pollo, Cerdo +$10.00, Res +$15.00)
    y `Salsa` (Hasta 1). El cliente toca `Agregar`, elige `Res` y `Pollo` (la lista muestra «Llevas 1: Res» y `↩️ Volver a elegir`), salta `Salsa` con `Ninguno`, pide 2 y ve `   + Pollo` / `   + Res`
    bajo la línea en el resumen final y en el ticket (`$220.00`); Caja muestra el pedido con ese total y Cocina las opciones. Ids (`opc:`, `opc-listo`) leídos del buzón. **Requiere las mismas
    variables** que la 023 a la 025. Se ejecuta sólo con el stack levantado.
  - `whatsappEditarCarrito.spec.ts` (027/RF-08), con un restaurante nuevo y un teléfono único por ejecución: el cliente agrega 2 `Pozole` ($95.00) y 1 `Tacos` ($40.00), ve el resumen del carrito con
    `Agregar más` · `Editar carrito` · `Terminar pedido`, toca `Editar carrito`, elige la línea del Pozole, `Cambiar cantidad` y escribe «3» («Listo: 3x Pozole.», `$285.00`); vuelve a `Editar carrito`,
    quita los Tacos, termina, da su nombre y confirma (el resumen final lleva `Confirmar pedido` · `Agregar más` · `Editar carrito`); Caja muestra el pedido con `$285.00`. Ids (`editar`, `edl:`, `qtl:`,
    `cql:`) leídos del buzón. **Requiere las mismas variables** que la 023 a la 026. Se ejecuta sólo con el stack levantado. El flujo también se prueba sin stack por la bandeja en
    `apps/api/tests/Restaurante.WebApi.Tests/WhatsApp/EdicionCarritoWhatsAppTests.cs` (027/RF-06, RF-08, RF-09, RF-14).

  **Cómo comprobar el aviso de orden lista (020) en local:** con la API en marcha, marca un pedido como `Lista` en
  Cocina y busca en el log de la API la línea `WhatsApp desde <número de la sucursal> a •••NNNN (N caracteres)` (teléfono del cliente
  enmascarado, sin nombre ni texto): es el aviso `¡Hola {nombre}! Tu orden #{numero} está lista. Ya puedes pasar a
  recogerla.`. Marcar `Lista` otra vez no genera una segunda línea. La etiqueta `⚠ No se pudo avisar por WhatsApp —
  vocear al cliente` sólo aparece en Caja, en pedidos `Lista para entregar`, si el envío falla (con el enviador
  provisional no ocurre); cuando aparece, hay que avisar al cliente a voces.

  **La aceptación final (suite `e2e-stack`) necesita el modo de pruebas de WhatsApp encendido en la API del
  servidor donde corre.** En el `.env` de ese servidor pon `WHATSAPP_MODO_PRUEBAS=true` y recrea la API para que lo
  tome (`docker compose up -d api`; compose lo pasa con `${WHATSAPP_MODO_PRUEBAS:-false}`). Si levantas la API con
  `dotnet run`, exporta `WHATSAPP_MODO_PRUEBAS=true` antes. Vuelve a `false` al terminar si el servidor no es de
  QA/staging.

## Dependencias de desarrollo con avisos

`npm audit --prefix apps/web` informa de 3 avisos (2 críticos, 1 moderado), todos en `vitest` (3.x) y sus
dependencias de desarrollo: `tinypool` (contaminación de prototipo en las opciones de los workers, RCE) y
`@vitest/mocker` (lectura de archivos y registro de mocks sin autenticar). Sólo afectan al ejecutor de pruebas
en la máquina de desarrollo o de CI: ninguna de estas librerías entra en `dist/` ni en la imagen publicada de
`web`. No existe arreglo compatible: `npm audit fix --force` obliga a subir a `vitest@5` (cambio incompatible),
así que se aplaza a una actualización planificada de Vitest. Mientras tanto, no ejecutes `vitest` con
`--api` ni con el servidor de UI expuesto fuera de `localhost`, y no corras pruebas de código no confiable.

## Documentación de apoyo

- Peticiones de ejemplo (`.http`): [`context/http/`](context/http/)
  (`health.http`, `auth.http`, `usuarios.http`, `restaurantes.http`).
- App Android de impresión (compilar, vincular, segundo plano y verificación manual):
  [`../apps/android/README.md`](../apps/android/README.md).
- Mapa de arquitectura: [`context/architecture-map.md`](context/architecture-map.md).
- Glosario de dominio: [`context/glossary.md`](context/glossary.md) y de código
  [`GLOSSARY.md`](GLOSSARY.md).
- Reglas del proyecto: [`../specs/000-constitucion/constitucion.md`](../specs/000-constitucion/constitucion.md).
