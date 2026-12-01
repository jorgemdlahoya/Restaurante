import { useId, type ReactNode } from 'react';
import { formatearPrecio } from '../menu/precio';
import type { MenuPublico, PlatilloPublico } from './apiMenu';
import estilos from './MenuSucursal.module.css';

export const AVISO_MENU_VACIO = 'Por ahora no hay platillos disponibles en esta sucursal.';
export const AVISO_PRONTO_ELEGIR = 'Pronto podrás elegirlo en línea';

type Props = {
  menu: MenuPublico;
  /** Hueco para el control de cantidad de un platillo simple (T-06). */
  controles?: (platillo: Extract<PlatilloPublico, { tipo: 'simple' }>) => ReactNode;
  /** Acción de un platillo configurable ("Elegir", 013/RF-04); sin ella se muestra el aviso de la 012. */
  accionConfigurable?: (platillo: Extract<PlatilloPublico, { tipo: 'configurable' }>) => ReactNode;
};

/** Menú público de una sucursal: una sección por categoría y una tarjeta por platillo (012/RF-06, RF-07, RF-08). */
export function MenuSucursal({ menu, controles, accionConfigurable }: Props) {
  if (menu.categorias.length === 0) {
    return <p className={estilos.vacio}>{AVISO_MENU_VACIO}</p>;
  }
  return (
    <div className={estilos.menu}>
      {menu.categorias.map((categoria) => (
        <section key={categoria.id} className={estilos.categoria}>
          <h2 className={estilos.nombreCategoria}>{categoria.nombre}</h2>
          <div className={estilos.platillos}>
            {categoria.platillos.map((platillo) => (
              <TarjetaPlatillo
                key={platillo.id}
                platillo={platillo}
                controles={controles}
                accionConfigurable={accionConfigurable}
              />
            ))}
          </div>
        </section>
      ))}
    </div>
  );
}

function TarjetaPlatillo({
  platillo,
  controles,
  accionConfigurable,
}: {
  platillo: PlatilloPublico;
  controles: Props['controles'];
  accionConfigurable: Props['accionConfigurable'];
}) {
  const idTitulo = useId();
  return (
    <article className={estilos.tarjeta} aria-labelledby={idTitulo}>
      <h3 id={idTitulo} className={estilos.nombre}>
        {platillo.nombre}
      </h3>
      {platillo.descripcion && <p className={estilos.descripcion}>{platillo.descripcion}</p>}
      {platillo.tipo === 'simple' ? (
        <div className={estilos.pie}>
          <p className={estilos.precio}>{formatearPrecio(platillo.precio)}</p>
          {controles?.(platillo)}
        </div>
      ) : (
        <div className={estilos.pie}>
          <p className={estilos.precio}>Desde {formatearPrecio(platillo.precioDesde)}</p>
          {accionConfigurable ? accionConfigurable(platillo) : <p className={estilos.pronto}>{AVISO_PRONTO_ELEGIR}</p>}
        </div>
      )}
    </article>
  );
}
