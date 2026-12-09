// Reglas del formulario del pedido web (015/RF-14); deben dar el mismo veredicto y los mismos mensajes que el
// servidor (NombreCliente y TelefonoMexico del dominio).

const LONGITUD_MINIMA = 3;
const LONGITUD_MAXIMA = 80;
const NOMBRE_PERMITIDO = /^[\p{L}][\p{L}\s'’-]*$/u;
const TELEFONO_MENSAJE = 'El teléfono debe tener 10 dígitos';

/** Unicode compuesto (NFC) y sin espacios en los extremos, igual que el servidor antes de validar. */
export function nombreCanonico(nombre: string): string {
  return nombre.normalize('NFC').trim();
}

/** Mensaje de error del nombre, o `null` si es válido. */
export function erroresNombre(nombre: string): string | null {
  const texto = nombreCanonico(nombre);
  if (texto.length < LONGITUD_MINIMA) return `El nombre debe tener al menos ${LONGITUD_MINIMA} caracteres`;
  if (texto.length > LONGITUD_MAXIMA) return `El nombre no puede superar ${LONGITUD_MAXIMA} caracteres`;
  if (!NOMBRE_PERMITIDO.test(texto)) return 'El nombre sólo puede tener letras, espacios, apóstrofo y guion';
  return null;
}

/** Quita espacios, guiones y paréntesis; con exactamente 10 dígitos devuelve `+52` + dígitos, si no `null`. */
export function normalizarTelefono(telefono: string): string | null {
  const limpio = telefono.replace(/[\s\-()]/g, '');
  return /^[0-9]{10}$/.test(limpio) ? `+52${limpio}` : null;
}

/** Mensaje de error del teléfono, o `null` si es válido. */
export function erroresTelefono(telefono: string): string | null {
  return normalizarTelefono(telefono) === null ? TELEFONO_MENSAJE : null;
}
