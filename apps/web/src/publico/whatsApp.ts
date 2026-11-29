/** `+525512345678` → `+52 55 1234 5678`; cualquier otro valor se devuelve tal cual. */
export function formatearWhatsApp(numero: string): string {
  const m = /^\+(\d{2})(\d{2})(\d{4})(\d{4})$/.exec(numero);
  return m ? `+${m[1]} ${m[2]} ${m[3]} ${m[4]}` : numero;
}

/** Enlace `wa.me` con el número sólo en dígitos y el texto `Hola`. */
export function enlaceWhatsApp(numero: string): string {
  return `https://wa.me/${numero.replace(/\D/g, '')}?text=Hola`;
}
