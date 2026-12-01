---
feature: 012-catalogo-de-platillos-y-cotizador-dinami
estado: borrador
---
# Requerimiento: Catálogo de platillos y cotizador dinámico (WEB-01)

## Contexto y propósito

El directorio público de la 008 (WEB-00) lleva al cliente con el botón "Pedir en línea" a
`/r/{slug}/s/{sucursal}`, que hoy sólo dice "El menú en línea estará disponible pronto". Esta feature
implementa WEB-01 del backlog (sprint 5): el cliente ve el menú de esa sucursal con descripciones y
precios, elige cantidades y conoce el total al momento, para armar su pedido.

El menú es común al restaurante, pero lo agotado es por sucursal (010) y no se muestra (RN3.5). Las reglas
del carrito son las mismas que en el chatbot (P-29): al menos 1 artículo, máximo 99 unidades por línea y
se permite total $0.00. Fuera de horario no se aceptan pedidos (P-26).

Por decisión del usuario:
- sólo los platillos **simples** (una variante ofrecida y sin grupos de modificadores visibles) se pueden
  agregar en esta feature; los demás se muestran con "Desde $X" hasta que WEB-01b agregue su panel;
- "Continuar" abre la pantalla "Tu pedido", con el aviso de que pronto se podrá enviar desde ahí (WEB-02)
  y el WhatsApp de la sucursal.

## Actores

- **Cliente**: cualquier persona, sin cuenta ni sesión, que consulta el menú de una sucursal activa.

## Historias de usuario

### HU-01: Menú público de la sucursal
Como cliente quiero consultar el menú a la venta en la sucursal que elegí para saber qué puedo pedir y cuánto cuesta.

- **RF-01**: Cuando cualquier persona, sin autenticarse, consulta `GET /api/r/{slug}/s/{sucursal}/menu`, el sistema deberá devolver las categorías activas que tengan algún platillo a la venta en esa sucursal, ordenadas por orden y nombre, cada una con su identificador, su nombre y sus platillos a la venta ordenados por orden y nombre.
- **RF-02**: El sistema deberá considerar a la venta en la sucursal un platillo con al menos una variante ofrecida según la regla de la 010 (010/RF-06: activo, de categoría activa, con variantes activas y sin agotar en la sucursal), y no deberá incluir los demás platillos ni las categorías que se queden sin platillos.
- **RF-03**: El sistema deberá devolver de cada platillo su identificador, su nombre, su descripción (o `null`) y su `tipo`: `simple`, con `varianteId` y `precio` de su única variante ofrecida, si tiene exactamente una variante ofrecida y ningún grupo de modificadores visible; o `configurable`, con `precioDesde` (el menor precio de sus variantes ofrecidas), en cualquier otro caso.
- **RF-04**: El sistema deberá considerar visible un grupo de modificadores vinculado al platillo o a alguna de sus variantes ofrecidas si está activo y completo (011/RF-12), y no deberá exponer en la respuesta grupos, opciones, marcas de agotado, elementos inactivos ni datos de otros restaurantes.
- **RF-05**: Si el restaurante no existe o está inactivo, el sistema deberá responder 404 "Restaurante no disponible"; si la sucursal no existe, está inactiva o es de otro restaurante, deberá responder 404 "Sucursal no disponible".

### HU-02: Catálogo en la web
Como cliente quiero ver el menú de la sucursal en su página para elegir lo que voy a pedir.

- **RF-06**: Cuando el cliente abre `/r/{slug}/s/{sucursal}` de una sucursal activa, el sistema deberá mostrar, con la marca del restaurante, el nombre de la sucursal, una sección por categoría con su nombre y una tarjeta por platillo con su nombre, su descripción (si tiene) y su precio con formato `$45.00`, en lugar del aviso "El menú en línea estará disponible pronto".
- **RF-07**: Cuando un platillo es `configurable`, el sistema deberá mostrar "Desde $X" y el aviso "Pronto podrás elegirlo en línea", sin control de cantidad.
- **RF-08**: Si el menú no tiene categorías, el sistema deberá mostrar "Por ahora no hay platillos disponibles en esta sucursal." Si la consulta del menú falla, deberá mostrar "No se pudo cargar el menú. Inténtalo de nuevo."
- **RF-09**: Si la sucursal está cerrada, el sistema deberá mostrar el menú con el aviso de su estado (008/RF-02, p. ej. "Cerrado · abre mañana a las 09:00") y deshabilitar los controles de cantidad y "Continuar".
- **RF-10**: Si la sucursal de la ruta no existe o está inactiva, el sistema deberá llevar al cliente a `/r/{slug}` con el aviso "Esa sucursal no está disponible." (como 008/RF-11).

### HU-03: Cotizador
Como cliente quiero elegir cantidades y ver el total al momento para conocer cuánto voy a pagar.

- **RF-11**: Cuando un platillo es `simple`, el sistema deberá mostrar el control de cantidad con los botones "Quitar uno de {platillo}" y "Agregar uno de {platillo}" y la cantidad, que empieza en 0, no baja de 0 y no sube de 99.
- **RF-12**: El sistema deberá mostrar una barra fija al pie con "Total a pagar" y el total, calculado como la suma de precio × cantidad sin errores de redondeo (3 × $33.33 = $99.99), y el número de artículos ("1 artículo", "N artículos").
- **RF-13**: El sistema deberá habilitar "Continuar" sólo si hay al menos 1 artículo, aunque el total sea $0.00, y la sucursal está abierta.
- **RF-14**: Cuando el cliente cambia una cantidad, el sistema deberá conservarla en el navegador para esa sucursal mientras la pestaña siga abierta, de modo que al recargar o volver de "Tu pedido" se mantenga; las cantidades de una sucursal no deberán aparecer en otra.
- **RF-15**: Si una cantidad guardada corresponde a un platillo que ya no está a la venta como simple en esa sucursal, el sistema deberá quitarla y mostrar "Algunos platillos ya no están disponibles y se quitaron de tu pedido."; el nombre y el precio de cada línea deberán salir siempre del menú actual.

### HU-04: Tu pedido
Como cliente quiero revisar lo que elegí antes de enviarlo para comprobar que está bien.

- **RF-16**: Cuando el cliente pulsa "Continuar", el sistema deberá abrir `/r/{slug}/s/{sucursal}/pedido` con el título "Tu pedido", una línea por platillo con su nombre, cantidad, precio unitario y subtotal, y el total.
- **RF-17**: El sistema deberá mostrar en "Tu pedido" el enlace "Seguir pidiendo" a `/r/{slug}/s/{sucursal}` y el aviso "Muy pronto podrás enviar tu pedido desde aquí. Mientras tanto, pídelo por WhatsApp" con el WhatsApp de la sucursal (formato y enlace de 008/RF-06).
- **RF-18**: Si no hay artículos, el sistema deberá mostrar "Tu pedido está vacío" con el enlace "Ver el menú" a `/r/{slug}/s/{sucursal}`. Si la sucursal no existe o está inactiva, deberá actuar como en RF-10.

## Requisitos no funcionales

- **RNF-01**: Aislamiento (Art. 12.5): el menú de una sucursal del restaurante A nunca incluye datos del B, y una sucursal del B consultada con el slug de A responde 404.
- **RNF-02**: Los precios viajan como número JSON y el cálculo del total en el navegador no usa sumas en coma flotante sin redondear (se calcula en centavos); el total mostrado es sólo una vista previa: el servidor lo recalculará al registrar el pedido (WEB-02).
- **RNF-03**: Las pantallas funcionan en escritorio (1440 px) y móvil (390 px), la barra del total queda visible al desplazarse y sólo se usan colores de las variables de tema (Art. 15.3).
- **RNF-04**: El endpoint del menú resuelve el menú, lo agotado y los grupos con un número fijo de consultas, sin una consulta por platillo.

## Fuera de alcance

- Elegir variantes y modificadores en la web, el panel "Elegir" y editar las líneas desde "Tu pedido" (WEB-01b).
- Registrar el pedido, los datos del cliente y la validación del servidor al enviar (WEB-02, P-31).
- Fotos de platillos, detalle con ingredientes (P-34, WEB-01b) y búsqueda en el menú.
- Guardar el carrito más allá de la pestaña o entre dispositivos.

## Preguntas abiertas

- Ninguna
