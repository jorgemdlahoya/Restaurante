import { formatearPrecio } from '../menu/precio';
import estilos from './BarraTotal.module.css';
import { textoArticulos } from './carrito';

type Props = {
  totalCentavos: number;
  articulos: number;
  puedeContinuar: boolean;
  onContinuar(): void;
};

/** Barra fija al pie con el total, los artículos y "Continuar" (012/RF-12, RF-13). */
export function BarraTotal({ totalCentavos, articulos, puedeContinuar, onContinuar }: Props) {
  return (
    <div className={estilos.barra}>
      <div className={estilos.resumen}>
        <span className={estilos.etiqueta}>Total a pagar</span>
        <strong className={estilos.total}>{formatearPrecio(totalCentavos / 100)}</strong>
        <span className={estilos.articulos}>{textoArticulos(articulos)}</span>
      </div>
      <button type="button" className={estilos.continuar} disabled={!puedeContinuar} onClick={onContinuar}>
        Continuar
      </button>
    </div>
  );
}
