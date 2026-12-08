# Avisos de privacidad

Esta carpeta contiene el aviso de privacidad de cada restaurante. La API los lee de la carpeta
indicada por `AVISOS_PRIVACIDAD_DIR` (en Docker Compose: `/app/avisos`, montada desde aquí en
sólo lectura). Si la variable no existe, usa `avisos` junto a la aplicación; la variable es opcional
y no impide el arranque.

## Archivos

- `{slug}.json`: aviso del restaurante cuyo slug es `{slug}` (por ejemplo `la-parrilla.json`).
  Si existe, es el que se muestra.
- `_predeterminado.json`: respaldo para los restaurantes sin archivo propio. **Sólo para QA,
  staging y la suite completa de pruebas: en producción se quita** (datos ficticios; un restaurante
  sin archivo propio muestra entonces "Aviso de privacidad no disponible").

**Producción:** `docker-compose.yml` monta por defecto esta carpeta del repositorio, que incluye
`_predeterminado.json`. En producción define `AVISOS_PRIVACIDAD_HOST_DIR` (por ejemplo en `.env`)
apuntando a una carpeta propia del servidor, sin `_predeterminado.json`, con un `{slug}.json` por
restaurante. Así un `git pull` no restaura el aviso ficticio.

## Formato

```json
{
  "version": "1.0",
  "fechaActualizacion": "2026-11-10",
  "titulo": "Aviso de Privacidad",
  "responsable": {
    "razonSocial": "...", "nombreComercial": "...", "domicilio": "...",
    "correoContacto": "...", "telefonoContacto": "..."
  },
  "secciones": [ { "titulo": "...", "parrafos": ["..."] } ],
  "textoConsentimiento": "...",
  "textoBienvenidaWhatsApp": "Consulta nuestro Aviso de Privacidad en {url}"
}
```

Obligatorios (texto no vacío): `version`, `fechaActualizacion` (`AAAA-MM-DD`), `titulo`,
`responsable.razonSocial`, `responsable.domicilio`, `responsable.correoContacto`, al menos una
sección con título y un párrafo con texto, `textoConsentimiento` y `textoBienvenidaWhatsApp`.
`responsable.nombreComercial` y `responsable.telefonoContacto` son opcionales.

## Cambiar un aviso sin reiniciar

Edita o reemplaza el archivo: la API compara la fecha de modificación en cada consulta y recarga
sólo cuando cambia. No hay que reiniciar nada.

Si el archivo nuevo es inválido (JSON roto, campo faltante, fecha mal formada), se **sigue sirviendo
la última versión válida** y la API escribe una alerta en el log (`Warning`, con la ruta del archivo
y la lista de errores). Si nunca hubo una versión válida, el log es `Error` y el aviso no está
disponible. Al corregir el archivo se usa la versión nueva.
