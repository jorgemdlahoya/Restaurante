import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, Navigate, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { formatearPrecio } from '../menu/precio';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio } from './api';
import { claveMenu, obtenerMenu } from './apiMenu';
import { conciliar, leerCarrito, totalEnCentavos } from './carrito';
import { EncabezadoPublico } from './EncabezadoPublico';
import estilos from './PedidoPagina.module.css';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

export const AVISO_PEDIDO_PRONTO = 'Muy pronto podrás enviar tu pedido desde aquí. Mientras tanto, pídelo por WhatsApp';
export const PEDIDO_VACIO = 'Tu pedido está vacío';

const centavos = (precio: number) => Math.round(precio * 100);

/** `/r/{slug}/s/{sucursal}/pedido`: resumen del pedido antes de enviarlo (012/RF-16 a RF-18). */
export function PedidoPagina() {
  const identidad = useOutletContext<Identidad>();
  const { sucursal: slugSucursal = '' } = useParams();
  const slug = identidad.slug;
  const [carrito] = useState(() => leerCarrito(slug, slugSucursal));

  // Mismas claves que el menú: al venir de "Continuar" ya están en caché.
  const directorio = useQuery({
    queryKey: claveDirectorio(slug),
    queryFn: () => obtenerDirectorio(slug),
    refetchInterval: 60_000,
  });
  const sucursal = directorio.data?.find((s) => s.slug === slugSucursal);
  const menu = useQuery({
    queryKey: claveMenu(slug, slugSucursal),
    queryFn: () => obtenerMenu(slug, slugSucursal),
    enabled: sucursal !== undefined,
    retry: (fallos, error) => !(error instanceof ErrorApi && error.estado < 500) && fallos < 1,
  });

  const menuNoDisponible = menu.error instanceof ErrorApi && menu.error.estado === 404;
  if ((directorio.data && !sucursal) || menuNoDisponible) {
    return <Navigate replace to={`/r/${encodeURIComponent(slug)}`} state={{ sucursalNoDisponible: true }} />;
  }

  const enlaceMenu = `/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(slugSucursal)}`;
  const lineas = menu.data ? conciliar(carrito, menu.data).lineas : [];

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      <main className={estilos.contenido}>
        <h1 className={estilos.titulo}>Tu pedido</h1>
        {sucursal && <p className={estilos.sucursal}>{sucursal.nombre}</p>}
        {(directorio.isPending || menu.isPending) && !directorio.isError && <p>Cargando…</p>}
        {(directorio.isError || menu.isError) && (
          <p role="alert" className={estilos.aviso}>
            No se pudo cargar tu pedido. Inténtalo de nuevo.
          </p>
        )}

        {menu.data && lineas.length === 0 && (
          <>
            <p>{PEDIDO_VACIO}</p>
            <Link to={enlaceMenu}>Ver el menú</Link>
          </>
        )}

        {menu.data && lineas.length > 0 && (
          <>
            <div className={estilos.tablaContenedor}>
              <table className={estilos.tabla}>
                <thead>
                  <tr>
                    <th scope="col">Platillo</th>
                    <th scope="col">Cantidad</th>
                    <th scope="col">Precio</th>
                    <th scope="col">Subtotal</th>
                  </tr>
                </thead>
                <tbody>
                  {lineas.map((l) => (
                    <tr key={l.varianteId}>
                      <td>{l.nombre}</td>
                      <td>{l.cantidad}</td>
                      <td>{formatearPrecio(l.precio)}</td>
                      <td>{formatearPrecio((centavos(l.precio) * l.cantidad) / 100)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <p className={estilos.total}>
              Total <strong>{formatearPrecio(totalEnCentavos(lineas) / 100)}</strong>
            </p>
            <Link className={estilos.seguir} to={enlaceMenu}>
              Seguir pidiendo
            </Link>
          </>
        )}

        {sucursal && menu.data && (
          <p className={estilos.aviso}>
            {AVISO_PEDIDO_PRONTO}:{' '}
            <a href={enlaceWhatsApp(sucursal.whatsApp)} target="_blank" rel="noopener noreferrer">
              {formatearWhatsApp(sucursal.whatsApp)}
            </a>
          </p>
        )}
      </main>
    </div>
  );
}
