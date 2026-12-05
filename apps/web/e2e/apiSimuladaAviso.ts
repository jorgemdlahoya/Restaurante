import type { Page } from '@playwright/test';

// Ayudas de la suite simulada para el aviso de privacidad (feature 014).

export type AvisoSimulado = {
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

/**
 * Simula `GET /api/r/{slug}/aviso-privacidad` con el aviso dado o con un error (`{ estado: 404 | 500 }`).
 * Registra la cabecera `authorization` de cada petición para comprobar que va sin token.
 */
export async function simularAviso(page: Page, slugRestaurante: string, respuesta: AvisoSimulado | { estado: number }) {
  const peticiones: { autorizacion: string | undefined }[] = [];
  await page.route(new RegExp(`/api/r/${slugRestaurante}/aviso-privacidad$`), (route) => {
    peticiones.push({ autorizacion: route.request().headers()['authorization'] });
    if ('estado' in respuesta) {
      const status = respuesta.estado;
      return route.fulfill({
        status,
        contentType: 'application/problem+json',
        body: JSON.stringify({
          status,
          title: status === 404 ? 'No encontrado' : 'Error',
          detail: status === 404 ? 'Aviso de privacidad no disponible' : 'Error interno',
        }),
      });
    }
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(respuesta) });
  });
  return { peticiones };
}

export function aviso(parcial: Partial<AvisoSimulado> = {}): AvisoSimulado {
  return {
    version: '1.0',
    fechaActualizacion: '2026-11-10',
    titulo: 'Aviso de Privacidad',
    responsable: {
      razonSocial: 'La Esquina S.A. de C.V.',
      nombreComercial: 'La Esquina',
      domicilio: 'Av. Juárez 1, Centro',
      correoContacto: 'privacidad@laesquina.test',
      telefonoContacto: '+52 55 1234 5678',
    },
    secciones: [
      { titulo: 'Datos personales que recabamos', parrafos: ['Nombre y número de WhatsApp.'] },
      {
        titulo: 'Finalidades del tratamiento',
        parrafos: ['Identificar y gestionar su pedido.', 'Avisarle cuando su orden esté lista.'],
      },
    ],
    textoConsentimiento: 'Acepto el Aviso de Privacidad y autorizo recibir por WhatsApp mensajes relacionados con mi pedido.',
    textoBienvenidaWhatsApp: 'Consulta nuestro Aviso de Privacidad en {url}',
    ...parcial,
  };
}
