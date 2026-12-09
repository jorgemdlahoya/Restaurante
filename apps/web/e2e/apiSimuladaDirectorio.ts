import type { Page } from '@playwright/test';

// Ayudas de la suite simulada para el directorio público de sucursales (feature 008).

export type SucursalDirectorioSimulada = {
  nombre: string;
  slug: string;
  direccion: string;
  whatsApp: string;
  abierta: boolean;
  estado: string;
  /** 015/RF-17: abierta o dentro de los 30 minutos posteriores al cierre. Por defecto, igual a `abierta`. */
  aceptaPedidos: boolean;
};

/**
 * Simula `GET /api/r/{slug}/directorio` con la lista dada (ya ordenada como la devolvería el
 * servidor). Registra cada petición con su cabecera `authorization` para comprobar que va sin token.
 */
export async function simularDirectorio(page: Page, slugRestaurante: string, sucursales: SucursalDirectorioSimulada[]) {
  const peticiones: { autorizacion: string | undefined }[] = [];
  await page.route(new RegExp(`/api/r/${slugRestaurante}/directorio$`), (route) => {
    peticiones.push({ autorizacion: route.request().headers()['authorization'] });
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(sucursales) });
  });
  return { peticiones };
}

export function sucursalDirectorio(
  parcial: Partial<SucursalDirectorioSimulada> & Pick<SucursalDirectorioSimulada, 'nombre' | 'slug'>,
): SucursalDirectorioSimulada {
  return {
    direccion: 'Av. Juárez 1',
    whatsApp: '+525512345678',
    abierta: true,
    estado: 'Abierto',
    ...parcial,
    aceptaPedidos: parcial.aceptaPedidos ?? parcial.abierta ?? true,
  };
}
