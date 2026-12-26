import { test, expect, type APIRequestContext } from '@playwright/test';
import { ejecutorReal, limpiarDatosPrueba } from '../pruebas-stack/limpiezaDatosPrueba';
import { crearRestauranteConSucursalAbierta, credencialesAdmin } from './arranquePedido';

// 034: la limpieza de datos de prueba contra el sistema levantado. Se limita con `patron` al restaurante que crea esta
// prueba, para no borrar los de las pruebas que corren en paralelo (todas crean slugs `e2e-`).

const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5000';

async function listarSlugs(request: APIRequestContext) {
  const admin = credencialesAdmin();
  const login = await request.post(`${apiUrl}/api/plataforma/auth/login`, {
    data: { nombreUsuario: admin.usuario, contrasena: admin.clave },
  });
  expect(login.ok()).toBe(true);
  const { token } = (await login.json()) as { token: string };

  const lista = await request.get(`${apiUrl}/api/plataforma/restaurantes`, {
    headers: { Authorization: `Bearer ${token}` },
  });
  expect(lista.ok()).toBe(true);
  return ((await lista.json()) as { slug: string }[]).map((restaurante) => restaurante.slug).sort();
}

const sinPrefijoE2e = (slugs: string[]) => slugs.filter((slug) => !slug.startsWith('e2e-'));

test.describe.serial('034: limpieza de los datos de prueba', () => {
  test.skip(process.env.E2E_LIMPIEZA === 'no', 'E2E_LIMPIEZA=no omite la limpieza: no hay nada que comprobar.');

  // Los toma la prueba de RF-01 alrededor de su limpieza y los compara la de RF-03.
  let conservadosAntes: string[];
  let conservadosDespues: string[];

  test('034/RF-01: la limpieza borra un restaurante e2e- y sus datos', async ({ page, request }) => {
    test.setTimeout(90_000);
    const { slug } = await crearRestauranteConSucursalAbierta(page, 'e2e-limp');
    const identidad = () => request.get(`${apiUrl}/api/r/${slug}/identidad`);
    const antes = await listarSlugs(request);
    expect(antes).toContain(slug);
    expect((await identidad()).status()).toBe(200);

    await limpiarDatosPrueba({ patron: `${slug}%`, ejecutar: ejecutorReal, entorno: process.env });

    const despues = await listarSlugs(request);
    expect(despues).not.toContain(slug);
    expect((await identidad()).status()).toBe(404);
    conservadosAntes = sinPrefijoE2e(antes);
    conservadosDespues = sinPrefijoE2e(despues);
  });

  test('034/RF-03: la limpieza no toca los restaurantes que no empiezan por e2e-', () => {
    // Sin la prueba de RF-01 no hay listas: que no pase comparando undefined con undefined.
    expect(conservadosAntes).toBeDefined();
    expect(conservadosDespues).toBeDefined();
    expect(conservadosDespues).toEqual(conservadosAntes);
  });
});
