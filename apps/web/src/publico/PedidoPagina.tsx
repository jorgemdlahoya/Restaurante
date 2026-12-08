import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Link, Navigate, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { formatearPrecio } from '../menu/precio';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio } from './api';
import { claveAviso, obtenerAviso } from './apiAviso';
import { claveMenu, obtenerMenu } from './apiMenu';
import { TITULO_PEDIDO_CAMBIO, type PedidoRegistrado } from './apiPedidos';
import {
  cambiarCantidadLinea,
  conciliar,
  guardarCarrito,
  leerCarrito,
  MAXIMO_POR_LINEA,
  quitarLinea,
  totalEnCentavos,
  type LineaCarrito,
} from './carrito';
import { EncabezadoPublico } from './EncabezadoPublico';
import { FormularioPedido } from './FormularioPedido';
import estilos from './PedidoPagina.module.css';
import { PiePublico } from './PiePublico';
import { AVISO_QUITADOS } from './SucursalPublicaPagina';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

export const PEDIDO_VACIO = 'Tu pedido está vacío';
export const AVISO_CONFIRMACION_WHATSAPP =
  'Muy pronto te enviaremos un código por WhatsApp para confirmarlo. Mientras tanto, si tienes prisa, escríbenos';
export const PEDIR_POR_WHATSAPP = '¿Prefieres pedir por WhatsApp? Escríbenos';
export const AVISO_NO_DISPONIBLE = 'No se pudo cargar el Aviso de Privacidad. Inténtalo de nuevo.';

/** `/r/{slug}/s/{sucursal}/pedido`: resumen del pedido antes de enviarlo (012/RF-16 a RF-18). */
export function PedidoPagina() {
  const identidad = useOutletContext<Identidad>();
  const { sucursal: slugSucursal = '' } = useParams();
  const slug = identidad.slug;
  const [carrito, setCarrito] = useState<LineaCarrito[]>(() => leerCarrito(slug, slugSucursal));
  const [hayQuitados, setHayQuitados] = useState(false);
  const [registrado, setRegistrado] = useState<PedidoRegistrado | null>(null);
  const [errorEnvio, setErrorEnvio] = useState<string | null>(null);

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

  const aviso = useQuery({ queryKey: claveAviso(slug), queryFn: () => obtenerAviso(slug) });

  // 013/RF-13: como en el menú, las líneas que ya no son válidas se quitan (y se guarda así) con un aviso.
  useEffect(() => {
    if (!menu.data) return;
    const { lineas: vigentes, quitadas } = conciliar(carrito, menu.data);
    if (quitadas === 0) return;
    const limpias = vigentes.map(({ varianteId, opcionIds, cantidad }) => ({ varianteId, opcionIds, cantidad }));
    guardarCarrito(slug, slugSucursal, limpias);
    setCarrito(limpias);
    setHayQuitados(true);
  }, [carrito, menu.data, slug, slugSucursal]);

  const menuNoDisponible = menu.error instanceof ErrorApi && menu.error.estado === 404;
  if ((directorio.data && !sucursal) || menuNoDisponible) {
    return <Navigate replace to={`/r/${encodeURIComponent(slug)}`} state={{ sucursalNoDisponible: true }} />;
  }

  const enlaceMenu = `/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(slugSucursal)}`;
  const lineas = menu.data ? conciliar(carrito, menu.data).lineas : [];
  const cerrada = sucursal ? !sucursal.abierta : false;

  function actualizar(nuevas: LineaCarrito[]) {
    setCarrito(nuevas);
    guardarCarrito(slug, slugSucursal, nuevas);
  }

  // 015/RF-16: el pedido guardado de la sucursal se vacía y se muestra el número.
  function alRegistrar(pedido: PedidoRegistrado) {
    actualizar([]);
    setErrorEnvio(null);
    setRegistrado(pedido);
  }

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      <main className={estilos.contenido}>
        <h1 className={estilos.titulo}>Tu pedido</h1>
        {sucursal && <p className={estilos.sucursal}>{sucursal.nombre}</p>}
        {cerrada && sucursal && (
          <p role="status" className={estilos.aviso}>
            {sucursal.estado}
          </p>
        )}
        {hayQuitados && (
          <p role="status" className={estilos.aviso}>
            {AVISO_QUITADOS}
          </p>
        )}
        {(directorio.isPending || menu.isPending) && !directorio.isError && <p>Cargando…</p>}
        {(directorio.isError || menu.isError) && (
          <p role="alert" className={estilos.aviso}>
            No se pudo cargar tu pedido. Inténtalo de nuevo.
          </p>
        )}

        {registrado && sucursal && (
          <section className={estilos.registrado} aria-live="polite">
            <h2 className={estilos.numero}>Pedido #{registrado.numero} registrado</h2>
            <p className={estilos.total}>
              Total <strong>{formatearPrecio(registrado.total)}</strong>
            </p>
            <p>
              {AVISO_CONFIRMACION_WHATSAPP}:{' '}
              <a href={enlaceWhatsApp(sucursal.whatsApp)} target="_blank" rel="noopener noreferrer">
                {formatearWhatsApp(sucursal.whatsApp)}
              </a>
            </p>
            <Link className={estilos.seguir} to={enlaceMenu}>
              Ver el menú
            </Link>
          </section>
        )}

        {!registrado && menu.data && lineas.length === 0 && (
          <>
            <p>{PEDIDO_VACIO}</p>
            <Link to={enlaceMenu}>Ver el menú</Link>
          </>
        )}

        {!registrado && menu.data && lineas.length > 0 && (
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
                    <tr key={l.clave}>
                      <td>
                        <span className={estilos.nombre}>{l.nombre}</span>
                        {l.configuracion && <span className={estilos.configuracion}>{l.configuracion}</span>}
                      </td>
                      <td>
                        <div className={estilos.cantidad}>
                          <button
                            type="button"
                            className={estilos.botonCantidad}
                            aria-label={`Quitar uno de ${l.nombre}`}
                            disabled={cerrada || l.cantidad <= 1}
                            onClick={() => actualizar(cambiarCantidadLinea(carrito, l.clave, l.cantidad - 1))}
                          >
                            −
                          </button>
                          <span>{l.cantidad}</span>
                          <button
                            type="button"
                            className={estilos.botonCantidad}
                            aria-label={`Agregar uno de ${l.nombre}`}
                            disabled={cerrada || l.cantidad >= MAXIMO_POR_LINEA}
                            onClick={() => actualizar(cambiarCantidadLinea(carrito, l.clave, l.cantidad + 1))}
                          >
                            +
                          </button>
                          <button
                            type="button"
                            className={estilos.quitar}
                            aria-label={`Quitar ${l.nombre} del pedido`}
                            onClick={() => actualizar(quitarLinea(carrito, l.clave))}
                          >
                            Quitar
                          </button>
                        </div>
                      </td>
                      <td>{formatearPrecio(l.precioUnitarioCentavos / 100)}</td>
                      <td>{formatearPrecio((l.precioUnitarioCentavos * l.cantidad) / 100)}</td>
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
            {errorEnvio && (
              <p role="alert" className={estilos.aviso}>
                {errorEnvio}
              </p>
            )}
            {aviso.data && (
              <FormularioPedido
                slug={slug}
                sucursal={slugSucursal}
                lineas={lineas}
                textoConsentimiento={aviso.data.textoConsentimiento}
                onRegistrado={alRegistrar}
                onCambios={() => setErrorEnvio(TITULO_PEDIDO_CAMBIO)}
                onError={setErrorEnvio}
              />
            )}
            {aviso.isError && (
              <p role="alert" className={estilos.aviso}>
                {AVISO_NO_DISPONIBLE}
              </p>
            )}
          </>
        )}

        {!registrado && sucursal && menu.data && (
          <p className={estilos.whatsApp}>
            {PEDIR_POR_WHATSAPP}:{' '}
            <a href={enlaceWhatsApp(sucursal.whatsApp)} target="_blank" rel="noopener noreferrer">
              {formatearWhatsApp(sucursal.whatsApp)}
            </a>
          </p>
        )}
      </main>
      <PiePublico slug={slug} />
    </div>
  );
}
