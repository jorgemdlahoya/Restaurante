---
feature: 009-grupos-de-modificadores-reutilizables-hu
estado: borrador
---
# Requerimiento: Grupos de modificadores reutilizables (HU-4)

## Contexto y propósito

El cliente personaliza su pedido con **modificadores**: "Preparación", "Adicionales", "Elige 2
guisos". Esta feature implementa la HU-4 del backlog (sprint 3): el administrador general mantiene
un **catálogo de grupos de modificadores** con su regla de selección (mínimo y máximo) y los vincula
a un platillo entero (aplica a todas sus variantes) o a una variante concreta. Un mismo grupo se crea
una vez y se reutiliza en muchos platillos (P-04). Al editarlo, se avisa cuántos platillos lo usan.
Un grupo en uso no se elimina. El máximo debe ser al menos 1 (P-05).

El menú es común a todas las sucursales (P-38). Las **opciones** de cada grupo, con su costo extra,
son la HU-5 y quedan fuera de esta feature. Los grupos son la base de la HU-5, de los modificadores
en el chat (US-02b) y en la web (WEB-01b), y del carrito por líneas (P-28).

## Actores

- **Administrador general**: único rol que consulta y modifica los grupos y sus vínculos en esta
  feature.
- **Resto del personal** (administrador de sucursal, cajero, cocinero): no accede a la gestión de
  modificadores.

## Historias de usuario

### HU-01: Catálogo de grupos de modificadores
Como administrador general quiero crear grupos de modificadores con su regla de selección para reutilizarlos en el menú.

- **RF-01**: Cuando el administrador general envía nombre, `minimo` y `maximo` a `POST /api/r/{slug}/grupos-modificadores`, el sistema deberá crear el grupo activo y responder 201 con su identificador, nombre, mínimo, máximo, `esObligatorio`, `activo` y `platillosQueLoUsan` (0).
- **RF-02**: Si el nombre está vacío o supera 24 caracteres tras recortar espacios, si `minimo` falta, no es entero o no está entre 0 y 10, si `maximo` falta, no es entero o no está entre 1 y 10, o si `minimo` es mayor que `maximo`, el sistema deberá responder 400 con el error en su campo (la comparación entre ambos se informa en `minimo`).
- **RF-03**: Si el nombre ya existe en otro grupo no eliminado del mismo restaurante, sin distinguir mayúsculas ni espacios exteriores, el sistema deberá responder 409 con el error en `nombre`.
- **RF-04**: Cuando el administrador general consulta `GET /api/r/{slug}/grupos-modificadores`, el sistema deberá devolver todos los grupos no eliminados del restaurante (activos e inactivos), ordenados por nombre, cada uno con `esObligatorio` verdadero si y sólo si `minimo` es mayor que 0, y con `platillosQueLoUsan`: el número de platillos no eliminados distintos que lo tienen vinculado, directamente o a través de alguna de sus variantes no eliminadas.

### HU-02: Edición, estado y eliminación de grupos
Como administrador general quiero corregir, desactivar o eliminar un grupo sabiendo a cuántos platillos afecta.

- **RF-05**: Cuando el administrador general envía nombre, `minimo` y `maximo` a `PUT /api/r/{slug}/grupos-modificadores/{id}`, el sistema deberá guardarlos con las reglas de RF-02 y RF-03 (el propio grupo no cuenta como repetido) y responder 200 con el grupo; el cambio aplica a todos los platillos y variantes vinculados.
- **RF-06**: Cuando el administrador general envía `activo` a `PUT /api/r/{slug}/grupos-modificadores/{id}/estado`, el sistema deberá activarlo o desactivarlo y responder 200 (400 en `activo` si falta o no es booleano); desactivarlo conserva sus vínculos y su nombre reservado.
- **RF-07**: Cuando el administrador general llama a `DELETE /api/r/{slug}/grupos-modificadores/{id}` de un grupo sin vínculos, el sistema deberá marcarlo como eliminado (sin borrarlo físicamente, Art. 13), responder 204, dejar de devolverlo en RF-04 y liberar su nombre.
- **RF-08**: Si el grupo tiene al menos un vínculo con un platillo o una variante, el sistema deberá responder 409 con el detalle "El grupo está en uso: desvincúlalo primero o desactívalo" sin eliminarlo.
- **RF-09**: Si el identificador no corresponde a un grupo no eliminado del restaurante del contexto, el sistema deberá responder 404 "Grupo no encontrado" en edición, cambio de estado, eliminación y vinculación.

### HU-03: Vínculos con platillos y variantes
Como administrador general quiero vincular un grupo a un platillo entero o a una sola variante para controlar qué se le pregunta al cliente.

- **RF-10**: Cuando el administrador general envía `grupoId` a `POST /api/r/{slug}/platillos/{platilloId}/grupos-modificadores`, el sistema deberá vincular el grupo al platillo (aplica a todas sus variantes) y responder 201; si el grupo ya estaba vinculado a alguna variante de ese platillo, deberá quitar esos vínculos de variante en el mismo guardado.
- **RF-11**: Cuando el administrador general envía `grupoId` a `POST /api/r/{slug}/variantes/{varianteId}/grupos-modificadores`, el sistema deberá vincular el grupo sólo a esa variante y responder 201.
- **RF-12**: Si el grupo ya está vinculado al mismo platillo o a la misma variante, el sistema deberá responder 409 con el detalle "El grupo ya está vinculado"; y si se vincula a una variante un grupo que ya está vinculado a su platillo, deberá responder 409 con el detalle "El grupo ya aplica a todo el platillo".
- **RF-13**: Si `grupoId` falta o no es un identificador válido, el sistema deberá responder 400 en `grupoId`; si el platillo o la variante de la ruta no existen, están eliminados o son de otro restaurante, deberá responder 404 "Platillo no encontrado" o "Variante no encontrada"; un grupo inactivo sí se puede vincular.
- **RF-14**: Cuando el administrador general llama a `DELETE /api/r/{slug}/platillos/{platilloId}/grupos-modificadores/{grupoId}` o a `DELETE /api/r/{slug}/variantes/{varianteId}/grupos-modificadores/{grupoId}`, el sistema deberá quitar ese vínculo y responder 204; si el vínculo no existe, deberá responder 404 "Vínculo no encontrado".
- **RF-15**: Cuando se elimina un platillo o una variante (features 006 y 007, incluida la eliminación de las variantes al eliminar su platillo), el sistema deberá quitar sus vínculos con grupos en el mismo guardado.
- **RF-16**: Cuando el administrador general consulta `GET /api/r/{slug}/platillos/{platilloId}/grupos-modificadores`, el sistema deberá devolver los grupos vinculados al platillo y, por cada variante no eliminada del platillo (en el orden de RF-05 de 007), sus grupos propios; cada lista en el orden en que se vincularon y cada grupo con los campos de RF-01.
- **RF-17**: Cuando el administrador general consulta `GET /api/r/{slug}/variantes/{varianteId}/grupos-modificadores`, el sistema deberá devolver los grupos **efectivos** de esa variante: primero los del platillo y después los propios de la variante, cada parte en el orden en que se vincularon, sin incluir los de otras variantes.
- **RF-18**: Si un usuario que no es administrador general llama a cualquier endpoint de esta feature, el sistema deberá responder 403.

### HU-04: Pantallas de modificadores
Como administrador general quiero gestionar el catálogo y los vínculos desde el backoffice.

- **RF-19**: Cuando el administrador general entra al inicio, el sistema deberá mostrar el enlace "Modificadores" a `/r/{slug}/menu/modificadores`, que abre la pantalla "Grupos de modificadores" con el botón "Nuevo grupo" y una tabla con Nombre, Regla, Tipo, Platillos y Estado; la regla se lee "Elige N" si mínimo y máximo son iguales, "Hasta N" si el mínimo es 0, y "Elige N a M" en otro caso; el tipo es "Obligatorio" u "Opcional"; si no hay grupos deberá mostrar "Todavía no hay grupos de modificadores."
- **RF-20**: Cuando el administrador general crea o edita un grupo, el sistema deberá mostrar el contador "N/24" en el nombre y validar en el navegador mínimo (0 a 10), máximo (1 a 10) y mínimo ≤ máximo sin enviar la petición; los errores 400 y 409 del servidor deberán mostrarse junto a su campo; al editar un grupo con `platillosQueLoUsan` mayor que 0 deberá mostrar el aviso "Este grupo lo usan N platillos: el cambio aplica a todos." ("1 platillo" en singular).
- **RF-21**: Cuando el administrador general pulsa "Eliminar" en un grupo, el sistema deberá pedir confirmación con "¿Eliminar {nombre}?" antes de llamar a la API y mostrar como aviso general el 409 de RF-08; "Desactivar" y "Activar" no piden confirmación.
- **RF-22**: Cuando el administrador general pulsa "Modificadores" en una fila de platillos, el sistema deberá abrir `/r/{slug}/menu/platillos/{platilloId}/modificadores` con el título "Modificadores de {platillo}", el enlace "Platillos de {categoría}" para volver, la sección "Todo el platillo" con sus grupos y una sección por variante con los suyos, cada grupo con su regla, su tipo y el botón "Desvincular" (sin confirmación).
- **RF-23**: Cuando el administrador general usa "Agregar grupo" en esa pantalla, el sistema deberá permitir elegir el grupo y el destino ("Todo el platillo" o una variante), ofreciendo sólo grupos no vinculados ya a ese destino, y mostrar como aviso general los 409 de RF-12; tras vincular o desvincular, las secciones deberán reflejar el cambio.
- **RF-24**: Si otro rol abre una de estas pantallas, el sistema deberá llevarlo a `/r/{slug}/inicio`; y si el platillo de la ruta no existe, deberá mostrar "Platillo no encontrado" con el enlace "Categorías".

## Requisitos no funcionales

- **RNF-01**: Pruebas de aislamiento del Art. 12.5: el administrador del restaurante A no ve, crea, edita, desactiva, elimina ni vincula grupos del B, ni vincula sus grupos a platillos o variantes del B (404), y el mismo nombre de grupo puede existir en restaurantes distintos.
- **RNF-02**: Consultar los grupos de un platillo o de una variante no hace una consulta por grupo (sin N+1).
- **RNF-03**: Las pantallas funcionan en escritorio (1440 px) y móvil (390 px) y sólo usan colores de las variables de tema (Art. 15.3).
- **RNF-04**: La migración es aditiva (tres tablas nuevas, sin cambiar datos); las pruebas de 005–008 siguen pasando.

## Fuera de alcance

- Opciones de los grupos y su costo extra, y la regla "el máximo no supera el número de opciones"
  (HU-5).
- Mostrar los modificadores al cliente en la web o en WhatsApp y validarlos en el carrito (WEB-01b,
  US-02b); aplicar al cliente el estado inactivo de un grupo.
- Ordenar a mano los grupos de un platillo; copiar los vínculos de un platillo a otro.
- Recuperar un grupo eliminado; que otros roles consulten los modificadores.

## Preguntas abiertas

- Ninguna
