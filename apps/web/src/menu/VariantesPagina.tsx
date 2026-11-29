import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { DialogoConfirmacion } from '../componentes/DialogoConfirmacion';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { obtenerPlatillo } from './apiPlatillos';
import {
  cambiarEstadoVariante,
  claveVariantes,
  eliminarVariante,
  listarVariantes,
  type Variante,
} from './apiVariantes';
import { FormularioVariante } from './FormularioVariante';
import { mensajeDeError } from './mensajeError';
import { formatearPrecio } from './precio';
import estilos from './VariantesPagina.module.css';

type Edicion = { modo: 'alta' } | { modo: 'editar'; variante: Variante } | null;

export const AVISO_SIN_VARIANTES_ACTIVAS = 'Este platillo no tiene variantes activas: no se muestra a los clientes.';

/** `/r/{slug}/menu/platillos/{platilloId}/variantes`: sólo para el administrador general. */
export function VariantesPagina() {
  const identidad = useOutletContext<Identidad>();
  const { platilloId = '' } = useParams();
  return (
    <RutaProtegida roles={['administrador_general']} slug={identidad.slug} redirigirSinRol={`/r/${identidad.slug}/inicio`}>
      <MarcoRestaurante identidad={identidad}>
        <ListaVariantes slugRestaurante={identidad.slug} platilloId={platilloId} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function ListaVariantes({ slugRestaurante, platilloId }: { slugRestaurante: string; platilloId: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const [edicion, setEdicion] = useState<Edicion>(null);
  const [porEliminar, setPorEliminar] = useState<Variante | null>(null);
  const enlaceCategorias = `/r/${slugRestaurante}/menu/categorias`;

  const platillo = useQuery({
    queryKey: ['platillo', slugRestaurante, platilloId],
    queryFn: () => obtenerPlatillo(token, slugRestaurante, platilloId),
  });
  const lista = useQuery({
    queryKey: claveVariantes(slugRestaurante, platilloId),
    queryFn: () => listarVariantes(token, slugRestaurante, platilloId),
    enabled: platillo.isSuccess,
  });

  function refrescar() {
    return consultas.invalidateQueries({ queryKey: claveVariantes(slugRestaurante, platilloId) });
  }

  function abrirFormulario(modo: Edicion) {
    cambiarEstado.reset();
    eliminar.reset();
    setEdicion(modo);
  }

  function alGuardar() {
    cambiarEstado.reset();
    eliminar.reset();
    setEdicion(null);
    refrescar();
  }

  const cambiarEstado = useMutation({
    mutationFn: ({ id, activa }: { id: string; activa: boolean }) =>
      cambiarEstadoVariante(token, slugRestaurante, id, activa),
    onSettled: refrescar,
  });

  const eliminar = useMutation({
    mutationFn: (id: string) => eliminarVariante(token, slugRestaurante, id),
    onSettled: refrescar,
  });

  function alternarEstado(v: Variante) {
    eliminar.reset(); // sólo se muestra el error de la última acción
    cambiarEstado.mutate({ id: v.id, activa: !v.activa });
  }

  function confirmarEliminacion() {
    if (porEliminar) {
      cambiarEstado.reset();
      eliminar.mutate(porEliminar.id);
    }
    setPorEliminar(null);
  }

  const errorAccion = cambiarEstado.error ?? eliminar.error;

  if (platillo.isPending) return <p>Cargando…</p>;
  if (platillo.isError) {
    const noEncontrado = platillo.error instanceof ErrorApi && platillo.error.estado === 404;
    return (
      <>
        <p role="alert">
          {noEncontrado ? 'Platillo no encontrado' : mensajeDeError(platillo.error, 'No se pudo cargar el platillo.')}
        </p>
        <Link className={estilos.enlace} to={enlaceCategorias}>
          Categorías
        </Link>
      </>
    );
  }

  const p = platillo.data;
  const variantes = lista.data;
  const sinActivas = variantes !== undefined && !variantes.some((v) => v.activa);

  return (
    <>
      <Link
        className={estilos.enlace}
        to={`/r/${slugRestaurante}/menu/categorias/${encodeURIComponent(p.categoriaId)}/platillos`}
      >
        Platillos de {p.categoriaNombre}
      </Link>
      <div className={estilos.cabecera}>
        <h1 className={estilos.titulo}>Variantes de {p.nombre}</h1>
        <button type="button" className={estilos.principal} onClick={() => abrirFormulario({ modo: 'alta' })}>
          Nueva variante
        </button>
      </div>
      {sinActivas && (
        <p role="status" className={estilos.aviso}>
          {AVISO_SIN_VARIANTES_ACTIVAS}
        </p>
      )}

      {edicion && (
        <FormularioVariante
          key={edicion.modo === 'editar' ? edicion.variante.id : 'alta'}
          slugRestaurante={slugRestaurante}
          token={token}
          platilloId={platilloId}
          variante={edicion.modo === 'editar' ? edicion.variante : undefined}
          onGuardada={alGuardar}
          onCancelar={() => setEdicion(null)}
        />
      )}

      {lista.isPending && <p>Cargando…</p>}
      {lista.isError && <p role="alert">{mensajeDeError(lista.error, 'No se pudo cargar la lista de variantes.')}</p>}
      {errorAccion && <p role="alert">{mensajeDeAccion(errorAccion)}</p>}

      {variantes && (
        <div className={estilos.tablaContenedor}>
          <table className={estilos.tabla}>
            <thead>
              <tr>
                <th scope="col">Nombre</th>
                <th scope="col">Precio</th>
                <th scope="col">SKU</th>
                <th scope="col">Estado</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {variantes.map((v) => (
                <tr key={v.id}>
                  <td>{v.nombre}</td>
                  <td>{formatearPrecio(v.precio)}</td>
                  <td>{v.sku ?? ''}</td>
                  <td>
                    <span className={v.activa ? estilos.activa : estilos.inactiva}>{v.activa ? 'Activa' : 'Inactiva'}</span>
                  </td>
                  <td className={estilos.acciones}>
                    <button type="button" className={estilos.secundario} onClick={() => abrirFormulario({ modo: 'editar', variante: v })}>
                      Editar
                    </button>
                    <button type="button" className={estilos.secundario} onClick={() => alternarEstado(v)}>
                      {v.activa ? 'Desactivar' : 'Activar'}
                    </button>
                    <button type="button" className={estilos.peligro} onClick={() => setPorEliminar(v)}>
                      Eliminar
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {porEliminar && (
        <DialogoConfirmacion
          titulo={`¿Eliminar ${porEliminar.nombre}?`}
          mensaje="No se podrá recuperar. Si sólo quieres ocultarla, desactívala."
          confirmar="Eliminar"
          onConfirmar={confirmarEliminacion}
          onCancelar={() => setPorEliminar(null)}
        />
      )}
    </>
  );
}

/** Un 409 (la única variante) muestra el detalle del servidor; un 403, que no hay permiso. */
function mensajeDeAccion(error: unknown): string {
  const alternativo =
    error instanceof ErrorApi && error.estado === 409
      ? (error.detalle ?? error.titulo)
      : 'No se pudo completar la acción. Inténtalo de nuevo.';
  return mensajeDeError(error, alternativo);
}
