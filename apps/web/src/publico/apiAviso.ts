import { pedirApi } from '../api/cliente';

export type AvisoPrivacidad = {
  version: string;
  fechaActualizacion: string;
  titulo: string;
  responsable: {
    razonSocial: string;
    nombreComercial: string | null;
    domicilio: string;
    correoContacto: string;
    telefonoContacto: string | null;
  };
  secciones: { titulo: string; parrafos: string[] }[];
  textoConsentimiento: string;
  textoBienvenidaWhatsApp: string;
};

export function claveAviso(slug: string) {
  return ['aviso-privacidad', slug] as const;
}

/** Aviso vigente del restaurante (014/RF-05); endpoint anónimo: nunca se envía token. */
export function obtenerAviso(slug: string): Promise<AvisoPrivacidad> {
  return pedirApi<AvisoPrivacidad>(`/api/r/${encodeURIComponent(slug)}/aviso-privacidad`);
}

const formatoFecha = new Intl.DateTimeFormat('es-MX', { dateStyle: 'long', timeZone: 'UTC' });

/**
 * `2026-11-10` → `10 de noviembre de 2026` (014/RF-08). La fecha se interpreta en UTC para que la zona horaria
 * del navegador no la mueva un día; si no tiene el formato `AAAA-MM-DD`, se devuelve tal cual.
 */
export function fechaLarga(iso: string): string {
  const partes = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(iso.trim());
  if (!partes) return iso;
  const fecha = new Date(Date.UTC(Number(partes[1]), Number(partes[2]) - 1, Number(partes[3])));
  return Number.isNaN(fecha.getTime()) ? iso : formatoFecha.format(fecha);
}
