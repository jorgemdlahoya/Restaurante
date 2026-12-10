import { test, expect } from '@playwright/test';
import { crearCategoria, crearPlatillo, crearRestauranteConSucursalAbierta, enviarPedido, fila } from './arranquePedido';

// Flujo real de la feature 016 contra el sistema levantado con `docker compose up`: el cliente registra su pedido y
// lo confirma con el código de WhatsApp. Necesita la API con WHATSAPP_MODO_PRUEBAS=true (el código se muestra en la
// página) y el aviso de ejemplo montado en AVISOS_PRIVACIDAD_DIR (el registro exige un aviso vigente).

const AVISO_MODO_PRUEBAS = /Modo de pruebas: tu código es (\d{4})/;

test('016/RF-05: el cliente confirma su pedido con el código de WhatsApp', async ({ page, browser }) => {
  const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-conf');

  await page.goto(`/r/${slug}/menu/categorias`);
  await crearCategoria(page, 'Bebidas', '1');
  await fila(page, 'Bebidas').getByRole('link', { name: 'Platillos' }).click();
  await crearPlatillo(page, 'Agua de jamaica', '33.33');

  // El cliente (contexto nuevo, sin sesión) pide un agua y envía su pedido.
  const contexto = await browser.newContext();
  try {
    const cliente = await contexto.newPage();
    await cliente.goto(`/r/${slug}/s/centro`);
    await expect(cliente.getByRole('heading', { level: 1, name: 'Centro' })).toBeVisible();
    await cliente.getByRole('button', { name: 'Agregar uno de Agua de jamaica' }).click();
    await cliente.getByRole('button', { name: 'Continuar' }).click();
    await expect(cliente.getByRole('heading', { level: 1, name: 'Tu pedido' })).toBeVisible();
    await enviarPedido(cliente, 'José Ñúñez', '55 1234 5678');

    await expect(cliente).toHaveURL(new RegExp(`/r/${slug}/s/centro/pedido/[^/]+/confirmar$`));
    await expect(cliente.getByRole('heading', { level: 1, name: 'Pedido #1 registrado' })).toBeVisible();

    // 016/RF-17: en modo de pruebas la página muestra el código; sin él la prueba no puede leerlo.
    const aviso = cliente.getByText(AVISO_MODO_PRUEBAS);
    if ((await aviso.count()) === 0) {
      throw new Error('Activa WHATSAPP_MODO_PRUEBAS=true en la API');
    }
    const codigo = AVISO_MODO_PRUEBAS.exec((await aviso.textContent()) ?? '')![1];
    const codigoIncorrecto = String((Number(codigo) + 1) % 10000).padStart(4, '0');

    const campo = cliente.getByRole('textbox', { name: 'Código', exact: true });
    const confirmar = cliente.getByRole('button', { name: 'Confirmar pedido' });

    // Un código distinto descuenta un intento.
    await campo.fill(codigoIncorrecto);
    await confirmar.click();
    await expect(campo).toHaveAccessibleDescription(/Te quedan 2 intentos/);

    // El código correcto confirma el pedido.
    await campo.fill(codigo);
    await confirmar.click();
    await expect(cliente.getByRole('heading', { level: 1, name: '¡Pedido #1 confirmado!' })).toBeVisible();
  } finally {
    await contexto.close();
  }
});
