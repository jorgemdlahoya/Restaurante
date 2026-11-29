---
feature: 008-directorio-de-sucursales-activas-web-00
estado: borrador
---
# Requerimiento: Directorio de sucursales activas (WEB-00)

## Contexto y propósito

Cada sucursal tiene su propio número de WhatsApp (P-25) y el pedido web queda asociado a la
sucursal que elige el cliente (P-25b). Esta feature es la primera página **pública** del
restaurante: un directorio con sus sucursales activas, su número de WhatsApp y su estado de
atención, para que el cliente elija a cuál pedir, por WhatsApp o en la web (WEB-00 del backlog,
sprint 2). Fuera de horario no se aceptan pedidos (P-26), así que una sucursal cerrada muestra
cuándo abre y no deja pedir en línea. El menú web de cada sucursal llega con WEB-01; aquí sólo
queda su página con un aviso, para que el botón "Pedir en línea" y la regla de la sucursal inactiva
funcionen desde ya.

## Actores

- **Cliente**: cualquier persona sin sesión que abre la página pública del restaurante.
- **Personal**: entra al backoffice desde el enlace "Acceso del personal" de la portada.

## Historias de usuario

### HU-01: Directorio público de sucursales
Como cliente quiero consultar las sucursales activas de un restaurante con su WhatsApp y su estado para elegir dónde pedir.

- **RF-01**: Cuando cualquier persona, sin autenticarse, consulta `GET /api/r/{slug}/directorio`, el sistema deberá devolver las sucursales **activas** del restaurante ordenadas por nombre, cada una con nombre, slug, dirección, WhatsApp, `abierta` y `estado`.
- **RF-02**: El sistema deberá calcular `abierta` de cada sucursal con su zona horaria, su horario semanal y sus cierres temporales (como el estado público de la feature 003) y devolver en `estado` "Abierto" si está abierta, "Cerrado · abre {día} a las {hora}" si abre en los próximos 14 días (`{día}` es "hoy", "mañana" o el nombre del día y `{hora}` en `HH:mm`), o "Cerrado por el momento" si no.
- **RF-03**: El sistema no deberá incluir en la respuesta las sucursales inactivas ni ningún otro dato de la sucursal (teléfono, prefijo, `phone_number_id`, zona horaria, identificadores internos).
- **RF-04**: Si el restaurante no existe o está inactivo, el sistema deberá responder 404 "Restaurante no disponible" (como el resto de rutas públicas de la feature 002).

### HU-02: Portada pública del restaurante
Como cliente quiero ver el directorio al abrir la página del restaurante para escribirle a una sucursal o pedir en línea.

- **RF-05**: Cuando cualquier persona abre `/r/{slug}`, el sistema deberá mostrar, con la marca del restaurante, el título "Nuestras sucursales" y una tarjeta por sucursal con su nombre, su dirección, su WhatsApp, su estado y el botón "Pedir en línea".
- **RF-06**: El sistema deberá mostrar el WhatsApp con el formato `+52 55 1234 5678` como un enlace a `https://wa.me/525512345678?text=Hola` que se abre en una pestaña nueva.
- **RF-07**: Cuando la sucursal está abierta, el botón "Pedir en línea" deberá llevar a `/r/{slug}/s/{sucursal}`; si está cerrada, el botón deberá aparecer deshabilitado junto al estado "Cerrado · …".
- **RF-08**: Si el restaurante no tiene sucursales activas, el sistema deberá mostrar "Por ahora no hay sucursales disponibles."
- **RF-09**: El sistema deberá mostrar al pie el enlace "Acceso del personal" a `/r/{slug}/login` y volver a consultar el directorio cada minuto mientras la página esté abierta.

### HU-03: Página de una sucursal
Como cliente quiero abrir la página de una sucursal y, si ya no está disponible, volver al directorio.

- **RF-10**: Cuando cualquier persona abre `/r/{slug}/s/{sucursal}` de una sucursal activa, el sistema deberá mostrar su nombre, el aviso "El menú en línea estará disponible pronto", su WhatsApp con el enlace de RF-06 y el enlace "Ver todas las sucursales" a `/r/{slug}`.
- **RF-11**: Si la sucursal de la ruta no existe o está inactiva, el sistema deberá llevar al cliente a `/r/{slug}` y mostrar allí el aviso "Esa sucursal no está disponible."

## Requisitos no funcionales

- **RNF-01**: Pruebas de aislamiento del Art. 12.5: el directorio del restaurante A nunca muestra sucursales del B, y el cálculo del estado de cada sucursal sólo usa su propio horario y sus propios cierres.
- **RNF-02**: El endpoint es el único nuevo y se marca explícitamente como anónimo (Art. 9.1); no exige ni usa token.
- **RNF-03**: Las pantallas funcionan en escritorio (1440 px) y móvil (390 px) y sólo usan colores de las variables de tema (Art. 15.3).
- **RNF-04**: No hay migración ni cambios de datos. Las pruebas de 002 y 003 siguen pasando, salvo que `/r/{slug}` deja de redirigir al login: ahora muestra el directorio.

## Fuera de alcance

- El menú web de la sucursal, el carrito y el pedido en línea (WEB-01 en adelante).
- Recordar en el navegador la última sucursal elegida (opcional en el backlog).
- Mapas, fotos de la sucursal, teléfono fijo o horario completo en la tarjeta.
- Dominio propio por restaurante o una portada de la plataforma con todos los restaurantes.

## Preguntas abiertas

- Ninguna
