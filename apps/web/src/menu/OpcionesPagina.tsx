import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { DialogoConfirmacion } from '../componentes/DialogoConfirmacion';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { claveGrupos, listarGrupos } from './apiModificadores';
import { cambiarEstadoOpcion, claveOpciones, eliminarOpcion, listarOpciones, type Opcion } from './apiOpciones';
import { avisoIncompleto, formatearCostoExtra } from './avisoGrupo';
import { FormularioOpcion } from './FormularioOpcion';
import { mensajeDeError } from './mensajeError';
import estilos from './OpcionesPagina.module.css';
import { textoRegla } from './reglaSeleccion';

type Edicion = { modo: 'alta' } | { modo: 'editar'; opcion: Opcion } | null;

/** El alta propone el orden siguiente al último (1 si no hay opciones). */
function siguienteOrden(opciones: Opcion[] | undefined): number {
  return opciones && opciones.length > 0 ? Math.max(...opciones.map((o) => o.orden)) + 1 : 1;
}

export const GRUPO_NO_ENCONTRADO = 'Grupo no encontrado';
export const AVISO_SIN_OPCIONES = 'Este grupo todavía no tiene opciones.';

/** `/r/{slug}/menu/modificadores/{grupoId}/opciones`: opciones de un grupo, sólo para el administrador general (011/RF-15). */
export function OpcionesPagina() {
  const identidad = useOutletContext<Identidad>();
  const { grupoId = '' } = useParams();
  return (
    <RutaProtegida roles={['administrador_general']} slug={identidad.slug} redirigirSinRol={`/r/${identidad.slug}/inicio`}>
      <MarcoRestaurante identidad={identidad}>
        <OpcionesDeGrupo slugRestaurante={identidad.slug} grupoId={grupoId} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function OpcionesDeGrupo({ slugRestaurante, grupoId }: { slugRestaurante: string; grupoId: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const [porEliminar, setPorEliminar] = useState<Opcion | null>(null);
  const [edicion, setEdicion] = useState<Edicion>(null);
  const enlaceGrupos = `/r/${slugRestaurante}/menu/modificadores`;

  // El grupo sale del catálogo (009): así el aviso usa el mismo `opcionesActivas` y `completo` que la lista.
  const grupos = useQuery({
    queryKey: claveGrupos(slugRestaurante),
    queryFn: () => listarGrupos(token, slugRestaurante),
  });
  const opciones = useQuery({
    queryKey: claveOpciones(slugRestaurante, grupoId),
    queryFn: () => listarOpciones(token, slugRestaurante, grupoId),
  });

  // 011/RF-17: tras cada cambio se recalculan la tabla, el aviso y el catálogo.
  function refrescar() {
    return Promise.all([
      consultas.invalidateQueries({ queryKey: claveOpciones(slugRestaurante, grupoId) }),
      consultas.invalidateQueries({ queryKey: claveGrupos(slugRestaurante) }),
    ]);
  }

  const cambiarEstado = useMutation({
    mutationFn: ({ id, activa }: { id: string; activa: boolean }) => cambiarEstadoOpcion(token, slugRestaurante, id, activa),
    onSettled: refrescar,
  });
  const eliminar = useMutation({
    mutationFn: (id: string) => eliminarOpcion(token, slugRestaurante, id),
    onSettled: refrescar,
  });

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

  function alternarEstado(o: Opcion) {
    eliminar.reset(); // sólo se muestra el error de la última acción
    cambiarEstado.mutate({ id: o.id, activa: !o.activa });
  }

  function confirmarEliminacion() {
    if (porEliminar) {
      cambiarEstado.reset();
      eliminar.mutate(porEliminar.id);
    }
    setPorEliminar(null);
  }

  const grupo = grupos.data?.find((g) => g.id === grupoId);
  const opcionesNoEncontradas = opciones.error instanceof ErrorApi && opciones.error.estado === 404;
  if ((grupos.data && !grupo) || opcionesNoEncontradas) {
    return (
      <>
        <p role="alert">{GRUPO_NO_ENCONTRADO}</p>
        <Link className={estilos.enlace} to={enlaceGrupos}>
          Grupos de modificadores
        </Link>
      </>
    );
  }

  const errorAccion = cambiarEstado.error ?? eliminar.error;
  const ocupado = cambiarEstado.isPending || eliminar.isPending;

  return (
    <>
      <Link className={estilos.enlace} to={enlaceGrupos}>
        Grupos de modificadores
      </Link>

      {grupos.isPending && <p>Cargando…</p>}
      {grupos.isError && <p role="alert">{mensajeDeError(grupos.error, 'No se pudo cargar el grupo.')}</p>}

      {grupo && (
        <>
          <div className={estilos.cabecera}>
            <h1 className={estilos.titulo}>
              Opciones de {grupo.nombre} <span className={estilos.regla}>{textoRegla(grupo.minimo, grupo.maximo)}</span>
            </h1>
            <button type="button" className={estilos.principal} onClick={() => abrirFormulario({ modo: 'alta' })}>
              Nueva opción
            </button>
          </div>
          {!grupo.completo && (
            <p role="status" className={estilos.aviso}>
              {avisoIncompleto(grupo.minimo, grupo.opcionesActivas)}
            </p>
          )}
        </>
      )}

      {edicion && (
        <FormularioOpcion
          key={edicion.modo === 'editar' ? edicion.opcion.id : 'alta'}
          slugRestaurante={slugRestaurante}
          token={token}
          grupoId={grupoId}
          opcion={edicion.modo === 'editar' ? edicion.opcion : undefined}
          ordenSugerido={siguienteOrden(opciones.data)}
          onGuardada={alGuardar}
          onCancelar={() => setEdicion(null)}
        />
      )}

      {opciones.isPending && <p>Cargando…</p>}
      {opciones.isError && <p role="alert">{mensajeDeError(opciones.error, 'No se pudo cargar la lista de opciones.')}</p>}
      {errorAccion && <p role="alert">{mensajeDeError(errorAccion, 'No se pudo completar la acción. Inténtalo de nuevo.')}</p>}
      {opciones.data && opciones.data.length === 0 && <p>{AVISO_SIN_OPCIONES}</p>}

      {opciones.data && opciones.data.length > 0 && (
        <div className={estilos.tablaContenedor}>
          <table className={estilos.tabla}>
            <thead>
              <tr>
                <th scope="col">Orden</th>
                <th scope="col">Nombre</th>
                <th scope="col">Costo extra</th>
                <th scope="col">Estado</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {opciones.data.map((o) => (
                <tr key={o.id}>
                  <td>{o.orden}</td>
                  <td>{o.nombre}</td>
                  <td>{formatearCostoExtra(o.precioExtra)}</td>
                  <td>
                    <span className={o.activa ? estilos.activo : estilos.inactivo}>{o.activa ? 'Activa' : 'Inactiva'}</span>
                  </td>
                  <td className={estilos.acciones}>
                    <button
                      type="button"
                      className={estilos.secundario}
                      onClick={() => abrirFormulario({ modo: 'editar', opcion: o })}
                    >
                      Editar
                    </button>
                    <button type="button" className={estilos.secundario} disabled={ocupado} onClick={() => alternarEstado(o)}>
                      {o.activa ? 'Desactivar' : 'Activar'}
                    </button>
                    <button type="button" className={estilos.peligro} disabled={ocupado} onClick={() => setPorEliminar(o)}>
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
