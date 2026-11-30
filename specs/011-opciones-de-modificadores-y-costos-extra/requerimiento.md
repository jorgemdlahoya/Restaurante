---
feature: 011-opciones-de-modificadores-y-costos-extra
estado: borrador
---
# Requerimiento: Opciones de modificadores y costos extra (HU-5)

## Contexto y propósito

Los grupos de modificadores de la 009 ("Picoso", "Adicionales", "Elige 2 guisos") necesitan sus
**opciones**: lo que el cliente elige dentro de cada grupo, con su costo extra ("Huevo extra $10.00",
"Sin cebolla $0.00"). Esta feature implementa la HU-5 del backlog (sprint 4) para cobrar los
adicionales. El nombre de una opción tiene como mucho 24 caracteres porque se mostrará como fila de
lista en WhatsApp (P-46). El costo extra puede ser $0.00 pero nunca negativo. Las opciones se borran
de forma lógica, para que los pedidos conserven su nombre y su precio (Art. 13).

La 009 dejó pendiente la relación entre la regla del grupo (mínimo y máximo) y sus opciones. Por
decisión del usuario, una regla que no cuadra con las opciones activas **se avisa sin bloquear**: el
grupo se marca como incompleto y la regla queda en el dominio para que el menú del cliente (WEB-01b,
US-02b) lo oculte.

## Actores

- **Administrador general**: único rol que consulta y modifica las opciones en esta feature.
- **Resto del personal**: no accede a la gestión de opciones.

## Historias de usuario

### HU-01: Opciones de un grupo
Como administrador general quiero agregar opciones con costo extra a cada grupo de modificadores para cobrar lo que el cliente añade.

- **RF-01**: Cuando el administrador general envía nombre, `precioExtra` y `orden` a `POST /api/r/{slug}/grupos-modificadores/{grupoId}/opciones`, el sistema deberá crear la opción activa en ese grupo y responder 201 con su identificador, grupo, nombre, costo extra, orden y estado.
- **RF-02**: El sistema deberá responder 400 con el error en su campo si:
  - el nombre está vacío o supera 24 caracteres tras recortar espacios;
  - `precioExtra` falta, es negativo, supera 99,999.99, tiene más de 2 decimales o no es un número;
  - `orden` falta o no es un entero mayor o igual que 1.
- **RF-03**: Si el nombre ya existe en otra opción no eliminada del mismo grupo, sin distinguir mayúsculas ni espacios exteriores, el sistema deberá responder 409 con el error en `nombre`.
- **RF-04**: Cuando el administrador general consulta `GET /api/r/{slug}/grupos-modificadores/{grupoId}/opciones`, el sistema deberá devolver todas las opciones no eliminadas del grupo (activas e inactivas), ordenadas por orden y después por nombre.
- **RF-05**: Si el grupo de la ruta no existe, está eliminado o es de otro restaurante, el sistema deberá responder 404 "Grupo no encontrado" en el alta y en la lista de opciones.

### HU-02: Edición, estado y eliminación de opciones
Como administrador general quiero corregir, desactivar o eliminar opciones sin perder los datos que usan los pedidos.

- **RF-06**: Cuando el administrador general envía nombre, `precioExtra` y `orden` a `PUT /api/r/{slug}/opciones/{id}`, el sistema deberá guardarlos con las reglas de RF-02 y RF-03 (la propia opción no cuenta como repetida) y responder 200 con la opción.
- **RF-07**: Cuando el administrador general envía `activa` a `PUT /api/r/{slug}/opciones/{id}/estado`, el sistema deberá activarla o desactivarla y responder 200 (400 en `activa` si falta o no es booleano).
- **RF-08**: Cuando el administrador general llama a `DELETE /api/r/{slug}/opciones/{id}`, el sistema deberá marcarla como eliminada (sin borrarla físicamente, Art. 13), responder 204, dejar de devolverla en RF-04 y liberar su nombre.
- **RF-09**: Si el identificador no corresponde a una opción no eliminada de un grupo no eliminado del restaurante del contexto, el sistema deberá responder 404 "Opción no encontrada" en edición, cambio de estado y eliminación.
- **RF-10**: Cuando se elimina un grupo (009/RF-07), el sistema deberá marcar como eliminadas también sus opciones en el mismo guardado.
- **RF-11**: Si un usuario que no es administrador general llama a cualquier endpoint de opciones, el sistema deberá responder 403.

### HU-03: Grupos completos o incompletos
Como administrador general quiero saber qué grupos no se pueden ofrecer todavía por falta de opciones.

- **RF-12**: Cuando el dominio evalúe un grupo, el sistema deberá considerarlo **completo** si tiene al menos una opción activa y al menos tantas opciones activas como su mínimo. Un máximo mayor que las opciones activas no lo hace incompleto.
- **RF-13**: Cuando el administrador general consulta el catálogo de grupos (009/RF-04) o cualquier respuesta que devuelva `GrupoModificadoresDto`, el sistema deberá incluir `opcionesActivas` (número de opciones activas no eliminadas) y `completo` (RF-12).

### HU-04: Pantallas de opciones
Como administrador general quiero gestionar las opciones desde el catálogo de grupos.

- **RF-14**: Cuando el administrador general ve el catálogo de grupos (009/RF-19), el sistema deberá:
  - mostrar la columna "Opciones" con `opcionesActivas`;
  - mostrar la etiqueta "Incompleto" en los grupos no completos;
  - ofrecer la acción "Opciones" por fila, que abre `/r/{slug}/menu/modificadores/{grupoId}/opciones`.
- **RF-15**: Cuando el administrador general abre esa pantalla, el sistema deberá mostrar:
  - el título "Opciones de {grupo}" con la regla del grupo (009/RF-19) y el enlace "Grupos de modificadores" para volver;
  - el botón "Nueva opción";
  - una tabla con Orden, Nombre, Costo extra (con formato `$10.00`, o "Sin costo" si es 0) y Estado;
  - si el grupo no está completo, el aviso "Este grupo pide elegir {N} y sólo tiene {M} opciones activas: no se muestra a los clientes.", con N = máx(mínimo, 1). Con M = 1 dice "1 opción activa".
- **RF-16**: Cuando el administrador general crea o edita una opción, el sistema deberá mostrar el contador "N/24" en el nombre y validar en el navegador el costo extra (de 0 a 99,999.99 con hasta 2 decimales) y el orden (entero ≥ 1) sin enviar la petición. Los errores 400 y 409 del servidor deberán mostrarse junto a su campo.
- **RF-17**: Cuando el administrador general pulsa "Eliminar" en una opción, el sistema deberá pedir confirmación con "¿Eliminar {nombre}?" antes de llamar a la API. "Desactivar" y "Activar" no piden confirmación. Tras cada cambio, la tabla y el aviso de RF-15 deberán reflejar el nuevo estado.
- **RF-18**: Si otro rol abre la pantalla de opciones, el sistema deberá llevarlo a `/r/{slug}/inicio`. Si el grupo de la ruta no existe, deberá mostrar "Grupo no encontrado" con el enlace "Grupos de modificadores".

## Requisitos no funcionales

- **RNF-01**: Pruebas de aislamiento del Art. 12.5: el administrador del restaurante A no ve, crea, edita, desactiva ni elimina opciones del B, ni las crea en grupos del B (404). El mismo nombre de opción puede existir en grupos distintos.
- **RNF-02**: El costo extra se guarda como `numeric(10,2)` y viaja como número JSON (no como texto); nunca se redondea en silencio.
- **RNF-03**: Las pantallas funcionan en escritorio (1440 px) y móvil (390 px) y sólo usan colores de las variables de tema (Art. 15.3).
- **RNF-04**: La migración es aditiva (tabla nueva, sin cambiar datos). Las pruebas de 005–010 siguen pasando, salvo las del catálogo de grupos que comprueben el DTO exacto, que se amplían con los dos campos nuevos.

## Fuera de alcance

- Mostrar las opciones al cliente y validar la selección en el carrito (WEB-01b, US-02b); ocultar
  allí los grupos incompletos (sólo queda la regla de RF-12 en el dominio).
- La copia (snapshot) del nombre y del precio en los pedidos (US-03, WEB-02); aquí sólo se garantiza
  el borrado lógico que la hace posible.
- Agotar opciones por sucursal (HU-6 sólo cubre platillos y variantes).
- Reordenar arrastrando; recuperar una opción eliminada; mover una opción a otro grupo.

## Preguntas abiertas

- Ninguna
