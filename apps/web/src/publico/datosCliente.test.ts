import { describe, expect, it } from 'vitest';
import { erroresNombre, erroresTelefono, normalizarTelefono } from './datosCliente';

describe('datosCliente', () => {
  it.each([
    ['Ana López', null],
    ['  José Ñúñez  ', null],
    ["O'Connor-Smith", null],
    ['O’Brien', null],
    ['José Pérez', null], // NFD: igual que el servidor, se compone antes de validar
    ['Al', 'El nombre debe tener al menos 3 caracteres'],
    ['   ab   ', 'El nombre debe tener al menos 3 caracteres'],
    ['', 'El nombre debe tener al menos 3 caracteres'],
    ['A'.repeat(81), 'El nombre no puede superar 80 caracteres'],
    ['Ana123', 'El nombre sólo puede tener letras, espacios, apóstrofo y guion'],
    ['-Ana', 'El nombre sólo puede tener letras, espacios, apóstrofo y guion'],
    ['Ana@', 'El nombre sólo puede tener letras, espacios, apóstrofo y guion'],
  ])('015/RF-14: reglas de nombre (%j)', (nombre, esperado) => {
    expect(erroresNombre(nombre)).toBe(esperado);
  });

  it('015/RF-14: reglas de nombre, acepta exactamente 3 y 80 caracteres', () => {
    expect(erroresNombre('Ana')).toBeNull();
    expect(erroresNombre('A'.repeat(80))).toBeNull();
  });

  it.each([
    ['55 1234 5678', '+525512345678'],
    ['(55) 1234-5678', '+525512345678'],
    ['5512345678', '+525512345678'],
  ])('015/RF-14: reglas de teléfono, normaliza %j', (telefono, normalizado) => {
    expect(erroresTelefono(telefono)).toBeNull();
    expect(normalizarTelefono(telefono)).toBe(normalizado);
  });

  it.each(['', '551234567', '55123456789', '55123456ab', '+52 55 1234 5678', '٥٥١٢٣٤٥٦٧٨'])(
    '015/RF-14: reglas de teléfono, rechaza %j',
    (telefono) => {
      expect(erroresTelefono(telefono)).toBe('El teléfono debe tener 10 dígitos');
      expect(normalizarTelefono(telefono)).toBeNull();
    },
  );
});
