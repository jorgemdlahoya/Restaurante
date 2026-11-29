import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useId } from 'react';
import { Link, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import type { Identidad } from '../restaurante/api';
import { MarcoRestaurante } from '../restaurante/MarcoRestaurante';
import { RutaProtegida } from '../rutas/RutaProtegida';
import { useSesion } from '../sesion/ProveedorSesion';
import { AgregarGrupo, type DestinoGrupo } from './AgregarGrupo';
import {
  claveGrupos,
  claveGruposDePlatillo,
  desvincularDePlatillo,
  desvincularDeVariante,
  listarGrupos,
  obtenerGruposDePlatillo,
  vincularAPlatillo,
  vincularAVariante,
  type GrupoModificadores,
} from './apiModificadores';
import { obtenerPlatillo } from './apiPlatillos';
import { mensajeDeError } from './mensajeError';
import estilos from './ModificadoresPlatilloPagina.module.css';
import { textoRegla, tipoGrupo } from './reglaSeleccion';

export const AVISO_SECCION_SIN_GRUPOS = 'Sin grupos.';

/** `/r/{slug}/menu/platillos/{platilloId}/modificadores`: sólo para el administrador general (009/RF-22). */
export function ModificadoresPlatilloPagina() {
  const identidad = useOutletContext<Identidad>();
  const { platilloId = '' } = useParams();
  return (
    <RutaProtegida roles={['administrador_general']} slug={identidad.slug} redirigirSinRol={`/r/${identidad.slug}/inicio`}>
      <MarcoRestaurante identidad={identidad}>
        <ModificadoresDePlatillo slugRestaurante={identidad.slug} platilloId={platilloId} />
      </MarcoRestaurante>
    </RutaProtegida>
  );
}

function ModificadoresDePlatillo({ slugRestaurante, platilloId }: { slugRestaurante: string; platilloId: string }) {
  const { sesion } = useSesion();
  const token = sesion?.token ?? '';
  const consultas = useQueryClient();

  const platillo = useQuery({
    queryKey: ['platillo', slugRestaurante, platilloId],
    queryFn: () => obtenerPlatillo(token, slugRestaurante, platilloId),
  });
  const vinculados = useQuery({
    queryKey: claveGruposDePlatillo(slugRestaurante, platilloId),
    queryFn: () => obtenerGruposDePlatillo(token, slugRestaurante, platilloId),
    enabled: platillo.isSuccess,
  });
  const catalogo = useQuery({
    queryKey: claveGrupos(slugRestaurante),
    queryFn: () => listarGrupos(token, slugRestaurante),
    enabled: platillo.isSuccess,
  });

  function refrescar() {
    // El uso de cada grupo (`platillosQueLoUsan`) cambia al vincular o desvincular.
    consultas.invalidateQueries({ queryKey: claveGruposDePlatillo(slugRestaurante, platilloId) });
    consultas.invalidateQueries({ queryKey: claveGrupos(slugRestaurante) });
  }

  const vincular = useMutation({
    mutationFn: ({ destino, grupoId }: { destino: DestinoGrupo; grupoId: string }) =>
      destino.tipo === 'platillo'
        ? vincularAPlatillo(token, slugRestaurante, platilloId, grupoId)
        : vincularAVariante(token, slugRestaurante, destino.varianteId, grupoId),
    onSettled: refrescar,
  });

  const desvincular = useMutation({
    mutationFn: ({ destino, grupoId }: { destino: DestinoGrupo; grupoId: string }) =>
      destino.tipo === 'platillo'
        ? desvincularDePlatillo(token, slugRestaurante, platilloId, grupoId)
        : desvincularDeVariante(token, slugRestaurante, destino.varianteId, grupoId),
    onSettled: refrescar,
  });

  function alVincular(destino: DestinoGrupo, grupoId: string) {
    desvincular.reset(); // sólo se muestra el error de la última acción
    vincular.mutate({ destino, grupoId });
  }

  function alDesvincular(destino: DestinoGrupo, grupoId: string) {
    vincular.reset();
    desvincular.mutate({ destino, grupoId });
  }

  const enlaceCategorias = `/r/${slugRestaurante}/menu/categorias`;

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
  const errorAccion = vincular.error ?? desvincular.error;

  return (
    <>
      <Link
        className={estilos.enlace}
        to={`/r/${slugRestaurante}/menu/categorias/${encodeURIComponent(p.categoriaId)}/platillos`}
      >
        Platillos de {p.categoriaNombre}
      </Link>
      <h1 className={estilos.titulo}>Modificadores de {p.nombre}</h1>

      {(vinculados.isPending || catalogo.isPending) && <p>Cargando…</p>}
      {vinculados.isError && <p role="alert">{mensajeDeError(vinculados.error, 'No se pudieron cargar los grupos del platillo.')}</p>}
      {catalogo.isError && <p role="alert">{mensajeDeError(catalogo.error, 'No se pudo cargar la lista de grupos.')}</p>}
      {errorAccion && <p role="alert">{mensajeDeAccion(errorAccion)}</p>}

      {vinculados.data && catalogo.data && (
        <AgregarGrupo
          grupos={catalogo.data}
          gruposDePlatillo={vinculados.data}
          onVincular={alVincular}
          ocupado={vincular.isPending}
        />
      )}

      {vinculados.data && (
        <>
          <Seccion
            titulo="Todo el platillo"
            grupos={vinculados.data.platillo}
            onDesvincular={(grupoId) => alDesvincular({ tipo: 'platillo' }, grupoId)}
          />
          {vinculados.data.variantes.map((v) => (
            <Seccion
              key={v.varianteId}
              titulo={v.nombre}
              grupos={v.grupos}
              onDesvincular={(grupoId) => alDesvincular({ tipo: 'variante', varianteId: v.varianteId }, grupoId)}
            />
          ))}
        </>
      )}
    </>
  );
}

function Seccion({
  titulo,
  grupos,
  onDesvincular,
}: {
  titulo: string;
  grupos: GrupoModificadores[];
  onDesvincular(grupoId: string): void;
}) {
  const id = useId();
  return (
    <section className={estilos.seccion} aria-labelledby={id}>
      <h2 id={id} className={estilos.subtitulo}>
        {titulo}
      </h2>
      {grupos.length === 0 ? (
        <p>{AVISO_SECCION_SIN_GRUPOS}</p>
      ) : (
        <ul className={estilos.lista}>
          {grupos.map((g) => (
            <li key={g.id} className={estilos.grupo}>
              <span className={estilos.nombre}>{g.nombre}</span>
              <span>{textoRegla(g.minimo, g.maximo)}</span>
              <span>{tipoGrupo(g.minimo)}</span>
              {!g.activo && <span className={estilos.inactivo}>Inactivo</span>}
              <button type="button" className={estilos.secundario} onClick={() => onDesvincular(g.id)}>
                Desvincular
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

/** Un 409 (ya vinculado o redundante) muestra el detalle del servidor; un 403, que no hay permiso. */
function mensajeDeAccion(error: unknown): string {
  const alternativo =
    error instanceof ErrorApi && error.estado === 409
      ? (error.detalle ?? error.titulo)
      : 'No se pudo completar la acción. Inténtalo de nuevo.';
  return mensajeDeError(error, alternativo);
}
