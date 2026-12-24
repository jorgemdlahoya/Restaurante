import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import type { Rol } from '../api/auth';
import { MenuLateral } from './MenuLateral';

function montar(ruta = '/r/la-esquina/inicio', rol: Rol = 'cajero') {
  const enrutador = createMemoryRouter(
    [{ path: '/r/:slug/*', element: <MenuLateral slug="la-esquina" nombreRestaurante="La Esquina" rol={rol} /> }],
    { initialEntries: [ruta] },
  );
  render(<RouterProvider router={enrutador} />);
  return enrutador;
}

const botonAbrir = () => screen.getByRole('button', { name: 'Abrir menú' });
// Cerrado, el diálogo está oculto y Testing Library no le calcula el nombre: se busca sólo por su rol.
const dialogo = () => screen.getByRole('dialog', { hidden: true });

function abrir() {
  fireEvent.click(botonAbrir());
  return dialogo();
}

function esperarCerrado() {
  expect(dialogo()).not.toHaveAttribute('open');
  expect(botonAbrir()).toHaveAttribute('aria-expanded', 'false');
}

const formasDeCerrar: [string, () => void][] = [
  ['«Cerrar menú»', () => fireEvent.click(screen.getByRole('button', { name: 'Cerrar menú' }))],
  // jsdom no traduce la tecla Esc: el navegador la entrega al diálogo como el evento `cancel`.
  ['Esc', () => fireEvent(dialogo(), new Event('cancel', { cancelable: true }))],
  ['el clic en el fondo', () => fireEvent.click(dialogo())],
];

describe('MenuLateral', () => {
  it('032/RF-01: muestra el botón «Abrir menú» con el panel cerrado', () => {
    montar();
    expect(botonAbrir()).toHaveAttribute('type', 'button');
    expect(botonAbrir()).toHaveAttribute('aria-haspopup', 'dialog');
    expect(dialogo()).toHaveAttribute('aria-label', 'Menú');
    esperarCerrado();
  });

  it('032/RF-02: al pulsar «Abrir menú» muestra el nombre del restaurante, Inicio y las secciones del rol', () => {
    montar();
    const panel = abrir();
    expect(panel).toHaveAttribute('open');
    expect(botonAbrir()).toHaveAttribute('aria-expanded', 'true');
    expect(within(panel).getByText('La Esquina')).toBeInTheDocument();

    const navegacion = within(panel).getByRole('navigation', { name: 'Secciones' });
    const enlaces = within(navegacion).getAllByRole('link');
    expect(enlaces.map((e) => e.textContent)).toEqual(['Inicio', 'Agotados', 'Caja']);
    expect(enlaces.map((e) => e.getAttribute('href'))).toEqual([
      '/r/la-esquina/inicio',
      '/r/la-esquina/disponibilidad',
      '/r/la-esquina/tablero/caja',
    ]);
    expect(within(navegacion).getByRole('separator')).toBeInTheDocument();
  });

  it('032/RF-04: la sección de la ruta actual lleva aria-current="page"', () => {
    montar('/r/la-esquina/menu/platillos/p1/variantes', 'administrador_general');
    const panel = abrir();
    expect(within(panel).getByRole('link', { name: 'Menú' })).toHaveAttribute('aria-current', 'page');
    expect(within(panel).getByRole('link', { name: 'Inicio' })).not.toHaveAttribute('aria-current');
    expect(panel.querySelectorAll('[aria-current]')).toHaveLength(1);
  });

  it('032/RF-05: elegir una opción navega a su ruta y cierra el panel', async () => {
    const enrutador = montar();
    const panel = abrir();
    await act(async () => {
      fireEvent.click(within(panel).getByRole('link', { name: 'Caja' }));
    });
    expect(enrutador.state.location.pathname).toBe('/r/la-esquina/tablero/caja');
    esperarCerrado();
  });

  it('032/RF-05: elegir la sección actual también cierra el panel', async () => {
    montar();
    const panel = abrir();
    await act(async () => {
      fireEvent.click(within(panel).getByRole('link', { name: 'Inicio' }));
    });
    esperarCerrado();
  });

  it.each(formasDeCerrar)(
    '032/RF-06: %s cierra sin navegar y devuelve el foco a «Abrir menú»',
    (_forma, cerrar) => {
      const enrutador = montar();
      abrir();
      cerrar();
      esperarCerrado();
      expect(botonAbrir()).toHaveFocus();
      expect(enrutador.state.location.pathname).toBe('/r/la-esquina/inicio');
    },
  );

  it('032/RF-06: un clic dentro del panel no lo cierra', () => {
    montar();
    const panel = abrir();
    fireEvent.click(within(panel).getByText('La Esquina'));
    expect(panel).toHaveAttribute('open');
  });

  it('032/RF-07: al abrir, el foco está en «Cerrar menú»', () => {
    montar();
    abrir();
    expect(screen.getByRole('button', { name: 'Cerrar menú' })).toHaveFocus();
  });

  it('032/RF-07: Tab en la última opción vuelve a «Cerrar menú» y Mayús+Tab en «Cerrar menú» va a la última', () => {
    montar();
    const panel = abrir();
    const cerrarMenu = within(panel).getByRole('button', { name: 'Cerrar menú' });
    const caja = within(panel).getByRole('link', { name: 'Caja' });

    fireEvent.keyDown(cerrarMenu, { key: 'Tab', shiftKey: true });
    expect(caja).toHaveFocus();
    fireEvent.keyDown(caja, { key: 'Tab' });
    expect(cerrarMenu).toHaveFocus();
  });

  it('032/RF-02: el panel se monta en el cuerpo del documento, fuera del encabezado que contiene el botón', () => {
    montar();
    expect(dialogo().parentElement).toBe(document.body);
  });

  it('032/RF-05: al cambiar de ruta con el panel abierto (Atrás), el panel queda cerrado', async () => {
    const enrutador = montar();
    await act(() => enrutador.navigate('/r/la-esquina/tablero/caja'));
    expect(abrir()).toHaveAttribute('open');
    await act(() => enrutador.navigate(-1));
    expect(enrutador.state.location.pathname).toBe('/r/la-esquina/inicio');
    esperarCerrado();
  });

  it('032/RF-06: abrir y cerrar tres veces deja el foco en «Abrir menú» y el diálogo cerrado', () => {
    montar();
    for (let vez = 0; vez < 3; vez += 1) {
      expect(abrir()).toHaveAttribute('open');
      fireEvent.click(screen.getByRole('button', { name: 'Cerrar menú' }));
    }
    esperarCerrado();
    expect(botonAbrir()).toHaveFocus();
  });
});
