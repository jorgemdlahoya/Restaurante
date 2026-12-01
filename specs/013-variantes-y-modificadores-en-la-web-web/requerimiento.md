---
feature: 013-variantes-y-modificadores-en-la-web-web
estado: borrador
---
# Requerimiento: Variantes y modificadores en la web (WEB-01b)

## Contexto y propósito

La 012 (WEB-01) dejó el menú público de cada sucursal con cotizador, pero sólo los platillos **simples**
(una variante y sin grupos visibles) se pueden agregar; los demás muestran "Desde $X" y "Pronto podrás
elegirlo en línea". Esta feature implementa WEB-01b del backlog (sprint 6, P-15): el cliente elige la
variante y las opciones de los grupos de modificadores (009, 011) de un platillo en un panel, con el precio
al momento, y su pedido pasa a ser una lista de **líneas** (platillo + variante + opciones + cantidad, P-28)
que puede corregir en "Tu pedido", igual que hará el chatbot (paridad de reglas, P-13).

Reglas del backlog que se mantienen: un grupo obligatorio exige su mínimo; nadie elige más del máximo; al
cambiar de variante se limpian las selecciones de los grupos que sólo aplicaban a la anterior; la misma
configuración suma cantidades y otra configuración es otra línea; máximo 99 unidades por línea (P-29). El
servidor volverá a validar todo al registrar el pedido (WEB-02, RN-W1b.4): aquí la validación es del
navegador.

## Actores

- **Cliente**: cualquier persona, sin cuenta ni sesión, que arma su pedido en la página de una sucursal activa.

## Historias de usuario

### HU-01: Detalle del menú para elegir
Como cliente quiero que el menú traiga las variantes, grupos y opciones de cada platillo configurable para poder elegirlos.

- **RF-01**: Cuando cualquier persona consulta `GET /api/r/{slug}/s/{sucursal}/menu`, el sistema deberá devolver, además de lo de la 012, en cada platillo `configurable`: sus `ingredientes` (lista, posiblemente vacía), sus `variantes` ofrecidas en la sucursal (identificador, nombre y precio, en el orden de la 007) y sus `grupos` visibles vinculados al platillo; y en cada variante, sus `grupos` visibles vinculados a esa variante.
- **RF-02**: El sistema deberá devolver de cada grupo su identificador, nombre, `minimo`, `maximo`, `esObligatorio` y sus `opciones` activas no eliminadas (identificador, nombre y `precioExtra`) ordenadas por orden y nombre; los grupos de un mismo nivel deberán salir ordenados por nombre.
- **RF-03**: El sistema deberá considerar visible un grupo sólo si está activo y completo (011/RF-12), y no deberá devolver grupos de variantes no ofrecidas, opciones inactivas o eliminadas, ni ningún otro dato (orden interno, SKU, marcas de agotado, datos de otro restaurante). Los platillos `simple` no cambian respecto a la 012.

### HU-02: Panel "Elegir"
Como cliente quiero configurar un platillo en un panel para pedir exactamente lo que quiero.

- **RF-04**: Cuando un platillo es `configurable`, el sistema deberá mostrar en su tarjeta "Desde $X" y el botón "Elegir" (en lugar de "Pronto podrás elegirlo en línea") y, si el pedido ya tiene unidades de ese platillo, el texto "N en tu pedido".
- **RF-05**: Cuando el cliente pulsa "Elegir", el sistema deberá abrir un panel con el nombre del platillo, su descripción, sus ingredientes ("Incluye: …", si tiene), la elección de variante (con nombre y precio, la más barata preseleccionada) y los grupos que aplican: los del platillo y los de la variante elegida. En móvil, el panel deberá ocupar toda la pantalla. El panel deberá cerrarse con "Cerrar" o con la tecla Escape sin cambiar el pedido.
- **RF-06**: El sistema deberá mostrar en cada grupo su nombre, "Obligatorio" u "Opcional" y la regla ("Elige 2", "Hasta 3", "Elige 1 a 2", como 009/RF-19), y en cada opción su nombre y su costo extra ("+$10.00", o nada si es 0). Un grupo de máximo 1 y mínimo 1 se elige con botones de opción; los demás con casillas, y al llegar al máximo las casillas sin marcar deberán quedar deshabilitadas.
- **RF-07**: Cuando el cliente cambia de variante, el sistema deberá conservar las selecciones de los grupos del platillo y limpiar las de los grupos que sólo aplicaban a la variante anterior.
- **RF-08**: El sistema deberá mostrar una cantidad de 1 a 99 con botones "Quitar uno" y "Agregar uno", y el precio del panel calculado como (precio de la variante + suma de los costos extra elegidos) × cantidad, sin errores de redondeo.
- **RF-09**: El sistema deberá habilitar "Agregar al pedido" sólo si cada grupo que aplica tiene al menos su mínimo y como mucho su máximo de opciones elegidas y la sucursal está abierta; mientras falte un grupo obligatorio deberá indicar junto a él cuántas opciones faltan ("Elige 1 más").
- **RF-10**: Cuando el cliente pulsa "Agregar al pedido", el sistema deberá agregar la línea (platillo, variante, opciones elegidas y cantidad), cerrar el panel y actualizar la barra del total; si ya existe una línea con la misma variante y las mismas opciones, deberá sumar las cantidades sin pasar de 99 y, si se recortó, mostrar "Llegaste al máximo de 99 de este platillo.".

### HU-03: Pedido por líneas
Como cliente quiero que mi pedido conserve cada configuración por separado para que no se mezclen.

- **RF-11**: El sistema deberá guardar el pedido de cada sucursal como una lista de líneas (variante, opciones y cantidad) en el navegador mientras la pestaña siga abierta, convirtiendo a líneas sin opciones lo guardado con el formato de la 012; los platillos simples deberán seguir usando su control +/− sobre su línea sin opciones.
- **RF-12**: El sistema deberá calcular el total y el número de artículos de la barra (012/RF-12) a partir de las líneas, con el precio unitario de cada línea igual al precio de su variante más los costos extra de sus opciones según el menú actual.
- **RF-13**: Si una línea guardada tiene una variante que ya no se ofrece, una opción que ya no está a la venta en un grupo visible que aplique, o una selección que ya no cumple el mínimo o el máximo de algún grupo que aplica, el sistema deberá quitarla y mostrar el aviso de 012/RF-15 en el menú y en "Tu pedido".

### HU-04: Editar "Tu pedido"
Como cliente quiero corregir las líneas de mi pedido antes de enviarlo para no empezar de nuevo.

- **RF-14**: Cuando el cliente abre "Tu pedido", el sistema deberá mostrar cada línea con el nombre del platillo, su configuración (la variante, si el platillo tiene más de una, y las opciones elegidas por grupo, p. ej. "Grande · Salsa: Verde · Extras: Queso, Aguacate"), su cantidad, su precio unitario y su subtotal, y el total.
- **RF-15**: El sistema deberá ofrecer en cada línea los botones "Quitar uno", "Agregar uno" (cantidad de 1 a 99) y "Quitar del pedido", con nombres accesibles que incluyan el nombre del platillo, y recalcular subtotales, total y artículos al momento. Quitar la última línea deberá dejar el aviso "Tu pedido está vacío" (012/RF-18).
- **RF-16**: Si la sucursal está cerrada, el sistema deberá deshabilitar "Agregar al pedido" en el panel (con el estado de la sucursal visible) y los botones de cantidad de "Tu pedido".

## Requisitos no funcionales

- **RNF-01**: Aislamiento (Art. 12.5): el menú público de A no incluye variantes, grupos ni opciones del restaurante B.
- **RNF-02**: Precios y costos extra viajan como número JSON; el navegador calcula en centavos y nunca redondea en silencio; lo que muestra es una vista previa que WEB-02 recalculará.
- **RNF-03**: El panel y "Tu pedido" funcionan en escritorio (1440 px) y móvil (390 px), son accesibles con teclado (foco dentro del panel mientras está abierto y de vuelta al botón "Elegir" al cerrarlo) y sólo usan variables de tema (Art. 15.3).
- **RNF-04**: El endpoint del menú sigue resolviéndose con un número fijo de consultas, sin una consulta por platillo, grupo u opción.

## Fuera de alcance

- Registrar el pedido y la validación del servidor (WEB-02, P-31).
- Agotar opciones por sucursal (no existe en HU-6/010).
- Editar la configuración de una línea ya agregada (se quita y se vuelve a elegir); notas libres por platillo.
- Fotos de platillos y detalle con ingredientes de los platillos simples.

## Preguntas abiertas

- Ninguna
