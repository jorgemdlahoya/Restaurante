---
feature: 033-boton-pedir-en-linea-con-los-mismos-colo
estado: borrador
---
# Requerimiento: Botón Pedir en línea con los mismos colores que el botón Acento de la vista previa de la paleta

## Contexto y propósito

En el directorio público de cada restaurante (`/r/{slug}`, feature 008) cada tarjeta de sucursal tiene el botón
"Pedir en línea". Hoy ese botón usa el color de acento de fondo y el color **oscuro** para el texto, mientras que la
vista previa de colores del portal de plataforma (`VistaPreviaPaleta`) muestra el botón "Acento" con el color de acento
de fondo y el color **de fondo** para el texto, en negrita. Con paletas como la de «Rinconcito de la CDMX» (acento verde,
oscuro negro) el botón público no se parece a lo que el administrador de plataforma vio al configurar la paleta.

El propósito es que la vista previa sea fiable: el botón "Pedir en línea" que ve el cliente debe verse igual que el
botón "Acento" de la vista previa.

## Actores

- **Cliente**: cualquier persona, sin sesión, que abre el directorio del restaurante para elegir sucursal.
- **Administrador de plataforma**: configura la paleta del restaurante y la revisa en la vista previa.

## Historias de usuario

### HU-01: Botón Pedir en línea con los colores de acento de la vista previa
Como cliente quiero ver el botón "Pedir en línea" con los colores de acento del restaurante, tal como aparecen en la vista previa de la paleta, para reconocer la marca y leer bien el botón.

- **RF-01**: Cuando la sucursal está abierta, el sistema deberá mostrar el enlace "Pedir en línea" con el color de acento de la paleta del restaurante como fondo, el color de fondo de la paleta como color del texto y el texto en negrita (peso 700), igual que el botón "Acento" de la vista previa de la paleta.
- **RF-02**: Si la sucursal está cerrada, el sistema deberá mostrar el botón "Pedir en línea" deshabilitado con los mismos colores de fondo y de texto que RF-01, atenuado como hasta ahora.

## Requisitos no funcionales

- **RNF-01**: Los colores del botón deberán salir sólo de las variables de tema (`--color-acento`, `--color-fondo`), sin colores literales (Art. 15 de la constitución).
- **RNF-02**: El cambio no deberá alterar el comportamiento del botón (destino del enlace, estado deshabilitado, texto) definido en 008/RF-07.

## Fuera de alcance

- Los demás botones de las páginas públicas (por ejemplo "Ver pedido" o los del menú de la sucursal).
- La vista previa de la paleta del portal de plataforma (no cambia).
- Validar o avisar del contraste de una paleta, o elegir el color del texto automáticamente.
- Cambios en el backend o en la paleta guardada de algún restaurante.

## Preguntas abiertas

- Ninguna
