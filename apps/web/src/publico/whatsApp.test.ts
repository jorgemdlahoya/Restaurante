import { describe, expect, it } from 'vitest';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

describe('whatsApp', () => {
  it.each([
    ['+525512345678', '+52 55 1234 5678', 'https://wa.me/525512345678?text=Hola'],
    ['5512345678', '5512345678', 'https://wa.me/5512345678?text=Hola'],
  ])('008/RF-06: formatea el WhatsApp y arma el enlace (%s)', (numero, formateado, enlace) => {
    expect(formatearWhatsApp(numero)).toBe(formateado);
    expect(enlaceWhatsApp(numero)).toBe(enlace);
  });
});
