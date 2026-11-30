---
feature: 010-marcar-platillo-o-variante-como-agotado
estado: borrador
---
# Requerimiento: Marcar platillo o variante como agotado por sucursal (HU-6)

## Contexto y propósito

El menú es común a todas las sucursales (P-38), pero lo que se acaba en una sucursal no se acaba
en las demás. Esta feature implementa la HU-6 del backlog (sprint 3): el personal marca un
platillo entero, o sólo una de sus variantes, como **agotado en su sucursal**, para que no se
ofrezca a los clientes de esa sucursal en ningún canal, sin afectar a las demás (P-42).

Sólo existe el estado "Agotado", sin control de existencias (P-06); sin registro, lo que está a la
venta está disponible. El menú público (WEB-01, US-01) y el tablero de cocina (WEB-05) todavía no
existen. Por eso la regla "no ofrecer lo agotado" queda en el dominio, con sus pruebas, lista para
que la usen esos canales. El botón rápido vive por ahora en una pantalla del backoffice.

## Actores

- **Administrador general**: consulta y cambia la disponibilidad de cualquier sucursal activa.
- **Administrador de sucursal** y **cocinero**: consultan y cambian la disponibilidad de sus
  sucursales asignadas y activas.
- **Cajero**: sólo consulta la disponibilidad de sus sucursales, sin poder cambiarla.

## Historias de usuario

### HU-01: Disponibilidad por sucursal
Como personal de una sucursal quiero marcar platillos y variantes como agotados en mi sucursal para que no se ofrezcan a sus clientes sin afectar a las demás sucursales.

- **RF-01**: Cuando un usuario con acceso a la sucursal consulta `GET /api/r/{slug}/s/{sucursal}/disponibilidad`, el sistema deberá devolver las categorías activas con sus platillos activos y, de cada uno, sus variantes activas, en el orden del menú (categorías y platillos por orden y nombre; variantes por precio y nombre). Cada platillo lleva `agotado` y cada variante `agotada`, según esa sucursal. No incluye categorías sin platillos a la venta ni platillos sin variantes activas.
- **RF-02**: Cuando el administrador general, el administrador de sucursal o el cocinero envían `agotado` a `PUT /api/r/{slug}/s/{sucursal}/disponibilidad/platillos/{platilloId}`, el sistema deberá marcar el platillo como agotado (`true`) o disponible (`false`) sólo en esa sucursal y responder 200 con el platillo, su `agotado` y sus variantes. Repetir el mismo valor no es un error.
- **RF-03**: Cuando esos mismos roles envían `agotada` a `PUT /api/r/{slug}/s/{sucursal}/disponibilidad/variantes/{varianteId}`, el sistema deberá marcar la variante como agotada o disponible sólo en esa sucursal y responder 200 con su identificador y su `agotada`, con la misma idempotencia que RF-02.
- **RF-04**: Si `agotado` o `agotada` falta o no es booleano, el sistema deberá responder 400 en su campo. Si el platillo o la variante no existen, están eliminados o son de otro restaurante, deberá responder 404 "Platillo no encontrado" o "Variante no encontrada". Una variante de un platillo eliminado también cuenta como no encontrada.
- **RF-05**: Si un cajero llama a los `PUT` de RF-02 o RF-03, el sistema deberá responder 403. La sucursal la controla el acceso existente (004/RF-15): el personal sólo accede a sus sucursales asignadas y activas, y cualquier otra responde 404 "Sucursal no disponible".
- **RF-06**: Cuando el dominio calcule las variantes que se ofrecen de un platillo en una sucursal, el sistema deberá devolver las variantes a la venta (007/RF-14) que no estén agotadas en esa sucursal, y ninguna si el platillo está agotado en ella.
- **RF-07**: Cuando se elimina un platillo o una variante (features 006 y 007, incluida la eliminación de las variantes al eliminar su platillo), el sistema deberá borrar sus marcas de agotado de todas las sucursales en el mismo guardado.
- **RF-08**: Lo agotado deberá quedarse así hasta que alguien lo marque disponible; el sistema no lo reinicia por sí solo.

### HU-02: Pantalla de agotados
Como personal de una sucursal quiero ver y cambiar rápido lo agotado desde el backoffice.

- **RF-09**: Cuando el administrador general, el administrador de sucursal, el cocinero o el cajero entran al inicio, el sistema deberá mostrar el enlace "Agotados" a `/r/{slug}/disponibilidad`, que abre la pantalla "Agotados" con el selector "Sucursal".
  - Para el administrador general, el selector lista las sucursales activas; para el resto, las de `mi-sesion`.
  - Arranca en la sucursal activa de la sesión o, si no hay, en la primera de la lista.
  - Con una sola sucursal, en vez del selector se muestra su nombre.
- **RF-10**: Cuando se elige una sucursal, el sistema deberá mostrar su disponibilidad agrupada por categoría.
  - Cada platillo, con el botón "Agotado" si está disponible o "Disponible" si está agotado, más la etiqueta "Agotado" en este caso.
  - Debajo, sus variantes con el mismo botón.
  - Si el platillo está agotado, sus variantes se muestran con "Agotado por el platillo" y sin botón.
  - Si la sucursal no tiene nada a la venta, el aviso "No hay platillos a la venta en esta sucursal."
- **RF-11**: Cuando se pulsa un botón de RF-10, el sistema deberá llamar a la API sin pedir confirmación y reflejar el nuevo estado. Si la petición falla, deberá mostrar el error como aviso general y conservar el estado anterior.
- **RF-12**: Cuando se escribe en "Buscar platillo", el sistema deberá mostrar sólo los platillos cuyo nombre contiene el texto, sin distinguir mayúsculas ni acentos, junto con su categoría. Si nada coincide, deberá mostrar "Ningún platillo coincide con la búsqueda."
- **RF-13**: Cuando el cajero abre la pantalla, el sistema deberá mostrar los estados sin botones y el aviso "Sólo el administrador o la cocina pueden cambiar la disponibilidad."
- **RF-14**: Si un usuario sin rol de restaurante abre la pantalla, el sistema deberá llevarlo al inicio de sesión, como el resto del backoffice. Si la API responde 404 por la sucursal, deberá mostrar "Sucursal no disponible".

## Requisitos no funcionales

- **RNF-01**: Pruebas de aislamiento del Art. 12.5:
  - agotar un platillo en la sucursal A no lo agota en la B;
  - el personal de A no ve ni cambia la disponibilidad de B (404);
  - el administrador del restaurante A no toca platillos ni variantes del B (404).
- **RNF-02**: `GET` de disponibilidad hace un número fijo de consultas, sin una por platillo (sin N+1).
- **RNF-03**: La pantalla funciona en escritorio (1440 px) y móvil (390 px) y sólo usa colores de las variables de tema (Art. 15.3).
- **RNF-04**: La migración es aditiva (dos tablas nuevas, sin cambiar datos). Las pruebas de 005–009 siguen pasando.

## Fuera de alcance

- Control de existencias o cantidades (P-06; épica futura).
- Reinicio automático de lo agotado (por día u hora de corte).
- El botón en el tablero de cocina (WEB-05) y el filtro en el menú público y en WhatsApp (WEB-01,
  US-01). Aquí sólo queda la regla de RF-06 en el dominio.
- Agotar categorías completas u opciones de modificadores (HU-5).
- Historial de cambios de disponibilidad.

## Preguntas abiertas

- Ninguna
