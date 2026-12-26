---
feature: 034-limpieza-automatica-de-los-datos-que-cre
estado: borrador
---
# Requerimiento: Limpieza automática de los datos que crea la suite completa de Playwright

## Contexto y propósito

La suite completa de Playwright (`apps/web/e2e-stack/`) se ejecuta en el servidor, contra la base de datos real, en
la última `/aceptar` de cada feature. Cada prueba da de alta su propio restaurante con un slug que empieza por `e2e-`
(p. ej. `e2e-pla-1798251658772`) y nunca lo borra. Con cada aceptación se acumulan decenas de restaurantes de prueba,
con sus sucursales, menú, usuarios, pedidos y mensajes, que ensucian la lista de restaurantes del portal de plataforma
junto al restaurante real «Rinconcito de la CDMX».

`scripts/limpiar_datos_prueba.sql` ya borra esos restaurantes a mano, sólo los de slug `e2e-`, y se probó contra los
datos reales de la suite. El propósito de esta feature es que la suite lo ejecute sola cada vez que corre, para que la
plataforma muestre sólo restaurantes reales sin que nadie tenga que acordarse de limpiar.

No es una función de la aplicación: no añade ninguna pantalla ni ruta de la API, y el borrado físico sólo alcanza datos
de prueba (el Art. 13 de la constitución rige el comportamiento de la aplicación sobre datos de negocio).

## Actores

- **Responsable del sistema**: quien ejecuta `/aceptar` (y con ello la suite completa) en el servidor y administra la
  plataforma.

## Historias de usuario

### HU-01: La suite completa borra los restaurantes de prueba que crea
Como responsable del sistema quiero que la suite completa de Playwright borre los restaurantes de prueba que crea para que la plataforma muestre sólo restaurantes reales.

- **RF-01**: Cuando la suite completa de Playwright termina, pasen o fallen sus pruebas, el sistema deberá borrar todos los restaurantes cuyo slug empieza por `e2e-` junto con todos sus datos (sucursales, horarios, menú, usuarios, pedidos, mensajes y carritos de WhatsApp, impresoras y trabajos de impresión).
- **RF-02**: Cuando la suite completa de Playwright empieza, antes de la primera prueba, el sistema deberá hacer la misma limpieza que RF-01, para retirar lo que haya dejado una ejecución anterior interrumpida.
- **RF-03**: El sistema no deberá borrar ni modificar ningún restaurante cuyo slug no empiece por `e2e-` (entre ellos `rinconsitocdmx`) ni ninguno de sus datos, ni el usuario administrador de plataforma.
- **RF-04**: Si la limpieza no se puede ejecutar o termina con error, el sistema deberá hacer fallar la ejecución de la suite con un mensaje que diga que la limpieza de los datos de prueba falló y el motivo.
- **RF-05**: Si la variable de entorno `E2E_LIMPIEZA` vale `no`, el sistema deberá omitir la limpieza al empezar y al terminar la suite e indicarlo con un aviso en la salida.

## Requisitos no funcionales

- **RNF-01**: La limpieza deberá usar `scripts/limpiar_datos_prueba.sql` como única definición de qué se borra; no se duplica la lista de tablas en otro sitio.
- **RNF-02**: La limpieza deberá ejecutarse en una sola transacción: o se borran todos los datos de prueba seleccionados o no se borra nada.
- **RNF-03**: No deberá añadir secretos al repositorio: las credenciales de la base de datos se toman del servicio `db` de `docker compose` ya configurado en el servidor (Art. 1).
- **RNF-04**: No deberá cambiar la API, la interfaz ni el esquema de la base de datos.

## Fuera de alcance

- Una base de datos separada para las pruebas.
- Una ruta de la API o un botón para borrar restaurantes.
- Limpiar datos de prueba creados por la suite simulada (`apps/web/e2e/`, no toca la base) o por las pruebas de integración de la API (usan su propio contenedor de PostgreSQL).
- Limpiar restaurantes creados a mano en el portal, aunque sean de prueba, si su slug no empieza por `e2e-`.
- Programar limpiezas periódicas fuera de la ejecución de la suite.

## Preguntas abiertas

- Ninguna
