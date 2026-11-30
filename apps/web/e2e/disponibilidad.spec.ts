import { expect, test, type Page } from '@playwright/test';
import { simularIdentidad, simularLoginRestaurante } from './apiSimulada';
import {
  platilloDisponible,
  simularDisponibilidad,
  type DisponibilidadSimulada,
} from './apiSimuladaDisponibilidad';
import { simularSucursales, sucursal } from './apiSimuladaSucursales';
import { simularMiSesion } from './apiSimuladaUsuarios';

const LA_ESQUINA = { nombre: 'La Esquina', slug: 'la-esquina', paleta: {}, logoUrl: null };
const CENTRO = sucursal({ id: 's1', nombre: 'Centro', slug: 'centro' });
const NORTE = sucursal({ id: 's2', nombre: 'Norte', slug: 'norte' });

function menuCentro(): DisponibilidadSimulada {
  return {
    categorias: [
      {
        id: 'c1',
        nombre: 'Pozoles',
        platillos: [
          platilloDisponible({
            id: 'p1',
            nombre: 'Pozole rojo',
            variantes: [
              { id: 'v1', nombre: 'Grande', agotada: false },
              { id: 'v2', nombre: 'Chico', agotada: true },
            ],
          }),
          platilloDisponible({
            id: 'p2',
            nombre: 'Pozole verde',
            agotado: true,
            variantes: [{ id: 'v3', nombre: 'Grande', agotada: false }],
          }),
        ],
      },
      { id: 'c2', nombre: 'Bebidas', platillos: [platilloDisponible({ id: 'p3', nombre: 'Agua de horchata' })] },
    ],
  };
}

function menuNorte(): DisponibilidadSimulada {
  const menu = menuCentro();
  menu.categorias[0].platillos[0].agotado = true;
  menu.categorias[0].platillos[1].agotado = false;
  return menu;
}

async function entrar(page: Page, rol: string, sucursales: { slug: string; nombre: string }[] = []) {
  await simularIdentidad(page, LA_ESQUINA);
  await simularLoginRestaurante(page, 'la-esquina', { nombreUsuario: 'ana', contrasena: 'Clave-123', rol });
  await simularMiSesion(page, 'la-esquina', { nombreUsuario: 'ana', rol, sucursales });
  await simularSucursales(page, 'la-esquina', [CENTRO, NORTE]);
  await page.goto('/r/la-esquina/login');
  await page.getByLabel('Usuario').fill('ana');
  await page.getByLabel('Contraseña').fill('Clave-123');
  await page.getByRole('button', { name: 'Iniciar sesión' }).click();
  await expect(page).toHaveURL(/\/r\/la-esquina\/inicio$/);
}

/** Fila de un platillo (`Pozole rojo`) o de una variante (`Pozole rojo · Grande`). */
function fila(page: Page, nombre: string) {
  return page.getByRole('listitem', { name: nombre, exact: true });
}

test('010/RF-09: el inicio enlaza a Agotados y el general elige entre todas las sucursales', async ({ page }) => {
  await simularDisponibilidad(page, 'la-esquina', { centro: menuCentro(), norte: menuNorte() });
  await entrar(page, 'administrador_general');

  await page.getByRole('link', { name: 'Agotados' }).click();

  await expect(page).toHaveURL(/\/r\/la-esquina\/disponibilidad$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Agotados' })).toBeVisible();
  await expect(page.getByLabel('Sucursal').locator('option')).toHaveText(['Centro', 'Norte']);
  await expect(fila(page, 'Pozole rojo').getByRole('button', { name: 'Agotado' })).toBeVisible();

  await page.getByLabel('Sucursal').selectOption({ label: 'Norte' });

  await expect(fila(page, 'Pozole rojo').getByRole('button', { name: 'Disponible' })).toBeVisible();
  await expect(fila(page, 'Pozole verde').getByRole('button', { name: 'Agotado' })).toBeVisible();
});

test('010/RF-09: con una sola sucursal se muestra su nombre sin selector', async ({ page }) => {
  await simularDisponibilidad(page, 'la-esquina', { centro: menuCentro() });
  await entrar(page, 'cocinero', [{ slug: 'centro', nombre: 'Centro' }]);

  await page.getByRole('link', { name: 'Agotados' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Agotados' })).toBeVisible();
  await expect(page.getByLabel('Sucursal')).toHaveCount(0);
  await expect(page.getByText('Sucursal: Centro')).toBeVisible();
  await expect(fila(page, 'Pozole rojo')).toBeVisible();
});

test('010/RF-10: muestra categorías, platillos y variantes con su estado', async ({ page }) => {
  await simularDisponibilidad(page, 'la-esquina', { centro: menuCentro() });
  await entrar(page, 'cocinero', [{ slug: 'centro', nombre: 'Centro' }]);
  await page.goto('/r/la-esquina/disponibilidad');

  await expect(page.getByRole('heading', { level: 2, name: 'Pozoles' })).toBeVisible();
  await expect(page.getByRole('heading', { level: 2, name: 'Bebidas' })).toBeVisible();

  await expect(fila(page, 'Pozole rojo').getByRole('button', { name: 'Agotado' })).toBeVisible();
  await expect(fila(page, 'Pozole rojo · Grande').getByRole('button', { name: 'Agotado' })).toBeVisible();
  await expect(fila(page, 'Pozole rojo · Chico').getByRole('button', { name: 'Disponible' })).toBeVisible();

  await expect(fila(page, 'Pozole verde')).toContainText('Agotado');
  await expect(fila(page, 'Pozole verde').getByRole('button', { name: 'Disponible' })).toBeVisible();
  await expect(fila(page, 'Pozole verde · Grande')).toContainText('Agotado por el platillo');
  await expect(fila(page, 'Pozole verde · Grande').getByRole('button')).toHaveCount(0);
});

test('010/RF-10: una sucursal sin nada a la venta muestra el aviso', async ({ page }) => {
  await simularDisponibilidad(page, 'la-esquina', { centro: { categorias: [] } });
  await entrar(page, 'cocinero', [{ slug: 'centro', nombre: 'Centro' }]);
  await page.goto('/r/la-esquina/disponibilidad');

  await expect(page.getByText('No hay platillos a la venta en esta sucursal.')).toBeVisible();
  await expect(page.getByRole('listitem')).toHaveCount(0);
});

test('010/RF-13: el cajero ve los estados sin botones y el aviso', async ({ page }) => {
  await simularDisponibilidad(page, 'la-esquina', { centro: menuCentro() });
  await entrar(page, 'cajero', [{ slug: 'centro', nombre: 'Centro' }]);

  await page.getByRole('link', { name: 'Agotados' }).click();

  await expect(page.getByText('Sólo el administrador o la cocina pueden cambiar la disponibilidad.')).toBeVisible();
  await expect(fila(page, 'Pozole verde')).toContainText('Agotado');
  await expect(fila(page, 'Pozole rojo · Chico')).toContainText('Agotado');
  await expect(page.getByRole('main').getByRole('button', { name: /^(Agotado|Disponible)$/ })).toHaveCount(0);
});

test('010/RF-14: si la API responde 404 se ve Sucursal no disponible', async ({ page }) => {
  await simularDisponibilidad(page, 'la-esquina', { centro: menuCentro() });
  await entrar(page, 'cocinero', [{ slug: 'sur', nombre: 'Sur' }]);
  await page.goto('/r/la-esquina/disponibilidad');

  await expect(page.getByRole('alert')).toContainText('Sucursal no disponible');
  await expect(page.getByRole('listitem')).toHaveCount(0);
});
