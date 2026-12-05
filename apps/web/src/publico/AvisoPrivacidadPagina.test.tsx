import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { fechaLarga, type AvisoPrivacidad } from './apiAviso';
import { Aviso } from './AvisoPrivacidadPagina';

const AVISO: AvisoPrivacidad = {
  version: '1.0',
  fechaActualizacion: '2026-11-10',
  titulo: 'Aviso de Privacidad',
  responsable: {
    razonSocial: 'La Esquina S.A. de C.V.',
    nombreComercial: null,
    domicilio: 'Av. Juárez 1',
    correoContacto: 'privacidad@laesquina.test',
    telefonoContacto: null,
  },
  secciones: [{ titulo: 'Datos que recabamos', parrafos: ['Nombre y WhatsApp.'] }],
  textoConsentimiento: 'Acepto',
  textoBienvenidaWhatsApp: 'Consulta {url}',
};

describe('fechaLarga', () => {
  it('014/RF-08: fecha larga sin desfase de zona', () => {
    expect(fechaLarga('2026-11-10')).toBe('10 de noviembre de 2026');
    expect(fechaLarga('2026-01-01')).toBe('1 de enero de 2026');
    expect(fechaLarga('2026-12-31')).toBe('31 de diciembre de 2026');
    expect(fechaLarga('no es fecha')).toBe('no es fecha');
  });
});

describe('Aviso', () => {
  it('014/RF-08: responsable sin opcionales', () => {
    render(<Aviso aviso={AVISO} />);
    expect(screen.getByRole('heading', { level: 1, name: 'Aviso de Privacidad' })).toBeInTheDocument();
    expect(screen.getByText('Última actualización: 10 de noviembre de 2026')).toBeInTheDocument();
    const responsable = screen.getByRole('region', { name: 'Responsable de los datos' });
    expect(responsable).toHaveTextContent('La Esquina S.A. de C.V.');
    expect(responsable).toHaveTextContent('privacidad@laesquina.test');
    expect(responsable.querySelectorAll('p')).toHaveLength(3);
    expect(screen.getByRole('heading', { level: 2, name: 'Datos que recabamos' })).toBeInTheDocument();
  });

  it('014/RF-08: responsable con opcionales', () => {
    const conOpcionales: AvisoPrivacidad = {
      ...AVISO,
      responsable: { ...AVISO.responsable, nombreComercial: 'La Esquina', telefonoContacto: '+52 55 0000 0000' },
      secciones: [
        { titulo: 'Igual', parrafos: ['Uno'] },
        { titulo: 'Igual', parrafos: ['Dos'] },
      ],
    };
    render(<Aviso aviso={conOpcionales} />);
    const responsable = screen.getByRole('region', { name: 'Responsable de los datos' });
    expect(responsable).toHaveTextContent('La Esquina');
    expect(responsable).toHaveTextContent('+52 55 0000 0000');
    expect(responsable.querySelectorAll('p')).toHaveLength(5);
    expect(screen.getAllByRole('heading', { level: 2, name: 'Igual' })).toHaveLength(2);
  });
});
