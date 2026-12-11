import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useId, useState } from 'react';
import { useOutletContext } from 'react-router';
import type { Rol } from '../api/auth';
import { ErrorApi } from '../api/cliente';
import { mensajeDeError } from '../menu/mensajeError';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { claveMiSesion, obtenerMiSesion, type SucursalDeSesion } from '../sesion/miSesion';
import { useSesion } from '../sesion/ProveedorSesion';
import { listarSucursales } from '../sucursales/api';
import {
  claveImpresoras,
  crearImpresora,
  darDeBajaImpresora,
  editarImpresora,
  listarImpresoras,
  regenerarCodigo,
  textoEstaciones,
  type DatosImpresora,
  type Impresora,
  type ImpresoraConCodigo,
} from './api';
import { DialogoCodigo, DialogoConfirmacion } from './DialogoCodigo';
import { FormularioImpresora } from './FormularioImpresora';
import estilos from './ImpresorasPagina.module.css';

/** 021/RF-08, RF-09: sólo los administradores gestionan las impresoras. */
export const ROLES_IMPRESORAS: Rol[] = ['administrador_general', 'administrador_sucursal'];
export { AVISO_CODIGO } from './DialogoCodigo';

export const textoRegenerar = (nombre: string) =>
  `¿Regenerar el código de ${nombre}? El teléfono dejará de imprimir hasta que captures el nuevo.`;
export const textoBaja = (nombre: string) => `¿Dar de baja ${nombre}? El teléfono dejará de imprimir.`;

/** `/r/{slug}/impresoras`: los teléfonos de impresión de cada sucursal (021/RF-09). */
export function ImpresorasPagina() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={ROLES_IMPRESORAS} slug={identidad.slug}>
      <MarcoRestaurante identidad={identidad} sinSelectorSucursal>
        <Impresoras slugRestaurante={identidad.slug} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

type Edicion = { tipo: 'alta' } | { tipo: 'editar'; impresora: Impresora };
type Confirmacion = { tipo: 'regenerar' | 'baja'; impresora: Impresora };
type CodigoMostrado = { nombre: string; codigo: string };

function Impresoras({ slugRestaurante }: { slugRestaurante: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const esGeneral = sesion?.rol === 'administrador_general';
  const idSelector = useId();
  const [elegida, setElegida] = useState<string | null>(null);
  const [edicion, setEdicion] = useState<Edicion | null>(null);
  const [confirmacion, setConfirmacion] = useState<Confirmacion | null>(null);
  const [codigo, setCodigo] = useState<CodigoMostrado | null>(null);

  // Como en Agotados: el general ve todas las sucursales activas; el administrador de sucursal, las suyas.
  const todas = useQuery({
    queryKey: ['sucursales', slugRestaurante],
    queryFn: () => listarSucursales(token, slugRestaurante),
    enabled: esGeneral,
  });
  const miSesion = useQuery({
    queryKey: claveMiSesion(slugRestaurante),
    queryFn: () => obtenerMiSesion(token, slugRestaurante),
    enabled: !esGeneral,
  });
  const sucursales: SucursalDeSesion[] | undefined = esGeneral
    ? todas.data?.filter((s) => s.activa).map((s) => ({ slug: s.slug, nombre: s.nombre }))
    : miSesion.data?.sucursales;
  const sucursal =
    sucursales?.find((s) => s.slug === elegida) ??
    sucursales?.find((s) => s.slug === sesion?.sucursalActiva) ??
    sucursales?.[0];
  const slugSucursal = sucursal?.slug ?? '';

  const impresoras = useQuery({
    queryKey: claveImpresoras(slugRestaurante, slugSucursal),
    queryFn: () => listarImpresoras(token, slugRestaurante, slugSucursal),
    enabled: sucursal !== undefined,
  });

  const consultas = useQueryClient();
  const recargar = (slug: string) => consultas.invalidateQueries({ queryKey: claveImpresoras(slugRestaurante, slug) });

  const guardar = useMutation({
    mutationFn: ({ slug, datos, id }: { slug: string; datos: DatosImpresora; id?: string }): Promise<
      Impresora | ImpresoraConCodigo
    > =>
      id ? editarImpresora(token, slugRestaurante, slug, id, datos) : crearImpresora(token, slugRestaurante, slug, datos),
    onSuccess: (r, variables) => {
      setEdicion(null);
      if ('codigoVinculacion' in r) setCodigo({ nombre: r.nombre, codigo: r.codigoVinculacion });
      return recargar(variables.slug);
    },
  });

  const confirmar = useMutation({
    mutationFn: async ({ slug, tipo, impresora }: Confirmacion & { slug: string }): Promise<ImpresoraConCodigo | null> => {
      if (tipo === 'regenerar') return regenerarCodigo(token, slugRestaurante, slug, impresora.id);
      await darDeBajaImpresora(token, slugRestaurante, slug, impresora.id);
      return null;
    },
    onSuccess: (r, variables) => {
      setConfirmacion(null);
      if (r) setCodigo({ nombre: r.nombre, codigo: r.codigoVinculacion });
      return recargar(variables.slug);
    },
    onError: () => setConfirmacion(null),
  });

  function abrir(nueva: Edicion) {
    guardar.reset();
    confirmar.reset();
    setEdicion(nueva);
  }

  const errorSucursales = todas.error ?? miSesion.error;

  return (
    <>
      <h1 className={estilos.titulo}>Impresoras</h1>
      {sucursales && sucursales.length > 1 && (
        <div className={estilos.selector}>
          <label htmlFor={idSelector}>Sucursal</label>
          <select
            id={idSelector}
            value={sucursal?.slug}
            onChange={(e) => {
              setEdicion(null);
              confirmar.reset();
              setElegida(e.target.value);
            }}
          >
            {sucursales.map((s) => (
              <option key={s.slug} value={s.slug}>
                {s.nombre}
              </option>
            ))}
          </select>
        </div>
      )}
      {sucursales && sucursales.length === 1 && <p className={estilos.selector}>Sucursal: {sucursales[0].nombre}</p>}

      {errorSucursales && <p role="alert">{mensajeDeError(errorSucursales, 'No se pudieron cargar las sucursales.')}</p>}
      {sucursales && sucursales.length === 0 && <p>No tienes sucursales activas.</p>}

      {sucursal && (
        <>
          {edicion ? (
            <FormularioImpresora
              key={edicion.tipo === 'editar' ? edicion.impresora.id : 'alta'}
              inicial={
                edicion.tipo === 'editar'
                  ? {
                      nombre: edicion.impresora.nombre,
                      ancho: edicion.impresora.ancho,
                      estaciones: edicion.impresora.estaciones,
                    }
                  : undefined
              }
              guardando={guardar.isPending}
              error={guardar.error}
              onGuardar={(datos) =>
                guardar.mutate({
                  slug: slugSucursal,
                  datos,
                  id: edicion.tipo === 'editar' ? edicion.impresora.id : undefined,
                })
              }
              onCancelar={() => setEdicion(null)}
            />
          ) : (
            <button type="button" className={estilos.primario} onClick={() => abrir({ tipo: 'alta' })}>
              Agregar impresora
            </button>
          )}

          {confirmar.isError && (
            <p role="alert">{mensajeDeError(confirmar.error, 'No se pudo completar la acción. Inténtalo de nuevo.')}</p>
          )}
          {impresoras.isPending && <p>Cargando…</p>}
          {impresoras.isError && (
            <p role="alert">
              {impresoras.error instanceof ErrorApi && impresoras.error.estado === 404
                ? 'Sucursal no disponible'
                : mensajeDeError(impresoras.error, 'No se pudieron cargar las impresoras.')}
            </p>
          )}
          {impresoras.data && impresoras.data.length === 0 && (
            <p>Esta sucursal no tiene impresoras. Agrega el teléfono que imprimirá los tickets.</p>
          )}
          {impresoras.data && impresoras.data.length > 0 && (
            <ul className={estilos.lista}>
              {impresoras.data.map((i) => (
                <li key={i.id} aria-label={i.nombre} className={estilos.fila}>
                  <div className={estilos.datos}>
                    <span className={estilos.nombre}>{i.nombre}</span>
                    <span>
                      {i.ancho} mm · {textoEstaciones(i.estaciones)}
                    </span>
                  </div>
                  <div className={estilos.acciones}>
                    <button type="button" className={estilos.secundario} onClick={() => abrir({ tipo: 'editar', impresora: i })}>
                      Editar
                    </button>
                    <button
                      type="button"
                      className={estilos.secundario}
                      onClick={() => setConfirmacion({ tipo: 'regenerar', impresora: i })}
                    >
                      Regenerar código
                    </button>
                    <button
                      type="button"
                      className={estilos.peligro}
                      onClick={() => setConfirmacion({ tipo: 'baja', impresora: i })}
                    >
                      Dar de baja
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </>
      )}

      {confirmacion && (
        <DialogoConfirmacion
          texto={
            confirmacion.tipo === 'regenerar'
              ? textoRegenerar(confirmacion.impresora.nombre)
              : textoBaja(confirmacion.impresora.nombre)
          }
          accion={confirmacion.tipo === 'regenerar' ? 'Regenerar' : 'Dar de baja'}
          ocupado={confirmar.isPending}
          onConfirmar={() => confirmar.mutate({ ...confirmacion, slug: slugSucursal })}
          onCancelar={() => setConfirmacion(null)}
        />
      )}
      {codigo && (
        <DialogoCodigo
          nombre={codigo.nombre}
          codigo={codigo.codigo}
          onCerrar={() => {
            // El código no debe quedar en la caché de mutaciones tras cerrar el diálogo.
            setCodigo(null);
            guardar.reset();
            confirmar.reset();
          }}
        />
      )}
    </>
  );
}
