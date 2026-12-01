---
feature: 014-aviso-de-privacidad-web-02a
estado: borrador
---
# Requerimiento: Aviso de privacidad (WEB-02a)

## Contexto y propósito

WEB-02 del backlog (registro del pedido web) exige que el cliente acepte el **Aviso de Privacidad** antes de
registrar su pedido, y que se guarde la versión del aviso que aceptó (P-27, RN-W2.4). Por decisión del usuario,
WEB-02 se divide en dos features: esta (014) publica el aviso; la 015 registrará el pedido y el consentimiento.

El backlog define el aviso como un archivo JSON versionado (P-44) que se puede cambiar **sin redesplegar ni
reiniciar** y que se valida al cargar, conservando la última versión válida si el archivo nuevo es inválido.
Como el sistema es una plataforma con varios restaurantes y cada uno es responsable de los datos de sus
clientes, por decisión del usuario cada restaurante tiene **su propio archivo** (`{slug}.json`).

## Actores

- **Cliente**: cualquier persona, sin sesión, que consulta el aviso de un restaurante.
- **Quien administra el servidor**: coloca y actualiza los archivos de aviso en la carpeta de avisos.

## Historias de usuario

### HU-01: Avisos por restaurante en archivos
Como quien administra el servidor quiero publicar y actualizar el aviso de cada restaurante con un archivo para cumplir la ley sin redesplegar.

- **RF-01**: El sistema deberá leer el aviso de un restaurante del archivo `{slug}.json` de la carpeta indicada por la variable `AVISOS_PRIVACIDAD_DIR` y, si ese archivo no existe, del archivo `_predeterminado.json` de la misma carpeta.
- **RF-02**: El sistema deberá considerar válido un aviso sólo si tiene `version`, `fechaActualizacion` (fecha `AAAA-MM-DD`), `titulo`, `responsable.razonSocial`, `responsable.domicilio`, `responsable.correoContacto`, al menos una sección con `titulo` y al menos un párrafo no vacío, `textoConsentimiento` y `textoBienvenidaWhatsApp`, todos con texto no vacío; `responsable.nombreComercial` y `responsable.telefonoContacto` son opcionales.
- **RF-03**: Cuando el archivo de un aviso cambia (fecha de modificación distinta), el sistema deberá usar la nueva versión en la siguiente consulta, sin reiniciar.
- **RF-04**: Si el archivo nuevo es inválido o no se puede leer, el sistema deberá seguir usando la última versión válida de ese archivo y registrar una alerta en el log con el archivo y el motivo; si nunca hubo una versión válida, el aviso no estará disponible.

### HU-02: Consultar el aviso
Como cliente quiero consultar el aviso de privacidad del restaurante para saber cómo se usarán mis datos.

- **RF-05**: Cuando cualquier persona, sin autenticarse, consulta `GET /api/r/{slug}/aviso-privacidad`, el sistema deberá responder 200 con `version`, `fechaActualizacion`, `titulo`, `responsable`, `secciones`, `textoConsentimiento` y `textoBienvenidaWhatsApp` del aviso vigente del restaurante.
- **RF-06**: Si el restaurante no existe o está inactivo, el sistema deberá responder 404 "Restaurante no disponible"; si no hay un aviso válido para él, deberá responder 404 "Aviso de privacidad no disponible".
- **RF-07**: El sistema deberá ofrecer al resto de la aplicación (la 015) la lectura del aviso vigente de un restaurante, con su `version` y su `textoConsentimiento`.

### HU-03: Página del aviso
Como cliente quiero leer el aviso en la web del restaurante para decidir si acepto.

- **RF-08**: Cuando el cliente abre `/r/{slug}/aviso-de-privacidad`, el sistema deberá mostrar, con la marca del restaurante, el título, "Última actualización: {fecha}" (p. ej. "10 de noviembre de 2026"), el bloque del responsable (razón social, nombre comercial si lo hay, domicilio, correo y teléfono si lo hay) y cada sección con su título y sus párrafos.
- **RF-09**: Si la API responde 404 por el aviso, la página deberá mostrar "Aviso de privacidad no disponible"; si falla la consulta, "No se pudo cargar el aviso de privacidad. Inténtalo de nuevo.".
- **RF-10**: El sistema deberá mostrar al pie del directorio de sucursales (008), de la página de una sucursal (012) y de "Tu pedido" (012) el enlace "Aviso de privacidad" a `/r/{slug}/aviso-de-privacidad`.

## Requisitos no funcionales

- **RNF-01**: El nombre del archivo sale siempre del slug de un restaurante existente y activo (resuelto por el middleware); nunca se lee un archivo fuera de la carpeta de avisos.
- **RNF-02**: Leer el aviso no relee ni vuelve a validar el archivo si su fecha de modificación no cambió.
- **RNF-03**: La página funciona en escritorio (1440 px) y móvil (390 px) y sólo usa variables de tema (Art. 15.3).
- **RNF-04**: Cero secretos (Art. 3): la carpeta es configuración y los archivos no contienen credenciales; el repositorio incluye sólo el ejemplo con datos ficticios para QA.

## Fuera de alcance

- Formulario de datos, casilla de consentimiento, registro del consentimiento y del pedido (015).
- Mensaje de bienvenida del chatbot (US-01); aquí sólo se expone `textoBienvenidaWhatsApp`.
- Editar el aviso desde una pantalla; historial de versiones (cada consentimiento guardará su versión en la 015).

## Preguntas abiertas

- Ninguna
