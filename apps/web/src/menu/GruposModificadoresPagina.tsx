import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useOutletContext } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { DialogoConfirmacion } from '../componentes/DialogoConfirmacion';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import {
  cambiarEstadoGrupo,
  claveGrupos,
  eliminarGrupo,
  listarGrupos,
  type GrupoModificadores,
} from './apiModificadores';
import { FormularioGrupo } from './FormularioGrupo';
import estilos from './GruposModificadoresPagina.module.css';
import { mensajeDeError } from './mensajeError';
import { textoRegla, tipoGrupo } from './reglaSeleccion';

type Edicion = { modo: 'alta' } | { modo: 'editar'; grupo: GrupoModificadores } | null;

export const AVISO_SIN_GRUPOS = 'Todavía no hay grupos de modificadores.';

/** `/r/{slug}/menu/modificadores`: catálogo de grupos, sólo para el administrador general (009/RF-19). */
export function GruposModificadoresPagina() {
  const identidad = useOutletContext<Identidad>();
  return (
    <RutaProtegida roles={['administrador_general']} slug={identidad.slug} redirigirSinRol={`/r/${identidad.slug}/inicio`}>
      <MarcoRestaurante identidad={identidad}>
        <CatalogoGrupos slugRestaurante={identidad.slug} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function CatalogoGrupos({ slugRestaurante }: { slugRestaurante: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();
  const [edicion, setEdicion] = useState<Edicion>(null);
  const [porEliminar, setPorEliminar] = useState<GrupoModificadores | null>(null);

  const lista = useQuery({
    queryKey: claveGrupos(slugRestaurante),
    queryFn: () => listarGrupos(token, slugRestaurante),
  });

  function refrescar() {
    return consultas.invalidateQueries({ queryKey: claveGrupos(slugRestaurante) });
  }

  const cambiarEstado = useMutation({
    mutationFn: ({ id, activo }: { id: string; activo: boolean }) => cambiarEstadoGrupo(token, slugRestaurante, id, activo),
    onSettled: refrescar,
  });

  const eliminar = useMutation({
    mutationFn: (id: string) => eliminarGrupo(token, slugRestaurante, id),
    onSettled: refrescar,
  });

  function limpiarErrores() {
    cambiarEstado.reset();
    eliminar.reset();
  }

  function abrirFormulario(modo: Edicion) {
    limpiarErrores();
    setEdicion(modo);
  }

  function alGuardar() {
    limpiarErrores();
    setEdicion(null);
    refrescar();
  }

  function alternarEstado(g: GrupoModificadores) {
    eliminar.reset(); // sólo se muestra el error de la última acción
    cambiarEstado.mutate({ id: g.id, activo: !g.activo });
  }

  function confirmarEliminacion() {
    if (porEliminar) {
      cambiarEstado.reset();
      eliminar.mutate(porEliminar.id);
    }
    setPorEliminar(null);
  }

  const errorAccion = cambiarEstado.error ?? eliminar.error;
  const grupos = lista.data;

  return (
    <>
      <div className={estilos.cabecera}>
        <h1 className={estilos.titulo}>Grupos de modificadores</h1>
        <button type="button" className={estilos.principal} onClick={() => abrirFormulario({ modo: 'alta' })}>
          Nuevo grupo
        </button>
      </div>

      {edicion && (
        <FormularioGrupo
          key={edicion.modo === 'editar' ? edicion.grupo.id : 'alta'}
          slugRestaurante={slugRestaurante}
          token={token}
          grupo={edicion.modo === 'editar' ? edicion.grupo : undefined}
          onGuardado={alGuardar}
          onCancelar={() => setEdicion(null)}
        />
      )}

      {lista.isPending && <p>Cargando…</p>}
      {lista.isError && <p role="alert">{mensajeDeError(lista.error, 'No se pudo cargar la lista de grupos.')}</p>}
      {errorAccion && <p role="alert">{mensajeDeAccion(errorAccion)}</p>}
      {grupos && grupos.length === 0 && <p>{AVISO_SIN_GRUPOS}</p>}

      {grupos && grupos.length > 0 && (
        <div className={estilos.tablaContenedor}>
          <table className={estilos.tabla}>
            <thead>
              <tr>
                <th scope="col">Nombre</th>
                <th scope="col">Regla</th>
                <th scope="col">Tipo</th>
                <th scope="col">Platillos</th>
                <th scope="col">Opciones</th>
                <th scope="col">Estado</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {grupos.map((g) => (
                <tr key={g.id}>
                  <td>{g.nombre}</td>
                  <td>{textoRegla(g.minimo, g.maximo)}</td>
                  <td>{tipoGrupo(g.minimo)}</td>
                  <td>{g.platillosQueLoUsan}</td>
                  <td>
                    {g.opcionesActivas}
                    {!g.completo && <span className={estilos.incompleto}>Incompleto</span>}
                  </td>
                  <td>
                    <span className={g.activo ? estilos.activo : estilos.inactivo}>{g.activo ? 'Activo' : 'Inactivo'}</span>
                  </td>
                  <td className={estilos.acciones}>
                    <Link
                      className={estilos.secundario}
                      to={`/r/${slugRestaurante}/menu/modificadores/${encodeURIComponent(g.id)}/opciones`}
                    >
                      Opciones
                    </Link>
                    <button type="button" className={estilos.secundario} onClick={() => abrirFormulario({ modo: 'editar', grupo: g })}>
                      Editar
                    </button>
                    <button type="button" className={estilos.secundario} onClick={() => alternarEstado(g)}>
                      {g.activo ? 'Desactivar' : 'Activar'}
                    </button>
                    <button type="button" className={estilos.peligro} onClick={() => setPorEliminar(g)}>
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
          mensaje="No se podrá recuperar. Si sólo quieres ocultarlo, desactívalo."
          confirmar="Eliminar"
          onConfirmar={confirmarEliminacion}
          onCancelar={() => setPorEliminar(null)}
        />
      )}
    </>
  );
}

/** Un 409 (grupo en uso) muestra el detalle del servidor; un 403, que no hay permiso. */
function mensajeDeAccion(error: unknown): string {
  const alternativo =
    error instanceof ErrorApi && error.estado === 409
      ? (error.detalle ?? error.titulo)
      : 'No se pudo completar la acción. Inténtalo de nuevo.';
  return mensajeDeError(error, alternativo);
}
