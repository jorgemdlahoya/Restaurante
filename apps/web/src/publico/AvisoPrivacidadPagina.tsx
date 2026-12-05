import { useQuery } from '@tanstack/react-query';
import { useOutletContext } from 'react-router';
import { ErrorApi } from '../api/cliente';
import type { Identidad } from '../restaurante/api';
import { claveAviso, fechaLarga, obtenerAviso, type AvisoPrivacidad } from './apiAviso';
import estilos from './AvisoPrivacidadPagina.module.css';
import { EncabezadoPublico } from './EncabezadoPublico';

export const AVISO_NO_DISPONIBLE = 'Aviso de privacidad no disponible';
export const ERROR_AVISO = 'No se pudo cargar el aviso de privacidad. Inténtalo de nuevo.';

/** `/r/{slug}/aviso-de-privacidad`: aviso de privacidad vigente del restaurante (014/RF-08, RF-09). */
export function AvisoPrivacidadPagina() {
  const identidad = useOutletContext<Identidad>();
  const consulta = useQuery({
    queryKey: claveAviso(identidad.slug),
    queryFn: () => obtenerAviso(identidad.slug),
    // Un 404 (no hay aviso) no se reintenta; un fallo del servidor, una vez.
    retry: (fallos, error) => !(error instanceof ErrorApi && error.estado < 500) && fallos < 1,
  });
  const noDisponible = consulta.error instanceof ErrorApi && consulta.error.estado === 404;

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      <main className={estilos.contenido}>
        {consulta.isPending && <p>Cargando…</p>}
        {consulta.isError && (
          <p role="alert" className={estilos.aviso}>
            {noDisponible ? AVISO_NO_DISPONIBLE : ERROR_AVISO}
          </p>
        )}
        {consulta.data && <Aviso aviso={consulta.data} />}
      </main>
    </div>
  );
}

export function Aviso({ aviso }: { aviso: AvisoPrivacidad }) {
  const r = aviso.responsable;
  return (
    <article className={estilos.documento}>
      <h1 className={estilos.titulo}>{aviso.titulo}</h1>
      <p className={estilos.fecha}>Última actualización: {fechaLarga(aviso.fechaActualizacion)}</p>

      <section className={estilos.responsable} aria-label="Responsable de los datos">
        <p className={estilos.razonSocial}>{r.razonSocial}</p>
        {r.nombreComercial && <p>{r.nombreComercial}</p>}
        <p>{r.domicilio}</p>
        <p>
          <a href={`mailto:${r.correoContacto}`}>{r.correoContacto}</a>
        </p>
        {r.telefonoContacto && <p>{r.telefonoContacto}</p>}
      </section>

      {aviso.secciones.map((s, n) => (
        <section key={`${n}-${s.titulo}`}className={estilos.seccion}>
          <h2 className={estilos.subtitulo}>{s.titulo}</h2>
          {s.parrafos.map((p, i) => (
            <p key={i}>{p}</p>
          ))}
        </section>
      ))}
    </article>
  );
}
